using WhereWasI.Application.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Application.Timelines;

/// <summary>Turns a scan result into a timeline grouped by local day and repository.</summary>
/// <remarks>
/// A pure function of its inputs, so front ends call it again whenever a filter changes. Commits are placed by
/// author date, uncommitted changes by file modification time, stashes by creation time, reflog entries by when
/// the action happened.
/// </remarks>
public static class TimelineBuilder
{
    /// <summary>Builds the timeline for <paramref name="scan"/>, applying <paramref name="query"/>.</summary>
    /// <param name="scan">The scan to build from.</param>
    /// <param name="query">The filters to apply.</param>
    /// <param name="timeZone">The time zone that decides which day an event falls on, normally the user's local zone.</param>
    /// <returns>The timeline; only events whose timestamp is inside <see cref="ScanResult.Range"/> are included.</returns>
    public static Timeline Build(ScanResult scan, TimelineQuery query, TimeZoneInfo timeZone)
    {
        var events = scan.Snapshots
            .Where(s => ContainsText(s.Repository.Name, query.RepositoryFilter))
            .SelectMany(s => EventsOf(s, scan.Identity, query.OnlyMine))
            .Where(e => scan.Range.Contains(e.Timestamp))
            .Where(e => query.Kinds is null || query.Kinds.Contains(e.Kind))
            .Where(e => MatchesSearch(e, query.SearchText));

        var days = events
            .GroupBy(e => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(e.Timestamp, timeZone).DateTime))
            .OrderByDescending(day => day.Key)
            .Select(day => new TimelineDay(
                day.Key,
                day.GroupBy(e => e.Repository)
                    .Select(repo => new RepositoryActivity(repo.Key, repo.OrderByDescending(e => e.Timestamp).ToList()))
                    .OrderByDescending(repo => repo.Events[0].Timestamp)
                    .ToList()))
            .ToList();

        return new Timeline(scan.Range, days);
    }

    /// <summary>Turns one snapshot into timeline events, before range and text filters.</summary>
    /// <param name="snapshot">The repository snapshot.</param>
    /// <param name="identity">Who counts as the user.</param>
    /// <param name="onlyMine">Whether to drop commits by other authors.</param>
    /// <returns>Commit, uncommitted-change, stash and reflog events.</returns>
    /// <remarks>
    /// <para>
    /// A commit counts as pushed only when the repository has a remote and the commit is not among its unpushed
    /// commits. Deleted files and files without a known time are flagged as approximate.
    /// </para>
    /// <para>
    /// Reflog entries are always the user's own (the reflog is local), so <paramref name="onlyMine"/> keeps them. An
    /// entry that created a commit already shown as a <see cref="CommitEvent"/> would show the same work twice, so
    /// it is dropped: an amend, a cherry-pick or a merge whose SHA is one of the commit events yielded here (after
    /// <paramref name="onlyMine"/>, so amending a colleague's commit still shows up as an amend). Checkouts, resets,
    /// rebases, pulls and fast-forward merges create no commit of their own and are always kept.
    /// </para>
    /// </remarks>
    private static IEnumerable<ActivityEvent> EventsOf(RepositorySnapshot snapshot, AuthorIdentity identity, bool onlyMine)
    {
        var hasRemotes = snapshot.Refs.Remotes.Count > 0;
        var unpushed = snapshot.UnpushedCommits.Select(c => c.Sha).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shownCommits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var commit in snapshot.Commits)
        {
            if (!onlyMine || identity.Matches(commit.AuthorEmail))
            {
                shownCommits.Add(commit.Sha);
                yield return new CommitEvent(snapshot.Repository, commit, IsPushed: hasRemotes && !unpushed.Contains(commit.Sha));
            }
        }

        foreach (var entry in snapshot.WorkingTree.Entries)
        {
            yield return new WorkingChangeEvent(
                snapshot.Repository,
                entry,
                entry.LastModified ?? snapshot.ScannedAt,
                TimestampIsApproximate: entry.LastModified is null || entry.Kind == FileChangeKind.Deleted);
        }

        foreach (var stash in snapshot.Stashes)
        {
            yield return new StashEvent(snapshot.Repository, stash);
        }

        foreach (var entry in snapshot.Reflog)
        {
            if (!(CreatesCommit(entry) && shownCommits.Contains(entry.Sha)))
            {
                yield return new ReflogEvent(snapshot.Repository, entry);
            }
        }
    }

    /// <summary>Whether a reflog entry recorded the creation of the commit it points at.</summary>
    /// <param name="entry">The reflog entry.</param>
    /// <returns>
    /// <see langword="true"/> for amends, cherry-picks and merges that made a merge commit; <see langword="false"/> for
    /// fast-forward merges (<c>merge feature: Fast-forward</c>) and every other action.
    /// </returns>
    private static bool CreatesCommit(ReflogEntry entry) => entry.Action switch
    {
        ReflogAction.Amend or ReflogAction.CherryPick => true,
        ReflogAction.Merge => !entry.Message.EndsWith(": Fast-forward", StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>
    /// Whether an event matches the search text: commit subject, branch, SHA prefix or file path; change path; stash
    /// message or branch; reflog message or SHA prefix.
    /// </summary>
    /// <param name="activity">The event to test.</param>
    /// <param name="text">The search text; null or blank matches everything.</param>
    /// <returns><see langword="true"/> when the event matches.</returns>
    private static bool MatchesSearch(ActivityEvent activity, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        return activity switch
        {
            CommitEvent c => ContainsText(c.Commit.Subject, text)
                || ContainsText(c.Commit.Branch, text)
                || c.Commit.Sha.StartsWith(text.Trim(), StringComparison.OrdinalIgnoreCase)
                || c.Commit.Files.Any(f => ContainsText(f.Path, text)),
            WorkingChangeEvent w => ContainsText(w.Entry.Path, text),
            StashEvent s => ContainsText(s.Stash.Message, text) || ContainsText(s.Stash.Branch, text),
            ReflogEvent r => ContainsText(r.Entry.Message, text)
                || r.Entry.Sha.StartsWith(text.Trim(), StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    /// <summary>Case-insensitive substring test where a null or blank <paramref name="text"/> always matches.</summary>
    /// <param name="value">The text to search in; null never matches a non-blank search.</param>
    /// <param name="text">The text to look for; trimmed before comparing.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> contains <paramref name="text"/>.</returns>
    private static bool ContainsText(string? value, string? text) =>
        string.IsNullOrWhiteSpace(text) || (value?.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase) ?? false);
}

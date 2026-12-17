using WhereWasI.Application.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Application.Timelines;

/// <summary>Turns a scan result into a timeline grouped by local day and repository.</summary>
public static class TimelineBuilder
{
    /// <summary>
    /// Only events whose timestamp is inside <see cref="ScanResult.Range"/> are included.
    /// Days are computed in <paramref name="timeZone"/>.
    /// </summary>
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

    private static IEnumerable<ActivityEvent> EventsOf(RepositorySnapshot snapshot, AuthorIdentity identity, bool onlyMine)
    {
        var hasRemotes = snapshot.Refs.Remotes.Count > 0;
        var unpushed = snapshot.UnpushedCommits.Select(c => c.Sha).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var commit in snapshot.Commits)
        {
            if (!onlyMine || identity.Matches(commit.AuthorEmail))
            {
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
    }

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
            _ => false,
        };
    }

    private static bool ContainsText(string? value, string? text) =>
        string.IsNullOrWhiteSpace(text) || (value?.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase) ?? false);
}

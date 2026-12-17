using WhereWasI.Application.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Application.Overview;

/// <summary>Summarizes repository state and flags work that is not safe yet.</summary>
/// <remarks>A pure function of the scan, like <see cref="Timelines.TimelineBuilder"/>.</remarks>
public static class RepositoryOverviewBuilder
{
    /// <summary>Builds an overview for every repository in the scan.</summary>
    /// <param name="scan">The scan to summarize.</param>
    /// <returns>One overview per snapshot, most recent activity first; repositories without activity last, by name.</returns>
    public static IReadOnlyList<RepositoryOverview> BuildAll(ScanResult scan) =>
        scan.Snapshots
            .Select(s => Build(s, scan.Identity))
            .OrderByDescending(o => o.LastActivity.HasValue)
            .ThenByDescending(o => o.LastActivity)
            .ThenBy(o => o.Repository.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>Builds the overview of one repository.</summary>
    /// <param name="snapshot">The repository's snapshot.</param>
    /// <param name="identity">Who counts as the user, for <see cref="RepositoryOverview.LastActivity"/>.</param>
    /// <returns>Counts, branches and warnings; a failed snapshot yields only a <see cref="WarningKind.ScanFailed"/> warning.</returns>
    public static RepositoryOverview Build(RepositorySnapshot snapshot, AuthorIdentity identity)
    {
        var entries = snapshot.WorkingTree.Entries;
        int Count(WorkingTreeArea area) => entries.Count(e => e.Area == area);

        IReadOnlyList<RepositoryWarning> warnings = snapshot.Error is null
            ? WarningsOf(snapshot).ToList()
            : [new RepositoryWarning(WarningKind.ScanFailed, $"Scan failed: {snapshot.Error}")];

        return new RepositoryOverview(
            snapshot.Repository,
            snapshot.WorkingTree.CurrentBranch,
            LastActivityOf(snapshot, identity),
            Count(WorkingTreeArea.Staged),
            Count(WorkingTreeArea.Unstaged),
            Count(WorkingTreeArea.Untracked),
            Count(WorkingTreeArea.Conflicted),
            snapshot.Error is null && snapshot.Refs.Remotes.Count == 0 ? null : snapshot.UnpushedCommits.Count,
            snapshot.Stashes.Count,
            snapshot.Refs.Branches,
            warnings,
            snapshot.Error);
    }

    /// <summary>Lists what needs attention in a successfully scanned repository.</summary>
    /// <param name="snapshot">The repository's snapshot.</param>
    /// <returns>Warnings in a fixed order: changes, detached HEAD, remotes and branches, stashes.</returns>
    /// <remarks>
    /// A branch without an upstream, or whose upstream is gone, is only flagged when it holds commits that are on
    /// no remote; leftover branches whose work was merged are not a risk. Unpushed commits are attributed to
    /// branches through <see cref="Commit.Branch"/>. If none of them could be pinned to a flagged branch, a single
    /// repository-level warning reports the count.
    /// </remarks>
    private static IEnumerable<RepositoryWarning> WarningsOf(RepositorySnapshot snapshot)
    {
        var entries = snapshot.WorkingTree.Entries;
        var conflicted = entries.Count(e => e.Area == WorkingTreeArea.Conflicted);
        if (conflicted > 0)
        {
            yield return new RepositoryWarning(WarningKind.UncommittedChanges, Plural(conflicted, "conflicted file"));
        }

        var uncommitted = entries.Count - conflicted;
        if (uncommitted > 0)
        {
            yield return new RepositoryWarning(WarningKind.UncommittedChanges, Plural(uncommitted, "uncommitted change"));
        }

        if (snapshot.WorkingTree.CurrentBranch is null && snapshot.WorkingTree.HeadSha is not null)
        {
            yield return new RepositoryWarning(WarningKind.DetachedHead, "HEAD is detached");
        }

        var branches = snapshot.Refs.Branches;
        if (snapshot.Refs.Remotes.Count == 0)
        {
            if (branches.Count > 0)
            {
                yield return new RepositoryWarning(WarningKind.NoRemote, "No remote configured, nothing is backed up");
            }
        }
        else
        {
            // Branches without a (live) upstream are only a risk when they hold commits that are on no remote.
            var unpushedByBranch = snapshot.UnpushedCommits
                .Where(c => c.Branch is not null)
                .GroupBy(c => c.Branch!)
                .ToDictionary(g => g.Key, g => g.Count());
            var branchWarnings = 0;

            foreach (var branch in branches)
            {
                var unpushed = unpushedByBranch.GetValueOrDefault(branch.Name);
                RepositoryWarning? warning = branch switch
                {
                    { UpstreamGone: true } when unpushed > 0 => new(
                        WarningKind.UpstreamGone,
                        $"Upstream of '{branch.Name}' no longer exists, {Plural(unpushed, "unpushed commit")}",
                        branch.Name),
                    { Upstream: null, UpstreamGone: false } when unpushed > 0 => new(
                        WarningKind.NoUpstream,
                        $"'{branch.Name}' has no upstream branch, {Plural(unpushed, "unpushed commit")}",
                        branch.Name),
                    { Upstream: not null, UpstreamGone: false, Ahead: > 0 } => new(
                        WarningKind.UnpushedCommits,
                        $"'{branch.Name}' has {Plural(branch.Ahead, "unpushed commit")}",
                        branch.Name),
                    _ => null,
                };

                if (warning is not null)
                {
                    branchWarnings++;
                    yield return warning;
                }
            }

            if (branchWarnings == 0 && snapshot.UnpushedCommits.Count > 0)
            {
                yield return new RepositoryWarning(WarningKind.UnpushedCommits, Plural(snapshot.UnpushedCommits.Count, "unpushed commit"));
            }
        }

        if (snapshot.Stashes.Count > 0)
        {
            yield return new RepositoryWarning(WarningKind.Stashes, Plural(snapshot.Stashes.Count, "stash", "stashes"));
        }
    }

    /// <summary>The latest moment the user worked in the repository, as far as the snapshot shows.</summary>
    /// <param name="snapshot">The repository's snapshot.</param>
    /// <param name="identity">Who counts as the user.</param>
    /// <returns>The latest of the user's commits, uncommitted file times, stash dates and the user's branch tips; null if none.</returns>
    private static DateTimeOffset? LastActivityOf(RepositorySnapshot snapshot, AuthorIdentity identity)
    {
        var candidates = snapshot.Commits.Where(c => identity.Matches(c.AuthorEmail)).Select(c => (DateTimeOffset?)c.AuthorDate)
            .Concat(snapshot.WorkingTree.Entries.Select(e => e.LastModified))
            .Concat(snapshot.Stashes.Select(s => (DateTimeOffset?)s.Date))
            .Concat(snapshot.Refs.Branches
                .Where(b => b.LastCommitAuthorEmail is not null && identity.Matches(b.LastCommitAuthorEmail))
                .Select(b => b.LastCommitDate));

        return candidates.Max();
    }

    /// <summary>Formats a count with its noun, e.g. "1 stash" or "2 stashes".</summary>
    /// <param name="count">The number.</param>
    /// <param name="singular">The noun for a count of 1.</param>
    /// <param name="plural">The noun for other counts; defaults to <paramref name="singular"/> + "s".</param>
    /// <returns>The formatted text.</returns>
    private static string Plural(int count, string singular, string? plural = null) =>
        $"{count} {(count == 1 ? singular : plural ?? singular + "s")}";
}

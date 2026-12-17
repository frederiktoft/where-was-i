using WhereWasI.Application.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Output;

/// <summary>Root of the <c>wherewasi status --format json</c> output.</summary>
/// <param name="GeneratedAt">When the scan ran; local time with UTC offset.</param>
/// <param name="Repositories">
/// One entry per repository found, most recently active first (repositories without activity last).
/// </param>
internal sealed record StatusDocument(DateTimeOffset GeneratedAt, IReadOnlyList<RepositoryStatusDto> Repositories);

/// <summary>Current state of one repository and what in it is not safe yet.</summary>
/// <param name="Name">Display name: path relative to the root folder it was found under, forward slashes (e.g. <c>Stuff/where-was-i</c>).</param>
/// <param name="Path">Full path of the repository's working tree.</param>
/// <param name="CurrentBranch">Checked-out branch; omitted when HEAD is detached or the repository has no commits.</param>
/// <param name="LastActivity">
/// Latest of: your commits in the recent-days range, uncommitted file modification times, stash dates and tips
/// of branches whose last commit is yours. Local time with UTC offset; omitted when there is none.
/// </param>
/// <param name="Staged">Number of files with staged changes.</param>
/// <param name="Unstaged">Number of tracked files with unstaged changes.</param>
/// <param name="Untracked">Number of untracked files (ignored files excluded).</param>
/// <param name="Conflicted">Number of files with unresolved merge conflicts.</param>
/// <param name="Unpushed">
/// Commits on local branches that are not on any remote; omitted when the repository has no remote (once it has
/// commits, a <c>noRemote</c> warning says so). In the timeline, such a repository's commits all have
/// <c>pushed: false</c>.
/// </param>
/// <param name="Stashes">Number of stash entries.</param>
/// <param name="Branches">Local branches with their upstream tracking state.</param>
/// <param name="Warnings">Things that need attention (uncommitted work, unpushed commits, missing upstreams, ...).</param>
/// <param name="Error">Why the repository could not be scanned; omitted on success. The counts are 0 when set.</param>
internal sealed record RepositoryStatusDto(
    string Name,
    string Path,
    string? CurrentBranch,
    DateTimeOffset? LastActivity,
    int Staged,
    int Unstaged,
    int Untracked,
    int Conflicted,
    int? Unpushed,
    int Stashes,
    IReadOnlyList<BranchDto> Branches,
    IReadOnlyList<WarningDto> Warnings,
    string? Error);

/// <summary>A local branch and how it relates to its upstream, as of the last fetch (the scan never fetches).</summary>
/// <param name="Name">Branch name, e.g. <c>main</c>.</param>
/// <param name="Upstream">Tracked remote branch, e.g. <c>origin/main</c>; omitted when none is configured.</param>
/// <param name="Ahead">Commits on this branch that are not on its upstream.</param>
/// <param name="Behind">Commits on the upstream that are not on this branch.</param>
/// <param name="UpstreamGone">True when an upstream is configured but the remote branch no longer exists.</param>
/// <param name="LastCommitDate">Committer date of the branch tip; local time with UTC offset.</param>
internal sealed record BranchDto(string Name, string? Upstream, int Ahead, int Behind, bool UpstreamGone, DateTimeOffset? LastCommitDate);

/// <summary>One thing in a repository that needs attention.</summary>
/// <param name="Kind">
/// Category as a camelCase string: <c>uncommittedChanges</c>, <c>unpushedCommits</c>, <c>noUpstream</c>,
/// <c>upstreamGone</c>, <c>noRemote</c>, <c>stashes</c>, <c>detachedHead</c> or <c>scanFailed</c>.
/// </param>
/// <param name="Message">Human-readable description, e.g. "'main' has 2 unpushed commits".</param>
/// <param name="Branch">The branch the warning concerns; omitted when it is not branch specific.</param>
internal sealed record WarningDto(WarningKind Kind, string Message, string? Branch);

/// <summary>
/// Maps <see cref="RepositoryOverview"/>s to the <c>status</c> JSON document.
/// </summary>
/// <remarks>
/// The JSON uses these CLI-owned DTOs instead of serializing Domain types directly, so the output is a stable,
/// documented contract for scripts and LLM tooling that does not change when the Domain model is refactored.
/// </remarks>
internal static class StatusJson
{
    /// <summary>Builds the <c>status</c> JSON document; all timestamps are converted to <paramref name="timeZone"/>.</summary>
    /// <param name="overviews">Overviews in output order, from <c>RepositoryOverviewBuilder.BuildAll</c>.</param>
    /// <param name="scan">The scan the overviews were built from; supplies the generation time.</param>
    /// <param name="timeZone">Time zone for all timestamps in the document (the local zone).</param>
    public static StatusDocument Map(IReadOnlyList<RepositoryOverview> overviews, ScanResult scan, TimeZoneInfo timeZone)
    {
        DateTimeOffset? Local(DateTimeOffset? value) => value is { } v ? TimeZoneInfo.ConvertTime(v, timeZone) : null;

        return new StatusDocument(
            TimeZoneInfo.ConvertTime(scan.ScannedAt, timeZone),
            [.. overviews.Select(o => new RepositoryStatusDto(
                o.Repository.Name,
                o.Repository.Path,
                o.CurrentBranch,
                Local(o.LastActivity),
                o.StagedCount,
                o.UnstagedCount,
                o.UntrackedCount,
                o.ConflictedCount,
                o.UnpushedCount,
                o.StashCount,
                [.. o.Branches.Select(b => new BranchDto(b.Name, b.Upstream, b.Ahead, b.Behind, b.UpstreamGone, Local(b.LastCommitDate)))],
                [.. o.Warnings.Select(w => new WarningDto(w.Kind, w.Message, w.Branch))],
                o.Error))]);
    }
}

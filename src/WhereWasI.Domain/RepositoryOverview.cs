namespace WhereWasI.Domain;

public enum WarningKind
{
    UncommittedChanges,
    UnpushedCommits,
    NoUpstream,
    UpstreamGone,
    NoRemote,
    Stashes,
    DetachedHead,
    ScanFailed,
}

/// <param name="Branch">The branch the warning concerns, when it is branch specific.</param>
public sealed record RepositoryWarning(WarningKind Kind, string Message, string? Branch = null);

/// <summary>Current state of one repository: "where was I" in this repo, and what is at risk.</summary>
/// <param name="LastActivity">Latest of: my commits in range, uncommitted file times, stash dates, tips of branches whose last commit is mine.</param>
public sealed record RepositoryOverview(
    RepositoryInfo Repository,
    string? CurrentBranch,
    DateTimeOffset? LastActivity,
    int StagedCount,
    int UnstagedCount,
    int UntrackedCount,
    int ConflictedCount,
    int UnpushedCount,
    int StashCount,
    IReadOnlyList<BranchStatus> Branches,
    IReadOnlyList<RepositoryWarning> Warnings,
    string? Error);

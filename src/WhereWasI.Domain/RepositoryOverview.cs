namespace WhereWasI.Domain;

/// <summary>Kinds of work that is not safe yet, or of repository states that need attention.</summary>
public enum WarningKind
{
    /// <summary>The working tree has uncommitted or conflicted changes.</summary>
    UncommittedChanges,

    /// <summary>Commits exist that are on no remote.</summary>
    UnpushedCommits,

    /// <summary>A branch with unpushed commits has no upstream branch.</summary>
    NoUpstream,

    /// <summary>A branch with unpushed commits tracks a remote branch that does not exist.</summary>
    UpstreamGone,

    /// <summary>The repository has no remotes, so nothing in it is backed up.</summary>
    NoRemote,

    /// <summary>Work is set aside in stashes.</summary>
    Stashes,

    /// <summary>HEAD is detached; new commits there are easy to lose.</summary>
    DetachedHead,

    /// <summary>The repository could not be scanned.</summary>
    ScanFailed,
}

/// <summary>A problem to show for a repository, with a ready-to-display message.</summary>
/// <param name="Kind">What kind of problem it is, for icons, colors or filtering.</param>
/// <param name="Message">A short sentence for the user, e.g. <c>'main' has 2 unpushed commits</c>.</param>
/// <param name="Branch">The branch the warning concerns, when it is branch specific.</param>
public sealed record RepositoryWarning(WarningKind Kind, string Message, string? Branch = null);

/// <summary>Current state of one repository: "where was I" in this repo, and what is at risk.</summary>
/// <param name="Repository">The repository.</param>
/// <param name="CurrentBranch">The checked-out branch; null when HEAD is detached or there are no commits.</param>
/// <param name="LastActivity">
/// Latest of: the user's commits in range, uncommitted file times, stash dates, and tips of branches whose last
/// commit is the user's. Null when none of those exist.
/// </param>
/// <param name="StagedCount">Number of staged changes.</param>
/// <param name="UnstagedCount">Number of unstaged changes.</param>
/// <param name="UntrackedCount">Number of untracked files.</param>
/// <param name="ConflictedCount">Number of files with merge conflicts.</param>
/// <param name="UnpushedCount">
/// Number of commits on local branches that are on no remote; null when the repository has no remote, so there
/// is nothing to push to (see <see cref="WarningKind.NoRemote"/>).
/// </param>
/// <param name="StashCount">Number of stash entries.</param>
/// <param name="Branches">Every local branch with its tracking state.</param>
/// <param name="Warnings">What needs attention: changes first, then HEAD, branches or remotes, then stashes. Empty when everything is committed and pushed.</param>
/// <param name="Error">Why the scan failed; null on success.</param>
public sealed record RepositoryOverview(
    RepositoryInfo Repository,
    string? CurrentBranch,
    DateTimeOffset? LastActivity,
    int StagedCount,
    int UnstagedCount,
    int UntrackedCount,
    int ConflictedCount,
    int? UnpushedCount,
    int StashCount,
    IReadOnlyList<BranchStatus> Branches,
    IReadOnlyList<RepositoryWarning> Warnings,
    string? Error);

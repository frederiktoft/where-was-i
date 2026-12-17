using WhereWasI.Domain;

namespace WhereWasI.Application.Abstractions;

/// <summary>Reads the uncommitted state of a working tree. Must not modify the repository.</summary>
public interface IWorkingTreeReader
{
    Task<WorkingTreeStatus> GetStatusAsync(RepositoryInfo repository, CancellationToken cancellationToken);
}

/// <summary>Reads local branches, their upstream tracking state, and configured remotes.</summary>
public interface IBranchReader
{
    Task<RepositoryRefs> GetRefsAsync(RepositoryInfo repository, CancellationToken cancellationToken);
}

/// <summary>Reads commit history and stashes.</summary>
public interface IGitHistoryReader
{
    /// <summary>Commits reachable from local branches or HEAD with author date in range, all authors, newest first, including changed files.</summary>
    Task<IReadOnlyList<Commit>> GetCommitsAsync(RepositoryInfo repository, DateRange range, CancellationToken cancellationToken);

    /// <summary>Commits on local branches that are not on any remote-tracking branch, newest first. File lists may be empty.</summary>
    Task<IReadOnlyList<Commit>> GetUnpushedCommitsAsync(RepositoryInfo repository, int maxCount, CancellationToken cancellationToken);

    Task<IReadOnlyList<Stash>> GetStashesAsync(RepositoryInfo repository, CancellationToken cancellationToken);
}

/// <summary>Reads the user's configured git identity.</summary>
public interface IGitIdentityReader
{
    /// <summary>Distinct user.email values from global config and each repository's local config.</summary>
    Task<IReadOnlyList<string>> GetConfiguredEmailsAsync(IReadOnlyList<RepositoryInfo> repositories, CancellationToken cancellationToken);
}

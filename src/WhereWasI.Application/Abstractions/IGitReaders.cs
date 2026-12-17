using WhereWasI.Domain;

namespace WhereWasI.Application.Abstractions;

/// <summary>Port: reads the uncommitted state of a working tree. Implementations must not modify the repository.</summary>
public interface IWorkingTreeReader
{
    /// <summary>Reads the current branch, HEAD and every staged, unstaged, untracked and conflicted change.</summary>
    /// <param name="repository">The repository to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The working tree status, with file modification times where they can be found.</returns>
    Task<WorkingTreeStatus> GetStatusAsync(RepositoryInfo repository, CancellationToken cancellationToken);
}

/// <summary>Port: reads local branches, their upstream tracking state, and configured remotes.</summary>
public interface IBranchReader
{
    /// <summary>Reads every local branch with ahead/behind counts and tip details, and the names of the remotes.</summary>
    /// <param name="repository">The repository to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Branches and remotes; tracking state is as of the last fetch, nothing is fetched.</returns>
    Task<RepositoryRefs> GetRefsAsync(RepositoryInfo repository, CancellationToken cancellationToken);
}

/// <summary>Port: reads commit history and stashes.</summary>
public interface IGitHistoryReader
{
    /// <summary>Reads commits reachable from local branches or HEAD with an author date in range, by all authors.</summary>
    /// <param name="repository">The repository to read.</param>
    /// <param name="range">Only commits whose author date is inside this range are returned.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Commits newest first, with changed files and line counts; empty for a repository without commits.</returns>
    Task<IReadOnlyList<Commit>> GetCommitsAsync(RepositoryInfo repository, DateRange range, CancellationToken cancellationToken);

    /// <summary>Reads every commit on a local branch that is not on any remote-tracking branch.</summary>
    /// <param name="repository">The repository to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Unpushed commits newest first; file lists may be empty. Meaningless without remotes, where every commit is unpushed.</returns>
    Task<IReadOnlyList<Commit>> GetUnpushedCommitsAsync(RepositoryInfo repository, CancellationToken cancellationToken);

    /// <summary>Reads the stash list.</summary>
    /// <param name="repository">The repository to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Stash entries, newest (<c>stash@{0}</c>) first.</returns>
    Task<IReadOnlyList<Stash>> GetStashesAsync(RepositoryInfo repository, CancellationToken cancellationToken);
}

/// <summary>Port: reads what the user did locally from the HEAD reflog.</summary>
public interface IReflogReader
{
    /// <summary>Reads HEAD reflog entries inside the range, leaving out plain commits (they are on the timeline already).</summary>
    /// <param name="repository">The repository to read.</param>
    /// <param name="range">Only entries whose time is inside this range are returned.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Entries newest first; one entry per rebase; empty for a repository without a reflog.</returns>
    Task<IReadOnlyList<ReflogEntry>> GetReflogAsync(RepositoryInfo repository, DateRange range, CancellationToken cancellationToken);
}

/// <summary>Port: reads the user's configured git identity.</summary>
public interface IGitIdentityReader
{
    /// <summary>Collects the <c>user.email</c> values that apply to the user's repositories.</summary>
    /// <param name="repositories">Repositories whose effective config may add addresses (local config, conditional includes).</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Distinct addresses from the global config and each repository's config.</returns>
    Task<IReadOnlyList<string>> GetConfiguredEmailsAsync(IReadOnlyList<RepositoryInfo> repositories, CancellationToken cancellationToken);
}

using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>
/// git implementation of <see cref="IBranchReader"/>: lists local branches with their upstream tracking state
/// (<c>git for-each-ref refs/heads</c>) and the configured remotes (<c>git remote</c>).
/// </summary>
/// <remarks>
/// Ahead/behind counts and "upstream gone" are relative to the remote-tracking branches as last fetched; nothing is
/// fetched. Stateless and thread-safe.
/// </remarks>
internal sealed class GitBranchReader : IBranchReader
{
    /// <summary>Reads the local branches and remotes of <paramref name="repository"/> with two git calls.</summary>
    /// <param name="repository">The repository to read.</param>
    /// <param name="cancellationToken">Cancels the call and kills a running git process.</param>
    /// <returns>
    /// Branches in ref name order (none for a repository without commits) and the names of all remotes.
    /// </returns>
    /// <exception cref="GitCommandException">git failed, e.g. the folder is not a readable repository.</exception>
    /// <exception cref="GitNotFoundException">git is not installed or not on <c>PATH</c>.</exception>
    public async Task<RepositoryRefs> GetRefsAsync(RepositoryInfo repository, CancellationToken cancellationToken)
    {
        var refs = await GitRunner.RunAsync(
            repository.Path,
            ["for-each-ref", $"--format={GitRefParser.Format}", "refs/heads"],
            cancellationToken);
        var remotes = await GitRunner.RunAsync(repository.Path, ["remote"], cancellationToken);

        return new RepositoryRefs(GitRefParser.ParseBranches(refs.Output), GitRefParser.ParseRemotes(remotes.Output));
    }
}

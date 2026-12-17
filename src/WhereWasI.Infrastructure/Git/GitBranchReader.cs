using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

internal sealed class GitBranchReader : IBranchReader
{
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

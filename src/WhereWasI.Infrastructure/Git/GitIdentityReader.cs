using System.Collections.Concurrent;
using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

internal sealed class GitIdentityReader : IGitIdentityReader
{
    private const int NotSetExitCode = 1;

    public async Task<IReadOnlyList<string>> GetConfiguredEmailsAsync(
        IReadOnlyList<RepositoryInfo> repositories, CancellationToken cancellationToken)
    {
        var emails = new ConcurrentBag<string>();
        var global = await GitRunner.RunAsync(null, ["config", "--global", "--get", "user.email"], cancellationToken, NotSetExitCode);
        emails.Add(global.Output.Trim());

        // Without a scope flag git reports the effective value, which includes conditional includes (includeIf).
        await Parallel.ForEachAsync(repositories, cancellationToken, async (repository, token) =>
        {
            try
            {
                var local = await GitRunner.RunAsync(repository.Path, ["config", "--get", "user.email"], token, NotSetExitCode);
                emails.Add(local.Output.Trim());
            }
            catch (GitCommandException)
            {
                // An unreadable repository must not hide the identities found in the others.
            }
        });

        return emails
            .Where(e => e.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

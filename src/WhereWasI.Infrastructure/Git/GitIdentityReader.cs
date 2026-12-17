using System.Collections.Concurrent;
using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>
/// git implementation of <see cref="IGitIdentityReader"/>: collects the <c>user.email</c> values that identify the
/// user, so the timeline can default to their own commits.
/// </summary>
/// <remarks>Stateless and thread-safe.</remarks>
internal sealed class GitIdentityReader : IGitIdentityReader
{
    /// <summary>
    /// Exit code of <c>git config --get</c> when the key is not set; accepted as an empty result rather than a failure.
    /// </summary>
    private const int NotSetExitCode = 1;

    /// <summary>
    /// Returns the distinct (case-insensitive), non-empty <c>user.email</c> values from the global config and from
    /// the effective config of each repository, sorted.
    /// </summary>
    /// <remarks>
    /// Repositories are queried in parallel. A repository whose config cannot be read is skipped; a failure reading
    /// the global config (other than the key being unset) propagates.
    /// </remarks>
    /// <param name="repositories">Repositories whose local and conditionally included config may add identities.</param>
    /// <param name="cancellationToken">Cancels the calls and kills running git processes.</param>
    /// <returns>The e-mail addresses, sorted case-insensitively; empty when none is configured.</returns>
    /// <exception cref="GitCommandException">Reading the global config failed.</exception>
    /// <exception cref="GitNotFoundException">git is not installed or not on <c>PATH</c>.</exception>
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

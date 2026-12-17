using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>
/// git implementation of <see cref="IReflogReader"/>: reads the HEAD reflog with <c>git log --walk-reflogs</c>,
/// parsed by <see cref="GitReflogParser"/>.
/// </summary>
/// <remarks>Read-only and never fetches. Stateless and thread-safe.</remarks>
internal sealed class GitReflogReader : IReflogReader
{
    /// <summary>
    /// Returns the HEAD reflog entries of <paramref name="repository"/> whose time lies in <paramref name="range"/>,
    /// newest first, leaving out plain commits and the individual steps of a rebase.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>--ignore-missing</c> makes a repository without commits (unborn HEAD) print nothing instead of failing; a
    /// repository without a HEAD reflog prints nothing as well.
    /// </para>
    /// <para>
    /// The range is applied here: <c>--since</c> filters on commit dates, not on when the reflog entry was written.
    /// </para>
    /// </remarks>
    /// <param name="repository">The repository to read.</param>
    /// <param name="range">Inclusive range for the time of the reflog entry.</param>
    /// <param name="cancellationToken">Cancels the call and kills a running git process.</param>
    /// <returns>The matching entries, newest first; empty for a repository without commits or reflog.</returns>
    /// <exception cref="GitCommandException">git failed, e.g. the folder is not a readable repository.</exception>
    /// <exception cref="GitNotFoundException">git is not installed or not on <c>PATH</c>.</exception>
    public async Task<IReadOnlyList<ReflogEntry>> GetReflogAsync(
        RepositoryInfo repository, DateRange range, CancellationToken cancellationToken)
    {
        var result = await GitRunner.RunAsync(
            repository.Path,
            ["log", "--walk-reflogs", "--ignore-missing", "HEAD", "-z", "--date=iso-strict",
                $"--format={GitReflogParser.Format}", "--"],
            cancellationToken);

        return GitReflogParser.Parse(result.Output)
            .Where(e => range.Contains(e.Timestamp))
            .OrderByDescending(e => e.Timestamp)
            .ToList();
    }
}

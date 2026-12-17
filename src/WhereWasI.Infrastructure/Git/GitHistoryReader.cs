using System.Globalization;
using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>
/// git implementation of <see cref="IGitHistoryReader"/>: reads commits with <c>git log</c> and stashes with
/// <c>git stash list</c>, using machine-readable formats parsed by <see cref="GitLogParser"/> and
/// <see cref="GitStashParser"/>.
/// </summary>
/// <remarks>Read-only and never fetches. Stateless and thread-safe.</remarks>
internal sealed class GitHistoryReader : IGitHistoryReader
{
    /// <summary>
    /// Returns the commits reachable from any local branch or HEAD whose author date lies in
    /// <paramref name="range"/>, by all authors, newest first, each with its changed files and line counts.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Commits are selected by author date so that rebased or amended work stays on the day it was written.
    /// <c>--since</c> can only filter on committer date, so it just prunes the walk; a commit is normally committed
    /// no earlier than it was authored, so no commit authored in range is lost before the author-date filter.
    /// </para>
    /// <para>
    /// <c>--source</c> records which branch reached each commit, <c>-M</c> detects renames, <c>--raw</c> gives the
    /// change kinds and <c>--numstat</c> the line counts.
    /// </para>
    /// </remarks>
    /// <param name="repository">The repository to read.</param>
    /// <param name="range">Inclusive author-date range.</param>
    /// <param name="cancellationToken">Cancels the call and kills a running git process.</param>
    /// <returns>The matching commits, newest author date first; empty for a repository without commits.</returns>
    /// <exception cref="GitCommandException">git failed, e.g. the folder is not a readable repository.</exception>
    /// <exception cref="GitNotFoundException">git is not installed or not on <c>PATH</c>.</exception>
    public async Task<IReadOnlyList<Commit>> GetCommitsAsync(
        RepositoryInfo repository, DateRange range, CancellationToken cancellationToken)
    {
        // --since filters on committer date; author date is filtered below. --ignore-missing tolerates an unborn HEAD.
        var since = range.From.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        var result = await GitRunner.RunAsync(
            repository.Path,
            ["log", "--ignore-missing", "--branches", "HEAD", "--source", "-z", "-M", "--raw", "--numstat",
                $"--since={since}", $"--format={GitLogParser.Format}", "--"],
            cancellationToken);

        return GitLogParser.Parse(result.Output)
            .Where(c => range.Contains(c.AuthorDate))
            .OrderByDescending(c => c.AuthorDate)
            .ToList();
    }

    /// <summary>
    /// Returns all commits on local branches that are not reachable from any remote-tracking branch
    /// (<c>git log --branches --not --remotes</c>), newest first.
    /// </summary>
    /// <remarks>
    /// "Unpushed" is relative to the remote state last fetched; nothing is fetched. File changes are not requested,
    /// so <see cref="Commit.Files"/> is empty.
    /// </remarks>
    /// <param name="repository">The repository to read.</param>
    /// <param name="cancellationToken">Cancels the call and kills a running git process.</param>
    /// <returns>The unpushed commits in git's default (newest commit date first) order.</returns>
    /// <exception cref="GitCommandException">git failed, e.g. the folder is not a readable repository.</exception>
    /// <exception cref="GitNotFoundException">git is not installed or not on <c>PATH</c>.</exception>
    public async Task<IReadOnlyList<Commit>> GetUnpushedCommitsAsync(
        RepositoryInfo repository, CancellationToken cancellationToken)
    {
        var result = await GitRunner.RunAsync(
            repository.Path,
            ["log", "--branches", "--not", "--remotes", "--source", "-z", $"--format={GitLogParser.Format}", "--"],
            cancellationToken);

        return GitLogParser.Parse(result.Output);
    }

    /// <summary>
    /// Returns the stash entries of <paramref name="repository"/>, newest (<c>stash@{0}</c>) first, with the branch
    /// each was created on.
    /// </summary>
    /// <param name="repository">The repository to read.</param>
    /// <param name="cancellationToken">Cancels the call and kills a running git process.</param>
    /// <returns>The stashes; empty when there are none.</returns>
    /// <exception cref="GitCommandException">git failed, e.g. the folder is not a readable repository.</exception>
    /// <exception cref="GitNotFoundException">git is not installed or not on <c>PATH</c>.</exception>
    public async Task<IReadOnlyList<Stash>> GetStashesAsync(RepositoryInfo repository, CancellationToken cancellationToken)
    {
        var result = await GitRunner.RunAsync(
            repository.Path,
            ["stash", "list", "-z", $"--format={GitStashParser.Format}"],
            cancellationToken);

        return GitStashParser.Parse(result.Output);
    }
}

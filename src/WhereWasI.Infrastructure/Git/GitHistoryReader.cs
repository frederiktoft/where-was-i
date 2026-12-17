using System.Globalization;
using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

internal sealed class GitHistoryReader : IGitHistoryReader
{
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

    public async Task<IReadOnlyList<Commit>> GetUnpushedCommitsAsync(
        RepositoryInfo repository, int maxCount, CancellationToken cancellationToken)
    {
        var result = await GitRunner.RunAsync(
            repository.Path,
            ["log", "--branches", "--not", "--remotes", $"--max-count={maxCount.ToString(CultureInfo.InvariantCulture)}",
                "--source", "-z", $"--format={GitLogParser.Format}", "--"],
            cancellationToken);

        return GitLogParser.Parse(result.Output);
    }

    public async Task<IReadOnlyList<Stash>> GetStashesAsync(RepositoryInfo repository, CancellationToken cancellationToken)
    {
        var result = await GitRunner.RunAsync(
            repository.Path,
            ["stash", "list", "-z", $"--format={GitStashParser.Format}"],
            cancellationToken);

        return GitStashParser.Parse(result.Output);
    }
}

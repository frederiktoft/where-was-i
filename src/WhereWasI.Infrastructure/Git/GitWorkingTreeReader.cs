using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>
/// git implementation of <see cref="IWorkingTreeReader"/>: reads staged, unstaged, untracked and conflicted files
/// with <c>git status --porcelain=v2</c> and dates each file by its modification time on disk.
/// </summary>
/// <remarks>
/// <c>--untracked-files=all</c> lists each file inside an untracked folder instead of only the folder. git runs with
/// optional locks disabled (see <see cref="GitRunner"/>), so <c>git status</c> never refreshes or rewrites the index.
/// Stateless and thread-safe.
/// </remarks>
internal sealed class GitWorkingTreeReader : IWorkingTreeReader
{
    /// <summary>Reads the current branch, HEAD commit and uncommitted changes of <paramref name="repository"/>.</summary>
    /// <param name="repository">The repository to read.</param>
    /// <param name="cancellationToken">Cancels the call and kills a running git process.</param>
    /// <returns>The working tree status; see <see cref="GitStatusParser.Parse"/> for how entries are produced.</returns>
    /// <exception cref="GitCommandException">git failed, e.g. the folder is not a readable repository.</exception>
    /// <exception cref="GitNotFoundException">git is not installed or not on <c>PATH</c>.</exception>
    public async Task<WorkingTreeStatus> GetStatusAsync(RepositoryInfo repository, CancellationToken cancellationToken)
    {
        var result = await GitRunner.RunAsync(
            repository.Path,
            ["status", "--porcelain=v2", "-z", "--branch", "--untracked-files=all"],
            cancellationToken);

        return GitStatusParser.Parse(result.Output, path => LastModified(repository.Path, path));
    }

    /// <summary>
    /// Returns when a changed file was last written, used to place uncommitted changes on the timeline.
    /// </summary>
    /// <param name="repositoryPath">The repository's working tree folder.</param>
    /// <param name="relativePath">The path as reported by <c>git status</c>, relative to the working tree.</param>
    /// <returns>
    /// The file's last write time (UTC); for a deleted file, the last write time of its nearest existing folder
    /// within the repository; null if neither exists.
    /// </returns>
    private static DateTimeOffset? LastModified(string repositoryPath, string relativePath)
    {
        var fullPath = Path.GetFullPath(Path.Combine(repositoryPath, relativePath));
        if (File.Exists(fullPath))
        {
            return new DateTimeOffset(File.GetLastWriteTimeUtc(fullPath));
        }

        // A deleted file has no time of its own; deleting it updated its nearest surviving folder.
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repositoryPath));
        for (var folder = Path.GetDirectoryName(fullPath); folder is not null && folder.Length >= root.Length; folder = Path.GetDirectoryName(folder))
        {
            if (Directory.Exists(folder))
            {
                return new DateTimeOffset(Directory.GetLastWriteTimeUtc(folder));
            }
        }

        return null;
    }
}

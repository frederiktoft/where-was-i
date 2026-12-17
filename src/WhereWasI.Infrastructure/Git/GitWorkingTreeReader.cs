using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

internal sealed class GitWorkingTreeReader : IWorkingTreeReader
{
    public async Task<WorkingTreeStatus> GetStatusAsync(RepositoryInfo repository, CancellationToken cancellationToken)
    {
        var result = await GitRunner.RunAsync(
            repository.Path,
            ["status", "--porcelain=v2", "-z", "--branch", "--untracked-files=all"],
            cancellationToken);

        return GitStatusParser.Parse(result.Output, path => LastModified(repository.Path, path));
    }

    private static DateTimeOffset? LastModified(string repositoryPath, string relativePath)
    {
        var fullPath = Path.GetFullPath(Path.Combine(repositoryPath, relativePath));
        if (File.Exists(fullPath))
        {
            return new DateTimeOffset(File.GetLastWriteTimeUtc(fullPath));
        }

        // A deleted file has no time of its own; deleting it updated its nearest surviving folder.
        var root = Path.GetFullPath(repositoryPath);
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

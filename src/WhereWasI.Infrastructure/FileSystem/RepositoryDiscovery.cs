using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.FileSystem;

internal sealed class RepositoryDiscovery : IRepositoryDiscovery
{
    private static readonly EnumerationOptions ChildFolders = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        RecurseSubdirectories = false,
    };

    public Task<IReadOnlyList<RepositoryInfo>> DiscoverAsync(
        IReadOnlyList<string> rootFolders, DiscoveryOptions options, CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyList<RepositoryInfo>>(() => Discover(rootFolders, options, cancellationToken), cancellationToken);

    private static List<RepositoryInfo> Discover(
        IReadOnlyList<string> rootFolders, DiscoveryOptions options, CancellationToken cancellationToken)
    {
        var excluded = new HashSet<string>(options.ExcludedFolderNames, StringComparer.OrdinalIgnoreCase);
        var found = new Dictionary<string, RepositoryInfo>(StringComparer.OrdinalIgnoreCase);

        foreach (var rootFolder in rootFolders.Where(r => !string.IsNullOrWhiteSpace(r)))
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootFolder));
            if (Directory.Exists(root))
            {
                Walk(root, root, 0);
            }
        }

        return found.Values.OrderBy(r => r.Path, StringComparer.OrdinalIgnoreCase).ToList();

        void Walk(string root, string folder, int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var gitPath = Path.Combine(folder, ".git");
            if (Directory.Exists(gitPath) || File.Exists(gitPath))
            {
                found.TryAdd(folder, new RepositoryInfo(DisplayName(root, folder), folder));
                return;
            }

            if (depth >= options.MaxDepth)
            {
                return;
            }

            string[] children;
            try
            {
                children = Directory.GetDirectories(folder, "*", ChildFolders);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                return;
            }

            foreach (var child in children)
            {
                if (!excluded.Contains(Path.GetFileName(child)))
                {
                    Walk(root, child, depth + 1);
                }
            }
        }
    }

    private static string DisplayName(string root, string folder)
    {
        if (string.Equals(root, folder, StringComparison.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(folder);
            return name.Length > 0 ? name : folder;
        }

        return Path.GetRelativePath(root, folder).Replace('\\', '/');
    }
}

using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.FileSystem;

/// <summary>
/// File system implementation of <see cref="IRepositoryDiscovery"/>: walks each root folder depth-first and reports
/// every folder that contains a <c>.git</c> folder or file.
/// </summary>
/// <remarks>
/// A <c>.git</c> file marks a linked worktree or submodule, so those count as repositories too. Reparse points
/// (symbolic links, junctions) are never followed, which avoids cycles and duplicate results. Stateless and thread-safe.
/// </remarks>
internal sealed class RepositoryDiscovery : IRepositoryDiscovery
{
    /// <summary>
    /// Settings for listing the immediate subfolders of one folder: inaccessible folders and reparse points are
    /// skipped, and there is no recursion because the walk applies the depth and exclusion rules itself.
    /// </summary>
    private static readonly EnumerationOptions ChildFolders = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        RecurseSubdirectories = false,
    };

    /// <summary>
    /// Finds the repositories below <paramref name="rootFolders"/> on a thread-pool thread, so a UI thread is not
    /// blocked by disk access.
    /// </summary>
    /// <param name="rootFolders">Folders to search; blank entries and folders that do not exist are skipped.</param>
    /// <param name="options">Maximum depth below each root and folder names never descended into.</param>
    /// <param name="cancellationToken">Checked before each folder is visited.</param>
    /// <returns>Each repository once (deduplicated by full path, case-insensitive), ordered by path.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<IReadOnlyList<RepositoryInfo>> DiscoverAsync(
        IReadOnlyList<string> rootFolders, DiscoveryOptions options, CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyList<RepositoryInfo>>(() => Discover(rootFolders, options, cancellationToken), cancellationToken);

    /// <summary>
    /// Synchronous core of <see cref="DiscoverAsync"/>. Roots are normalised to full paths without a trailing
    /// separator, so the same folder given twice (or in different casing) is found once and names stay relative.
    /// </summary>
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

        // Records folder if it is a repository (and stops there); otherwise recurses into its non-excluded
        // subfolders until options.MaxDepth. Unreadable folders are skipped silently.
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

    /// <summary>
    /// Builds the name shown for a repository: its path relative to the root with forward slashes
    /// (e.g. <c>group/repoB</c>), or the folder's own name when the root itself is the repository.
    /// </summary>
    /// <param name="root">The normalised root folder the repository was found under.</param>
    /// <param name="folder">The repository's working tree folder.</param>
    /// <returns>The display name; the full path for a root without a folder name, such as a drive root.</returns>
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

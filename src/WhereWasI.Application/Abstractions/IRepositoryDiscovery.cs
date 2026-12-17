using WhereWasI.Domain;

namespace WhereWasI.Application.Abstractions;

/// <summary>Limits how repository discovery searches the file system.</summary>
/// <param name="MaxDepth">How many folder levels below each root to search; the root itself is depth 0.</param>
/// <param name="ExcludedFolderNames">Folder names never descended into, compared case-insensitively (e.g. <c>node_modules</c>).</param>
public sealed record DiscoveryOptions(int MaxDepth, IReadOnlyCollection<string> ExcludedFolderNames);

/// <summary>Port: finds git working trees below a set of root folders.</summary>
public interface IRepositoryDiscovery
{
    /// <summary>Searches the root folders for repositories.</summary>
    /// <param name="rootFolders">Folders to search; a root can itself be a repository.</param>
    /// <param name="options">Search depth and excluded folder names.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>
    /// Each repository once (deduplicated by full path), ordered by path. Discovery does not descend into a
    /// repository once found, and missing or inaccessible folders are skipped.
    /// </returns>
    Task<IReadOnlyList<RepositoryInfo>> DiscoverAsync(
        IReadOnlyList<string> rootFolders,
        DiscoveryOptions options,
        CancellationToken cancellationToken);
}

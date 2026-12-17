using WhereWasI.Domain;

namespace WhereWasI.Application.Abstractions;

/// <param name="MaxDepth">How many folder levels below each root to search (root itself is depth 0).</param>
/// <param name="ExcludedFolderNames">Folder names never descended into (case-insensitive).</param>
public sealed record DiscoveryOptions(int MaxDepth, IReadOnlyCollection<string> ExcludedFolderNames);

/// <summary>Finds git working trees below a set of root folders.</summary>
public interface IRepositoryDiscovery
{
    /// <summary>
    /// Returns each repository once (deduplicated by full path), ordered by path.
    /// Does not descend into a repository once found. Missing or inaccessible folders are skipped.
    /// </summary>
    Task<IReadOnlyList<RepositoryInfo>> DiscoverAsync(
        IReadOnlyList<string> rootFolders,
        DiscoveryOptions options,
        CancellationToken cancellationToken);
}

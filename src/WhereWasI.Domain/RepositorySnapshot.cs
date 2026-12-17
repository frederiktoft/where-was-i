namespace WhereWasI.Domain;

/// <summary>Everything collected from one repository in one scan.</summary>
/// <param name="Commits">Commits on local branches within the scanned range, all authors.</param>
/// <param name="UnpushedCommits">Commits on local branches not present on any remote (empty when there are no remotes).</param>
/// <param name="Error">Set when the scan of this repository failed; the other collections are then empty.</param>
public sealed record RepositorySnapshot(
    RepositoryInfo Repository,
    WorkingTreeStatus WorkingTree,
    RepositoryRefs Refs,
    IReadOnlyList<Commit> Commits,
    IReadOnlyList<Commit> UnpushedCommits,
    IReadOnlyList<Stash> Stashes,
    DateTimeOffset ScannedAt,
    string? Error = null)
{
    public static RepositorySnapshot Failed(RepositoryInfo repository, DateTimeOffset scannedAt, string error) =>
        new(repository, new WorkingTreeStatus(null, null, []), new RepositoryRefs([], []), [], [], [], scannedAt, error);
}

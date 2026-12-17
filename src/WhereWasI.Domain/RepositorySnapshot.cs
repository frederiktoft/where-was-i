namespace WhereWasI.Domain;

/// <summary>
/// Everything collected from one repository in one scan. Timelines and overviews are derived from snapshots
/// without going back to git, so filters can change without rescanning.
/// </summary>
/// <param name="Repository">The repository that was scanned.</param>
/// <param name="WorkingTree">Uncommitted changes and where HEAD points.</param>
/// <param name="Refs">Local branches with tracking state, and configured remotes.</param>
/// <param name="Commits">Commits on local branches (or HEAD) with an author date inside the scanned range, by all authors.</param>
/// <param name="UnpushedCommits">Every commit on a local branch that is on no remote. Empty when the repository has no remotes.</param>
/// <param name="Stashes">All stash entries, newest first.</param>
/// <param name="ScannedAt">When the scan started; the fallback timestamp for changes whose file time is unknown.</param>
/// <param name="Error">Why scanning this repository failed; the collections are then empty. Null on success.</param>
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
    /// <summary>Creates the snapshot of a repository that could not be scanned, so it still shows up with its error.</summary>
    /// <param name="repository">The repository that failed.</param>
    /// <param name="scannedAt">When the scan started.</param>
    /// <param name="error">A message describing the failure, shown to the user.</param>
    /// <returns>A snapshot with empty collections and <see cref="Error"/> set.</returns>
    public static RepositorySnapshot Failed(RepositoryInfo repository, DateTimeOffset scannedAt, string error) =>
        new(repository, new WorkingTreeStatus(null, null, []), new RepositoryRefs([], []), [], [], [], scannedAt, error);

    /// <summary>
    /// HEAD reflog entries inside the scanned range, newest first, without plain commits. Empty when the repository
    /// has no reflog or the scan failed.
    /// </summary>
    /// <remarks>An init property rather than a constructor parameter, so snapshots built without it stay valid.</remarks>
    public IReadOnlyList<ReflogEntry> Reflog { get; init; } = [];
}

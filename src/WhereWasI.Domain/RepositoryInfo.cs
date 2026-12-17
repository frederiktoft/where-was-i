namespace WhereWasI.Domain;

/// <summary>
/// Identifies a git working tree found on disk. Every snapshot, event and overview refers back to the repository it
/// came from through this record.
/// </summary>
/// <param name="Name">
/// Display name, relative to the root folder it was found under and using forward slashes (e.g.
/// <c>Stuff/where-was-i</c>). When a root folder is itself a repository, its folder name.
/// </param>
/// <param name="Path">Full, normalized path to the working tree root, without a trailing separator.</param>
public sealed record RepositoryInfo(string Name, string Path);

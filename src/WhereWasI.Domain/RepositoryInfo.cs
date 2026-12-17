namespace WhereWasI.Domain;

/// <summary>A git working tree found on disk.</summary>
/// <param name="Name">Display name, relative to the root folder it was found under (e.g. "Stuff/where-was-i").</param>
/// <param name="Path">Full, normalized path to the working tree root.</param>
public sealed record RepositoryInfo(string Name, string Path);

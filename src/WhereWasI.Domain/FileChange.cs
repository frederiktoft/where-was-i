namespace WhereWasI.Domain;

public enum FileChangeKind
{
    Added,
    Modified,
    Deleted,
    Renamed,
    Copied,
    TypeChanged,
    Unmerged,
    Untracked,
}

/// <summary>A file touched by a commit.</summary>
/// <param name="Path">Repository-relative path, forward slashes.</param>
/// <param name="OldPath">Previous path for renames/copies.</param>
/// <param name="LinesAdded">Null for binary files.</param>
/// <param name="LinesDeleted">Null for binary files.</param>
public sealed record FileChange(
    string Path,
    FileChangeKind Kind,
    string? OldPath = null,
    int? LinesAdded = null,
    int? LinesDeleted = null);

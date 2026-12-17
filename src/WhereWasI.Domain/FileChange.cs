namespace WhereWasI.Domain;

/// <summary>How a file was changed, in a commit or in the working tree.</summary>
public enum FileChangeKind
{
    /// <summary>The file is new.</summary>
    Added,

    /// <summary>The file's content changed.</summary>
    Modified,

    /// <summary>The file was removed.</summary>
    Deleted,

    /// <summary>The file was moved; the old path is kept alongside the new one.</summary>
    Renamed,

    /// <summary>The file was copied from another path, which is kept alongside the new one.</summary>
    Copied,

    /// <summary>The file's type changed, for example from a regular file to a symbolic link.</summary>
    TypeChanged,

    /// <summary>The file has unresolved merge conflicts.</summary>
    Unmerged,

    /// <summary>The file is not tracked by git (working tree only).</summary>
    Untracked,
}

/// <summary>A file touched by a commit, with its line counts.</summary>
/// <param name="Path">Repository-relative path after the change, with forward slashes.</param>
/// <param name="Kind">How the file was changed.</param>
/// <param name="OldPath">Previous path for renames and copies; otherwise null.</param>
/// <param name="LinesAdded">Lines added; null for binary files.</param>
/// <param name="LinesDeleted">Lines deleted; null for binary files.</param>
public sealed record FileChange(
    string Path,
    FileChangeKind Kind,
    string? OldPath = null,
    int? LinesAdded = null,
    int? LinesDeleted = null);

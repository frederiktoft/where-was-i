namespace WhereWasI.Domain;

/// <summary>Where an uncommitted change lives.</summary>
public enum WorkingTreeArea
{
    /// <summary>The change is in the index and will be part of the next commit.</summary>
    Staged,

    /// <summary>The change is only in the working tree.</summary>
    Unstaged,

    /// <summary>The file is new and not tracked by git.</summary>
    Untracked,

    /// <summary>The file has unresolved merge conflicts.</summary>
    Conflicted,
}

/// <summary>
/// One uncommitted change. A file that has both staged and unstaged changes yields two entries, one per area.
/// </summary>
/// <param name="Path">Repository-relative path, with forward slashes.</param>
/// <param name="Area">Whether the change is staged, unstaged, untracked or conflicted.</param>
/// <param name="Kind">How the file was changed.</param>
/// <param name="OldPath">Original path of a staged rename or copy; otherwise null.</param>
/// <param name="LastModified">
/// File modification time, used to place the change on the timeline. For deleted files, the modification time of
/// the nearest existing parent folder (an approximation). Null when unknown.
/// </param>
public sealed record WorkingTreeEntry(
    string Path,
    WorkingTreeArea Area,
    FileChangeKind Kind,
    string? OldPath,
    DateTimeOffset? LastModified);

/// <summary>The uncommitted state of a working tree and where HEAD points.</summary>
/// <param name="CurrentBranch">The checked-out branch; null when HEAD is detached or the repository has no commits.</param>
/// <param name="HeadSha">The commit HEAD points to; null when the repository has no commits.</param>
/// <param name="Entries">Every staged, unstaged, untracked and conflicted change; ignored files are not included.</param>
public sealed record WorkingTreeStatus(
    string? CurrentBranch,
    string? HeadSha,
    IReadOnlyList<WorkingTreeEntry> Entries);

namespace WhereWasI.Domain;

public enum WorkingTreeArea
{
    Staged,
    Unstaged,
    Untracked,
    Conflicted,
}

/// <summary>
/// One uncommitted change. A file that has both staged and unstaged changes yields two entries.
/// </summary>
/// <param name="Path">Repository-relative path, forward slashes.</param>
/// <param name="LastModified">
/// File modification time. For deleted files, the modification time of the nearest existing parent folder
/// (an approximation). Null when unknown.
/// </param>
public sealed record WorkingTreeEntry(
    string Path,
    WorkingTreeArea Area,
    FileChangeKind Kind,
    string? OldPath,
    DateTimeOffset? LastModified);

/// <param name="CurrentBranch">Null when HEAD is detached or the repository has no commits.</param>
/// <param name="HeadSha">Null when the repository has no commits.</param>
public sealed record WorkingTreeStatus(
    string? CurrentBranch,
    string? HeadSha,
    IReadOnlyList<WorkingTreeEntry> Entries);

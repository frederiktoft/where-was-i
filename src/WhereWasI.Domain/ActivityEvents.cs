namespace WhereWasI.Domain;

/// <summary>The kinds of entries a timeline can contain; used to filter the timeline.</summary>
public enum ActivityKind
{
    /// <summary>A commit (<see cref="CommitEvent"/>).</summary>
    Commit,

    /// <summary>An uncommitted change (<see cref="WorkingChangeEvent"/>).</summary>
    WorkingChange,

    /// <summary>A stash entry (<see cref="StashEvent"/>).</summary>
    Stash,

    /// <summary>A branch switch, rebase, amend, reset, merge, pull or cherry-pick from the reflog (<see cref="ReflogEvent"/>).</summary>
    Reflog,
}

/// <summary>
/// One entry on the timeline. Front ends switch on the concrete type (<see cref="CommitEvent"/>,
/// <see cref="WorkingChangeEvent"/>, <see cref="StashEvent"/>, <see cref="ReflogEvent"/>) to render it.
/// </summary>
/// <param name="Repository">The repository the event belongs to.</param>
/// <param name="Timestamp">Where the event is placed on the timeline.</param>
public abstract record ActivityEvent(RepositoryInfo Repository, DateTimeOffset Timestamp)
{
    /// <summary>The kind of event, for filtering without type checks.</summary>
    public abstract ActivityKind Kind { get; }
}

/// <summary>A commit on the timeline, placed by its author date.</summary>
/// <param name="Repository">The repository the commit belongs to.</param>
/// <param name="Commit">The commit.</param>
/// <param name="IsPushed">Whether the commit is on a remote. Always false in a repository without remotes.</param>
public sealed record CommitEvent(RepositoryInfo Repository, Commit Commit, bool IsPushed)
    : ActivityEvent(Repository, Commit.AuthorDate)
{
    /// <inheritdoc />
    public override ActivityKind Kind => ActivityKind.Commit;
}

/// <summary>An uncommitted change on the timeline, placed by the file's modification time.</summary>
/// <param name="Repository">The repository the change belongs to.</param>
/// <param name="Entry">The staged, unstaged, untracked or conflicted change.</param>
/// <param name="Timestamp">The file's modification time, or the scan time when it is unknown.</param>
/// <param name="TimestampIsApproximate">
/// True for deleted files (time of the nearest existing parent folder) and when the scan time had to be used.
/// </param>
public sealed record WorkingChangeEvent(
    RepositoryInfo Repository,
    WorkingTreeEntry Entry,
    DateTimeOffset Timestamp,
    bool TimestampIsApproximate)
    : ActivityEvent(Repository, Timestamp)
{
    /// <inheritdoc />
    public override ActivityKind Kind => ActivityKind.WorkingChange;
}

/// <summary>A stash entry on the timeline, placed by when it was created.</summary>
/// <param name="Repository">The repository the stash belongs to.</param>
/// <param name="Stash">The stash entry.</param>
public sealed record StashEvent(RepositoryInfo Repository, Stash Stash)
    : ActivityEvent(Repository, Stash.Date)
{
    /// <inheritdoc />
    public override ActivityKind Kind => ActivityKind.Stash;
}

/// <summary>A reflog entry on the timeline, placed by when the action happened. Always the user's own: the reflog is local.</summary>
/// <param name="Repository">The repository the entry belongs to.</param>
/// <param name="Entry">The reflog entry.</param>
public sealed record ReflogEvent(RepositoryInfo Repository, ReflogEntry Entry)
    : ActivityEvent(Repository, Entry.Timestamp)
{
    /// <inheritdoc />
    public override ActivityKind Kind => ActivityKind.Reflog;
}

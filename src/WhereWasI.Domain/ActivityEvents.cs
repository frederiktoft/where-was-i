namespace WhereWasI.Domain;

public enum ActivityKind
{
    Commit,
    WorkingChange,
    Stash,
}

/// <summary>One entry on the timeline.</summary>
public abstract record ActivityEvent(RepositoryInfo Repository, DateTimeOffset Timestamp)
{
    public abstract ActivityKind Kind { get; }
}

/// <summary>Timestamp is the author date.</summary>
public sealed record CommitEvent(RepositoryInfo Repository, Commit Commit, bool IsPushed)
    : ActivityEvent(Repository, Commit.AuthorDate)
{
    public override ActivityKind Kind => ActivityKind.Commit;
}

/// <param name="TimestampIsApproximate">True for deleted files (parent folder time) and when the scan time had to be used.</param>
public sealed record WorkingChangeEvent(
    RepositoryInfo Repository,
    WorkingTreeEntry Entry,
    DateTimeOffset Timestamp,
    bool TimestampIsApproximate)
    : ActivityEvent(Repository, Timestamp)
{
    public override ActivityKind Kind => ActivityKind.WorkingChange;
}

public sealed record StashEvent(RepositoryInfo Repository, Stash Stash)
    : ActivityEvent(Repository, Stash.Date)
{
    public override ActivityKind Kind => ActivityKind.Stash;
}

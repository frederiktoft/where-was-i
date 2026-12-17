namespace WhereWasI.Domain;

/// <summary>Days newest first; within a day, repositories by latest activity; events newest first.</summary>
public sealed record Timeline(DateRange Range, IReadOnlyList<TimelineDay> Days);

public sealed record TimelineDay(DateOnly Date, IReadOnlyList<RepositoryActivity> Repositories);

public sealed record RepositoryActivity(RepositoryInfo Repository, IReadOnlyList<ActivityEvent> Events);

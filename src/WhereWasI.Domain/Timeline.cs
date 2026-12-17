namespace WhereWasI.Domain;

/// <summary>
/// The user's activity grouped by local day and repository: days newest first, repositories within a day by their
/// latest event, events newest first.
/// </summary>
/// <param name="Range">The period the timeline covers.</param>
/// <param name="Days">Days that have at least one event; days without activity are left out.</param>
public sealed record Timeline(DateRange Range, IReadOnlyList<TimelineDay> Days);

/// <summary>One local calendar day of activity.</summary>
/// <param name="Date">The day, in the time zone the timeline was built for.</param>
/// <param name="Repositories">Repositories with activity that day, most recently active first.</param>
public sealed record TimelineDay(DateOnly Date, IReadOnlyList<RepositoryActivity> Repositories);

/// <summary>The events of one repository on one day.</summary>
/// <param name="Repository">The repository.</param>
/// <param name="Events">Its events that day, newest first; never empty.</param>
public sealed record RepositoryActivity(RepositoryInfo Repository, IReadOnlyList<ActivityEvent> Events);

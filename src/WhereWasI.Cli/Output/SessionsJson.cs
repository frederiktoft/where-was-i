using WhereWasI.Application.Insights;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Output;

/// <summary>Root of the <c>wherewasi sessions --format json</c> output: estimated time per day and repository.</summary>
/// <param name="GeneratedAt">When the scan ran; local time with UTC offset.</param>
/// <param name="Range">The period covered.</param>
/// <param name="Identity">The e-mail addresses that count as "you"; only your commits count towards the estimates.</param>
/// <param name="Method">How the estimates were made; all durations in this document are estimates, not measurements.</param>
/// <param name="Repository">The <c>--repo</c> filter (repository name contains this text); omitted when not used.</param>
/// <param name="EstimatedMinutes">Estimated total over all days, rounded to whole minutes.</param>
/// <param name="Days">Local days with counted activity, newest first. Days without any are omitted.</param>
/// <param name="Errors">Repositories that could not be scanned; their activity is missing from the estimates.</param>
internal sealed record SessionsDocument(
    DateTimeOffset GeneratedAt,
    RangeDto Range,
    IdentityDto Identity,
    EstimateMethodDto Method,
    string? Repository,
    int EstimatedMinutes,
    IReadOnlyList<WorkDayDto> Days,
    IReadOnlyList<ScanErrorDto> Errors);

/// <summary>The parameters of the time estimate, so a reader knows what the numbers mean.</summary>
/// <param name="SessionGapMinutes">Longest pause between two events of one session; a longer pause starts a new session.</param>
/// <param name="LeadInMinutes">Time added to every session for the work before its first event.</param>
/// <param name="Description">A one-sentence explanation of the estimate, for humans and LLM tooling.</param>
internal sealed record EstimateMethodDto(int SessionGapMinutes, int LeadInMinutes, string Description);

/// <summary>The estimated work of one local calendar day.</summary>
/// <param name="Date">The day, <c>yyyy-MM-dd</c>.</param>
/// <param name="DayOfWeek">English day name, e.g. <c>Monday</c>.</param>
/// <param name="EstimatedMinutes">Sum of the day's sessions, rounded to whole minutes.</param>
/// <param name="Sessions">Work sessions across all repositories, earliest first.</param>
/// <param name="Repositories">
/// Estimated time per repository, largest first. Each is computed from that repository's events alone, so together
/// they can exceed <paramref name="EstimatedMinutes"/> when work in several repositories interleaves.
/// </param>
internal sealed record WorkDayDto(
    DateOnly Date,
    string DayOfWeek,
    int EstimatedMinutes,
    IReadOnlyList<WorkSessionDto> Sessions,
    IReadOnlyList<RepositoryTimeDto> Repositories);

/// <summary>A stretch of continuous work across repositories.</summary>
/// <param name="Start">First event of the session; local time with UTC offset. The estimate starts the lead-in earlier.</param>
/// <param name="End">Last event of the session; local time with UTC offset. Equals <paramref name="Start"/> for a single event.</param>
/// <param name="EstimatedMinutes"><paramref name="End"/> minus <paramref name="Start"/> plus the lead-in, rounded to whole minutes.</param>
/// <param name="EventCount">How many counted events the session contains.</param>
/// <param name="Repositories">Display names of the repositories with events in the session, most recently active first.</param>
internal sealed record WorkSessionDto(
    DateTimeOffset Start,
    DateTimeOffset End,
    int EstimatedMinutes,
    int EventCount,
    IReadOnlyList<string> Repositories);

/// <summary>The estimated time in one repository on one day, for timesheets.</summary>
/// <param name="Name">Display name: path relative to the root folder it was found under, forward slashes.</param>
/// <param name="Path">Full path of the repository's working tree.</param>
/// <param name="EstimatedMinutes">Sum of the sessions formed by this repository's events alone, rounded to whole minutes.</param>
/// <param name="SessionCount">How many sessions this repository's events form on their own.</param>
/// <param name="EventCount">How many counted events the repository has that day.</param>
internal sealed record RepositoryTimeDto(string Name, string Path, int EstimatedMinutes, int SessionCount, int EventCount);

/// <summary>Maps <see cref="WorkDay"/>s from <see cref="WorkSessionEstimator"/> to the <c>sessions</c> JSON document.</summary>
/// <remarks>
/// CLI-owned DTOs, like the other JSON documents, so the output stays a stable contract when the Application model
/// changes. Durations are whole minutes, each rounded on its own from the exact value (so rounded parts need not add
/// up exactly to a rounded total), because timesheets are kept in minutes and fractional seconds are noise.
/// </remarks>
internal static class SessionsJson
{
    /// <summary>The explanation written to <see cref="EstimateMethodDto.Description"/>.</summary>
    public const string MethodDescription =
        "Estimates, not measurements: your events (own commits, stashes, reflog entries, uncommitted changes with exact file times) " +
        "at most the session gap apart form a session, which counts from its first to its last event plus the lead-in.";

    /// <summary>Builds the <c>sessions</c> JSON document; all timestamps are converted to <paramref name="timeZone"/>.</summary>
    /// <param name="days">The estimate, newest day first.</param>
    /// <param name="range">The period that was estimated.</param>
    /// <param name="scan">The scan the estimate was made from; supplies generation time, identity and scan errors.</param>
    /// <param name="sessionGap">The session gap used.</param>
    /// <param name="leadIn">The lead-in used.</param>
    /// <param name="repositoryFilter">The <c>--repo</c> filter, echoed in the document; null when none.</param>
    /// <param name="timeZone">Time zone for all timestamps in the document (the local zone).</param>
    public static SessionsDocument Map(
        IReadOnlyList<WorkDay> days,
        DateRange range,
        ScanResult scan,
        TimeSpan sessionGap,
        TimeSpan leadIn,
        string? repositoryFilter,
        TimeZoneInfo timeZone)
    {
        DateTimeOffset Local(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, timeZone);

        return new SessionsDocument(
            Local(scan.ScannedAt),
            new RangeDto(Local(range.From), Local(range.To)),
            new IdentityDto([.. scan.Identity.Emails.Order(StringComparer.OrdinalIgnoreCase)]),
            new EstimateMethodDto(Minutes(sessionGap), Minutes(leadIn), MethodDescription),
            repositoryFilter,
            Minutes(days.Aggregate(TimeSpan.Zero, (total, d) => total + d.EstimatedDuration)),
            [.. days.Select(day => new WorkDayDto(
                day.Date,
                day.Date.DayOfWeek.ToString(),
                Minutes(day.EstimatedDuration),
                [.. day.Sessions.Select(s => new WorkSessionDto(
                    Local(s.Start), Local(s.End), Minutes(s.EstimatedDuration), s.EventCount, [.. s.Repositories.Select(r => r.Name)]))],
                [.. day.Repositories.Select(r => new RepositoryTimeDto(
                    r.Repository.Name, r.Repository.Path, Minutes(r.EstimatedDuration), r.SessionCount, r.EventCount))]))],
            [.. scan.Snapshots
                .Where(s => s.Error is not null)
                .Select(s => new ScanErrorDto(s.Repository.Name, s.Repository.Path, s.Error!))]);
    }

    /// <summary>A duration in whole minutes, rounded half away from zero.</summary>
    /// <param name="duration">The exact duration.</param>
    /// <returns>The rounded number of minutes.</returns>
    internal static int Minutes(TimeSpan duration) => (int)Math.Round(duration.TotalMinutes, MidpointRounding.AwayFromZero);
}

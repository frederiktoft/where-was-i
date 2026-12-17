using WhereWasI.Application.Insights;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Output;

/// <summary>Root of the <c>wherewasi tickets --format json</c> output: timeline activity grouped by ticket ID.</summary>
/// <param name="GeneratedAt">When the scan ran; local time with UTC offset.</param>
/// <param name="Range">The period covered.</param>
/// <param name="Identity">The e-mail addresses that count as "you".</param>
/// <param name="OnlyMine">
/// True when only your commits are considered; false with <c>--all-authors</c>. Uncommitted changes, stashes and
/// reflog entries are always considered.
/// </param>
/// <param name="Pattern">The custom ticket pattern (a .NET regular expression); omitted when the built-in pattern for IDs like <c>ABC-123</c> is used.</param>
/// <param name="Repository">The <c>--repo</c> filter (repository name contains this text); omitted when not used.</param>
/// <param name="Tickets">One entry per ticket ID, most recently active first.</param>
/// <param name="EventsWithoutTicket">How many timeline events in the period mention no ticket at all.</param>
/// <param name="Errors">Repositories that could not be scanned; their activity is missing.</param>
internal sealed record TicketsDocument(
    DateTimeOffset GeneratedAt,
    RangeDto Range,
    IdentityDto Identity,
    bool OnlyMine,
    string? Pattern,
    string? Repository,
    IReadOnlyList<TicketDto> Tickets,
    int EventsWithoutTicket,
    IReadOnlyList<ScanErrorDto> Errors);

/// <summary>
/// Everything in the period that mentions one ticket. IDs are looked for in commit subjects and branches, stash
/// messages and branches, reflog messages, and the current branch for uncommitted changes.
/// </summary>
/// <param name="Id">The ticket ID in upper case, e.g. <c>ABC-123</c>; pass it to <c>timeline --ticket</c> to see the events.</param>
/// <param name="EventCount">How many timeline events mention it; an event that mentions several tickets counts for each.</param>
/// <param name="FirstActivity">Oldest such event; local time with UTC offset.</param>
/// <param name="LastActivity">Newest such event; local time with UTC offset.</param>
/// <param name="Repositories">Repositories with such events, most recently active first.</param>
internal sealed record TicketDto(
    string Id,
    int EventCount,
    DateTimeOffset FirstActivity,
    DateTimeOffset LastActivity,
    IReadOnlyList<RepositoryRefDto> Repositories);

/// <summary>A repository, by display name and location.</summary>
/// <param name="Name">Display name: path relative to the root folder it was found under, forward slashes.</param>
/// <param name="Path">Full path of the repository's working tree.</param>
internal sealed record RepositoryRefDto(string Name, string Path);

/// <summary>Maps a <see cref="TicketReport"/> from <see cref="TicketGrouper"/> to the <c>tickets</c> JSON document.</summary>
/// <remarks>CLI-owned DTOs, like the other JSON documents, so the output stays a stable contract.</remarks>
internal static class TicketsJson
{
    /// <summary>Builds the <c>tickets</c> JSON document; all timestamps are converted to <paramref name="timeZone"/>.</summary>
    /// <param name="report">The tickets and the number of events without one.</param>
    /// <param name="timeline">The timeline the report was built from; supplies the range.</param>
    /// <param name="scan">The scan the timeline was built from; supplies generation time, identity and scan errors.</param>
    /// <param name="onlyMine">Whether only your commits were considered.</param>
    /// <param name="pattern">The configured custom ticket pattern; null or blank for the built-in one.</param>
    /// <param name="repositoryFilter">The <c>--repo</c> filter, echoed in the document; null when none.</param>
    /// <param name="timeZone">Time zone for all timestamps in the document (the local zone).</param>
    public static TicketsDocument Map(
        TicketReport report,
        Timeline timeline,
        ScanResult scan,
        bool onlyMine,
        string? pattern,
        string? repositoryFilter,
        TimeZoneInfo timeZone)
    {
        DateTimeOffset Local(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, timeZone);

        return new TicketsDocument(
            Local(scan.ScannedAt),
            new RangeDto(Local(timeline.Range.From), Local(timeline.Range.To)),
            new IdentityDto([.. scan.Identity.Emails.Order(StringComparer.OrdinalIgnoreCase)]),
            onlyMine,
            string.IsNullOrWhiteSpace(pattern) ? null : pattern,
            repositoryFilter,
            [.. report.Tickets.Select(t => new TicketDto(
                t.Id,
                t.Events.Count,
                Local(t.FirstActivity),
                Local(t.LastActivity),
                [.. t.Repositories.Select(r => new RepositoryRefDto(r.Name, r.Path))]))],
            report.EventsWithoutTicket,
            [.. scan.Snapshots
                .Where(s => s.Error is not null)
                .Select(s => new ScanErrorDto(s.Repository.Name, s.Repository.Path, s.Error!))]);
    }
}

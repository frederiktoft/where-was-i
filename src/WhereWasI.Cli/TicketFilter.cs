using WhereWasI.Application.Insights;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Cli;

/// <summary>Narrows a timeline to the events of one ticket, for <c>timeline --ticket</c>.</summary>
/// <remarks>
/// <see cref="Application.Timelines.TimelineQuery"/> has no ticket filter, so this runs after the timeline is built,
/// using <see cref="TicketGrouper"/> to decide which events belong to the ticket. That keeps the rules for where IDs
/// are looked for (commit subjects and branches, stash messages, reflog messages, the current branch for
/// uncommitted changes) identical to the <c>tickets</c> command.
/// </remarks>
internal static class TicketFilter
{
    /// <summary>Keeps only the events that mention <paramref name="ticketId"/>.</summary>
    /// <param name="timeline">The timeline to filter, already narrowed by the other filters.</param>
    /// <param name="scan">The scan the timeline was built from; supplies each repository's current branch.</param>
    /// <param name="extractor">Finds the ticket IDs, from the configured pattern.</param>
    /// <param name="ticketId">The ticket ID, compared case-insensitively (IDs are normalized to upper case).</param>
    /// <returns>
    /// A timeline with the same range, containing only that ticket's events; repositories and days left without
    /// events are dropped, and the order is unchanged.
    /// </returns>
    public static Timeline Apply(Timeline timeline, ScanResult scan, TicketExtractor extractor, string ticketId)
    {
        var ticket = TicketGrouper.Group(timeline, scan, extractor).Tickets
            .FirstOrDefault(t => t.Id.Equals(ticketId.Trim(), StringComparison.OrdinalIgnoreCase));
        var keep = new HashSet<ActivityEvent>(ticket?.Events ?? [], ReferenceEqualityComparer.Instance);

        var days = timeline.Days
            .Select(day => day with
            {
                Repositories = [.. day.Repositories
                    .Select(r => r with { Events = [.. r.Events.Where(keep.Contains)] })
                    .Where(r => r.Events.Count > 0)],
            })
            .Where(day => day.Repositories.Count > 0)
            .ToList();

        return timeline with { Days = days };
    }
}

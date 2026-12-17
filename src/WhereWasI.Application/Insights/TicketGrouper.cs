using WhereWasI.Application.Scanning;
using WhereWasI.Application.Timelines;
using WhereWasI.Domain;

namespace WhereWasI.Application.Insights;

/// <summary>Everything on the timeline that mentions one ticket.</summary>
/// <param name="Id">The ticket ID in upper case, e.g. <c>ABC-123</c>.</param>
/// <param name="Events">The events that mention it, newest first; never empty.</param>
/// <param name="Repositories">Repositories with such events, most recently active first; never empty.</param>
/// <param name="FirstActivity">Timestamp of the oldest event.</param>
/// <param name="LastActivity">Timestamp of the newest event.</param>
public sealed record TicketActivity(
    string Id,
    IReadOnlyList<ActivityEvent> Events,
    IReadOnlyList<RepositoryInfo> Repositories,
    DateTimeOffset FirstActivity,
    DateTimeOffset LastActivity);

/// <summary>The timeline's events grouped by ticket.</summary>
/// <param name="Tickets">One entry per ticket, most recently active first (ties by ID).</param>
/// <param name="EventsWithoutTicket">How many timeline events mention no ticket at all.</param>
public sealed record TicketReport(IReadOnlyList<TicketActivity> Tickets, int EventsWithoutTicket);

/// <summary>Groups timeline events by the ticket IDs found in their branch names and messages.</summary>
/// <remarks>
/// <para>
/// A pure function of its inputs, like <see cref="Timelines.TimelineBuilder"/>, so front ends compute it again
/// whenever filters change. It groups whatever the timeline contains, so it follows the timeline's filters.
/// </para>
/// <para>
/// Where IDs are looked for: commits in their subject and branch; stashes in their message and branch; reflog
/// entries in the branch they move to or merge (ignoring case, like branch names) and the commit subject they
/// quote (respecting case, like messages), as <see cref="ReflogDescriber.Mentions"/> reads them, so switching away
/// from a ticket branch does not count for that ticket; uncommitted changes in the repository's current branch,
/// taken from the scan because the event itself has no branch.
/// </para>
/// <para>An event that mentions several tickets appears in each of their groups.</para>
/// </remarks>
public static class TicketGrouper
{
    /// <summary>Groups the events of <paramref name="timeline"/> by ticket.</summary>
    /// <param name="timeline">The timeline to analyse, as built by <see cref="Timelines.TimelineBuilder"/>.</param>
    /// <param name="scan">The scan the timeline was built from; supplies each repository's current branch.</param>
    /// <param name="extractor">Finds the ticket IDs; see <see cref="TicketExtractor.Create"/>.</param>
    /// <returns>The tickets, most recently active first, and the number of events without a ticket.</returns>
    public static TicketReport Group(Timeline timeline, ScanResult scan, TicketExtractor extractor)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(extractor);

        var currentBranches = scan.Snapshots.ToDictionary(s => s.Repository, s => s.WorkingTree.CurrentBranch);
        var byTicket = new Dictionary<string, List<ActivityEvent>>(StringComparer.Ordinal);
        var withoutTicket = 0;

        foreach (var activity in timeline.Days.SelectMany(d => d.Repositories).SelectMany(r => r.Events))
        {
            var ids = TicketsOf(activity, extractor, currentBranches);
            if (ids.Count == 0)
            {
                withoutTicket++;
            }

            foreach (var id in ids)
            {
                if (!byTicket.TryGetValue(id, out var events))
                {
                    events = [];
                    byTicket[id] = events;
                }

                events.Add(activity);
            }
        }

        var tickets = byTicket
            .Select(t => ToTicket(t.Key, t.Value))
            .OrderByDescending(t => t.LastActivity)
            .ThenBy(t => t.Id, StringComparer.Ordinal)
            .ToList();

        return new TicketReport(tickets, withoutTicket);
    }

    /// <summary>The distinct ticket IDs one event mentions.</summary>
    /// <param name="activity">The event.</param>
    /// <param name="extractor">Finds the IDs.</param>
    /// <param name="currentBranches">Each scanned repository's checked-out branch, for uncommitted changes.</param>
    /// <returns>Distinct upper-case IDs; empty when the event mentions none.</returns>
    private static HashSet<string> TicketsOf(
        ActivityEvent activity,
        TicketExtractor extractor,
        Dictionary<RepositoryInfo, string?> currentBranches)
    {
        IEnumerable<string> ids = activity switch
        {
            CommitEvent c => extractor.FindInMessage(c.Commit.Subject).Concat(extractor.FindInBranch(c.Commit.Branch)),
            StashEvent s => extractor.FindInMessage(s.Stash.Message).Concat(extractor.FindInBranch(s.Stash.Branch)),
            ReflogEvent r => ReflogTickets(r.Entry, extractor),
            WorkingChangeEvent w => extractor.FindInBranch(currentBranches.GetValueOrDefault(w.Repository)),
            _ => [],
        };

        return ids.ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The ticket IDs in the branch a reflog entry moves to or merges and in the subject it quotes.</summary>
    /// <param name="entry">The reflog entry.</param>
    /// <param name="extractor">Finds the IDs.</param>
    /// <returns>The IDs, possibly repeated.</returns>
    private static IEnumerable<string> ReflogTickets(ReflogEntry entry, TicketExtractor extractor)
    {
        var (branch, subject) = ReflogDescriber.Mentions(entry);
        return extractor.FindInBranch(branch).Concat(extractor.FindInMessage(subject));
    }

    /// <summary>Builds the group for one ticket.</summary>
    /// <param name="id">The ticket ID.</param>
    /// <param name="events">Its events, in any order; not empty.</param>
    /// <returns>The group with events newest first and repositories most recently active first.</returns>
    private static TicketActivity ToTicket(string id, List<ActivityEvent> events)
    {
        var ordered = events.OrderByDescending(e => e.Timestamp).ToList();
        var repositories = ordered.Select(e => e.Repository).Distinct().ToList();
        return new TicketActivity(id, ordered, repositories, ordered[^1].Timestamp, ordered[0].Timestamp);
    }
}

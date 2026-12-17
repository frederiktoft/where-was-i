using WhereWasI.Application.Insights;
using WhereWasI.Cli.Output;
using WhereWasI.Domain;
using static WhereWasI.Cli.Tests.TestData;

namespace WhereWasI.Cli.Tests;

/// <summary>
/// Tests for <c>timeline --ticket</c> (<see cref="TicketFilter"/>) and the <c>tickets</c> output
/// (<see cref="TicketsJson"/>, <see cref="TicketsTextRenderer"/>).
/// </summary>
public sealed class TicketTests
{
    /// <summary>
    /// Two repositories over two days: <c>a</c> has ABC-1 in a commit subject, a reflog message and (a day earlier)
    /// a branch name, plus a commit without a ticket; <c>b</c> has only a commit for XY-9.
    /// </summary>
    private static readonly Application.Scanning.ScanResult TwoTickets = Scan(
        Snapshot(
            Repo("a"),
            commits:
            [
                Commit("c1", Nine, "ABC-1 Fix login"),
                Commit("c2", Nine.AddMinutes(10), "Unrelated"),
                Commit("c3", Nine.AddDays(-1), "Start", branch: "feature/abc-1-login"),
            ],
            reflog: [Reflog("r1", Nine.AddMinutes(20), ReflogAction.Checkout, "checkout: moving from main to feature/abc-1-login")]),
        Snapshot(Repo("b"), commits: [Commit("c4", Nine.AddMinutes(30), "XY-9 Other")]));

    [Fact]
    public void Ticket_filter_keeps_only_that_tickets_events_ignoring_case()
    {
        var timeline = TimelineOf(TwoTickets);

        var filtered = TicketFilter.Apply(timeline, TwoTickets, TicketExtractor.Default, " abc-1 ");

        Assert.Equal(2, filtered.Days.Count);
        var repository = Assert.Single(filtered.Days[0].Repositories);
        Assert.Equal("a", repository.Repository.Name);
        Assert.Equal(["r1", "c1"], repository.Events.Select(Sha));
        Assert.Equal(["c3"], Assert.Single(filtered.Days[1].Repositories).Events.Select(Sha));
    }

    [Fact]
    public void Ticket_filter_keeps_the_time_range_even_when_nothing_matches()
    {
        var timeline = TimelineOf(TwoTickets);

        var filtered = TicketFilter.Apply(timeline, TwoTickets, TicketExtractor.Default, "NOPE-1");

        Assert.Empty(filtered.Days);
        Assert.Equal(timeline.Range, filtered.Range);
        Assert.Equal(Week, TicketFilter.Apply(timeline, TwoTickets, TicketExtractor.Default, "ABC-1").Range);
    }

    [Fact]
    public void Tickets_json_lists_counts_repositories_and_events_without_ticket()
    {
        var timeline = TimelineOf(TwoTickets);
        var report = TicketGrouper.Group(timeline, TwoTickets, TicketExtractor.Default);

        var document = TicketsJson.Map(report, timeline, TwoTickets, onlyMine: true, pattern: " ", repositoryFilter: null, PlusOne);

        Assert.Null(document.Pattern);
        Assert.Equal(1, document.EventsWithoutTicket);
        Assert.Equal(["XY-9", "ABC-1"], document.Tickets.Select(t => t.Id));
        var abc = document.Tickets[1];
        Assert.Equal(3, abc.EventCount);
        Assert.Equal([new RepositoryRefDto("a", @"C:\src\a")], abc.Repositories);
        Assert.Equal(Nine.AddDays(-1), abc.FirstActivity);
        Assert.Equal(TimeSpan.FromHours(1), abc.FirstActivity.Offset);
        Assert.Equal(Nine.AddMinutes(20), abc.LastActivity);
        Assert.Equal(new RangeDto(Week.From, Week.To), document.Range);
    }

    [Fact]
    public void Tickets_text_shows_a_row_per_ticket_and_the_events_without_ticket()
    {
        var timeline = TimelineOf(TwoTickets);
        var report = TicketGrouper.Group(timeline, TwoTickets, TicketExtractor.Default);

        var output = Render(console => TicketsTextRenderer.Render(console, report, timeline, TwoTickets, null, TimeZoneInfo.Utc));

        Assert.Contains("built-in ticket pattern", output, StringComparison.Ordinal);
        Assert.Matches(@"ABC-1\W+3\W+a\W+Tue 15 Dec 09:00\W+Wed 16 Dec 09:20", output);
        Assert.Contains("1 event mentions no ticket.", output, StringComparison.Ordinal);
    }

    /// <summary>The commit or reflog SHA of an event, to identify it in assertions.</summary>
    private static string Sha(ActivityEvent activity) => activity switch
    {
        CommitEvent c => c.Commit.Sha,
        ReflogEvent r => r.Entry.Sha,
        _ => activity.GetType().Name,
    };
}

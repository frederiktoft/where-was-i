using System.Globalization;
using Spectre.Console;
using WhereWasI.Application.Insights;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Output;

/// <summary>
/// Writes the <c>tickets</c> command's human-readable output: a header, a table with one row per ticket (events,
/// repositories, first and last activity), how many events mention no ticket, and repositories that could not be scanned.
/// </summary>
internal static class TicketsTextRenderer
{
    /// <summary>Writes the ticket report to the console.</summary>
    /// <param name="console">Where to write: <see cref="AnsiConsole.Console"/>, or a string-backed console in tests.</param>
    /// <param name="report">The tickets and the number of events without one.</param>
    /// <param name="timeline">The timeline the report was built from; supplies the range.</param>
    /// <param name="scan">The scan the timeline was built from; supplies the repository count and scan errors.</param>
    /// <param name="pattern">The configured custom ticket pattern, shown in the header; null or blank for the built-in one.</param>
    /// <param name="timeZone">Time zone for displayed times (the local zone).</param>
    public static void Render(IAnsiConsole console, TicketReport report, Timeline timeline, ScanResult scan, string? pattern, TimeZoneInfo timeZone)
    {
        var patternText = string.IsNullOrWhiteSpace(pattern) ? "built-in ticket pattern (ABC-123)" : $"ticket pattern {pattern}";
        console.MarkupLine(Invariant(
            $"[dim]{TimelineTextRenderer.RangeText(timeline.Range, timeZone)} · {scan.Snapshots.Count} repositories · {Markup.Escape(patternText)}[/]"));

        if (report.Tickets.Count == 0)
        {
            console.MarkupLine("[yellow]No ticket IDs found in this period.[/]");
        }
        else
        {
            var table = new Table().Border(TableBorder.Rounded).AddColumns("Ticket", "Events", "Repositories", "First", "Last");
            table.Columns[1].RightAligned();
            foreach (var ticket in report.Tickets)
            {
                table.AddRow(
                    $"[bold]{Markup.Escape(ticket.Id)}[/]",
                    ticket.Events.Count.ToString(CultureInfo.InvariantCulture),
                    $"[cyan]{Markup.Escape(string.Join(Environment.NewLine, ticket.Repositories.Select(r => r.Name)))}[/]",
                    When(ticket.FirstActivity, timeZone),
                    When(ticket.LastActivity, timeZone));
            }

            console.Write(table);
        }

        var without = report.EventsWithoutTicket;
        console.MarkupLine(Invariant($"[dim]{without} event{(without == 1 ? "" : "s")} mention{(without == 1 ? "s" : "")} no ticket.[/]"));

        var failed = scan.Snapshots.Where(s => s.Error is not null).ToList();
        if (failed.Count > 0)
        {
            console.WriteLine();
            console.MarkupLine("[bold red]Could not scan:[/]");
            foreach (var snapshot in failed)
            {
                console.MarkupLine($"  [red]{Markup.Escape(snapshot.Repository.Name)}[/]: {Markup.Escape(snapshot.Error!)}");
            }
        }
    }

    /// <summary>Formats a timestamp as local day and time, e.g. <c>Thu 17 Dec 14:05</c>.</summary>
    /// <param name="timestamp">The timestamp.</param>
    /// <param name="timeZone">Time zone to show it in.</param>
    private static string When(DateTimeOffset timestamp, TimeZoneInfo timeZone) =>
        TimeZoneInfo.ConvertTime(timestamp, timeZone).ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Formats an interpolated string with the invariant culture, so dates and numbers do not depend on the OS locale.</summary>
    private static string Invariant(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);
}

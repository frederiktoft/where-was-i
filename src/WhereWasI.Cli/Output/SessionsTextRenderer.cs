using System.Globalization;
using Spectre.Console;
using WhereWasI.Application.Insights;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Output;

/// <summary>
/// Writes the <c>sessions</c> command's human-readable output: a header that says the times are estimates and how
/// they are made, then per day (newest first) the estimated total, the sessions with local start and end times and
/// repositories, and the estimated time per repository; finally the total and any repositories that could not be scanned.
/// </summary>
/// <remarks>Every duration is prefixed with <c>~</c>, the same mark the timeline uses for approximate times.</remarks>
internal static class SessionsTextRenderer
{
    /// <summary>Writes the estimate to the console.</summary>
    /// <param name="console">Where to write: <see cref="AnsiConsole.Console"/>, or a string-backed console in tests.</param>
    /// <param name="days">The estimate, newest day first.</param>
    /// <param name="range">The period that was estimated.</param>
    /// <param name="scan">The scan the estimate was made from; supplies the repository count and scan errors.</param>
    /// <param name="sessionGap">The session gap used, shown in the header.</param>
    /// <param name="leadIn">The lead-in used, shown in the header.</param>
    /// <param name="timeZone">Time zone for displayed times (the local zone).</param>
    public static void Render(
        IAnsiConsole console,
        IReadOnlyList<WorkDay> days,
        DateRange range,
        ScanResult scan,
        TimeSpan sessionGap,
        TimeSpan leadIn,
        TimeZoneInfo timeZone)
    {
        console.MarkupLine(Invariant(
            $"[dim]{TimelineTextRenderer.RangeText(range, timeZone)} · {scan.Snapshots.Count} repositories · estimated time: pauses up to {SessionsJson.Minutes(sessionGap)} min continue a session, +{SessionsJson.Minutes(leadIn)} min before each session[/]"));

        if (days.Count == 0)
        {
            console.MarkupLine("[yellow]No activity of yours to estimate in this period.[/]");
        }

        foreach (var day in days)
        {
            console.WriteLine();
            console.MarkupLine($"[bold underline]{day.Date.ToString("dddd d MMM yyyy", CultureInfo.InvariantCulture)}[/]  [bold]{Duration(day.EstimatedDuration)}[/]");

            console.MarkupLine("  [dim]Sessions[/]");
            foreach (var session in day.Sessions)
            {
                var start = TimeZoneInfo.ConvertTime(session.Start, timeZone);
                var end = TimeZoneInfo.ConvertTime(session.End, timeZone);
                var names = string.Join(", ", session.Repositories.Select(r => r.Name));
                console.MarkupLine(Invariant(
                    $"    {start:HH:mm}–{end:HH:mm}  {Duration(session.EstimatedDuration),-8}  [cyan]{Markup.Escape(names)}[/]"));
            }

            console.MarkupLine("  [dim]Repositories[/]");
            var width = day.Repositories.Max(r => r.Repository.Name.Length);
            foreach (var repository in day.Repositories)
            {
                var sessions = repository.SessionCount == 1 ? "1 session" : Invariant($"{repository.SessionCount} sessions");
                console.MarkupLine(Invariant(
                    $"    [cyan]{Markup.Escape(repository.Repository.Name.PadRight(width))}[/]  {Duration(repository.EstimatedDuration),-8}  [dim]{sessions}[/]"));
            }
        }

        if (days.Count > 0)
        {
            var total = days.Aggregate(TimeSpan.Zero, (sum, d) => sum + d.EstimatedDuration);
            console.WriteLine();
            console.MarkupLine(Invariant($"[bold]Total {Duration(total)}[/] over {days.Count} day{(days.Count == 1 ? "" : "s")} (estimated)"));
            console.MarkupLine("[dim]Times are estimates from your activity, not measurements. Each repository's time is estimated from its own events, so they can add up to more than the day when you switch between repositories.[/]");
        }

        var failed = scan.Snapshots.Where(s => s.Error is not null).ToList();
        if (failed.Count > 0)
        {
            console.WriteLine();
            console.MarkupLine("[bold red]Could not scan (not included):[/]");
            foreach (var snapshot in failed)
            {
                console.MarkupLine($"  [red]{Markup.Escape(snapshot.Repository.Name)}[/]: {Markup.Escape(snapshot.Error!)}");
            }
        }
    }

    /// <summary>Formats an estimated duration rounded to whole minutes, e.g. <c>~45m</c> or <c>~1h 05m</c>.</summary>
    /// <param name="duration">The estimated duration.</param>
    /// <returns>The text, always starting with <c>~</c>.</returns>
    internal static string Duration(TimeSpan duration)
    {
        var minutes = SessionsJson.Minutes(duration);
        return minutes < 60 ? Invariant($"~{minutes}m") : Invariant($"~{minutes / 60}h {minutes % 60:00}m");
    }

    /// <summary>Formats an interpolated string with the invariant culture, so dates and numbers do not depend on the OS locale.</summary>
    private static string Invariant(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);
}

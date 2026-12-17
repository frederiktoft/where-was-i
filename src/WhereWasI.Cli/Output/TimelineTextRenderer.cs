using System.Globalization;
using Spectre.Console;
using WhereWasI.Application.Scanning;
using WhereWasI.Application.Timelines;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Output;

/// <summary>
/// Writes the <c>timeline</c> command's human-readable output: a header with the period, then each day
/// (newest first) with its repositories and events, then the repositories that could not be scanned.
/// </summary>
internal static class TimelineTextRenderer
{
    /// <summary>
    /// Maximum uncommitted changes listed per repository per day; the rest are summarized in one line.
    /// </summary>
    /// <remarks>
    /// Keeps the text readable when a repository has many untracked or generated files. Commits and stashes are
    /// never capped, and <c>--format json</c> always lists every change.
    /// </remarks>
    private const int MaxChangesPerRepositoryDay = 10;

    /// <summary>
    /// Formats the range for the header with an inclusive end, e.g. "Fri 11 Dec – Thu 17 Dec" for a range that
    /// ends at midnight on the 18th, or "Thu 17 Dec" for a single whole day.
    /// </summary>
    /// <param name="range">The half-open range to describe.</param>
    /// <param name="timeZone">Time zone for the displayed dates and times.</param>
    /// <returns>The text; times are only shown for an end that is not at midnight.</returns>
    internal static string RangeText(DateRange range, TimeZoneInfo timeZone)
    {
        var from = TimeZoneInfo.ConvertTime(range.From, timeZone);
        var to = TimeZoneInfo.ConvertTime(range.To, timeZone);
        var fromText = from.ToString(from.TimeOfDay == TimeSpan.Zero ? "ddd d MMM" : "ddd d MMM HH:mm", CultureInfo.InvariantCulture);
        if (to.TimeOfDay != TimeSpan.Zero)
        {
            return Invariant($"{fromText} – {to:ddd d MMM HH:mm}");
        }

        var lastDay = to.AddDays(-1);
        return from.TimeOfDay == TimeSpan.Zero && from.Date == lastDay.Date
            ? fromText
            : Invariant($"{fromText} – {lastDay:ddd d MMM}");
    }

    /// <summary>Writes the timeline to the console.</summary>
    /// <param name="console">Where to write: <see cref="AnsiConsole.Console"/>, or a string-backed console in tests.</param>
    /// <param name="timeline">The filtered timeline to write.</param>
    /// <param name="scan">The scan the timeline was built from; supplies identity, repository count and scan errors.</param>
    /// <param name="query">The filters used; decides whether the header says "commits by" you or all authors.</param>
    /// <param name="timeZone">Time zone for displayed times (the local zone).</param>
    public static void Render(IAnsiConsole console, Timeline timeline, ScanResult scan, TimelineQuery query, TimeZoneInfo timeZone)
    {
        var who = query.OnlyMine
            ? $"commits by {(scan.Identity.Emails.Count == 0 ? "(no e-mail configured)" : string.Join(", ", scan.Identity.Emails))}"
            : "commits by all authors";
        console.MarkupLine(Invariant($"[dim]{RangeText(timeline.Range, timeZone)} · {scan.Snapshots.Count} repositories · {Markup.Escape(who)}[/]"));

        if (timeline.Days.Count == 0)
        {
            console.MarkupLine("[yellow]No activity found in this period.[/]");
        }

        foreach (var day in timeline.Days)
        {
            console.WriteLine();
            console.MarkupLine($"[bold underline]{day.Date.ToString("dddd d MMM yyyy", CultureInfo.InvariantCulture)}[/]");
            foreach (var repository in day.Repositories)
            {
                console.MarkupLine($"  [bold cyan]{Markup.Escape(repository.Repository.Name)}[/]");
                var changes = 0;
                foreach (var activity in repository.Events)
                {
                    // Count every change but print only the first MaxChangesPerRepositoryDay (events are newest first).
                    if (activity is WorkingChangeEvent && ++changes > MaxChangesPerRepositoryDay)
                    {
                        continue;
                    }

                    var time = TimeZoneInfo.ConvertTime(activity.Timestamp, timeZone).ToString("HH:mm", CultureInfo.InvariantCulture);
                    console.MarkupLine($"    {Describe(activity, time)}");
                }

                if (changes > MaxChangesPerRepositoryDay)
                {
                    console.MarkupLine(Invariant(
                        $"    [dim]… {changes - MaxChangesPerRepositoryDay} more uncommitted changes (--format json lists all)[/]"));
                }
            }
        }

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

    /// <summary>
    /// Formats one event as a markup line: time, a colored symbol (● commit, ± change, ≡ stash, ↪ reflog) and details.
    /// A <c>~</c> before the time marks an approximate timestamp; otherwise a space keeps the columns aligned.
    /// </summary>
    /// <param name="activity">The event to describe.</param>
    /// <param name="time">The event's local time, already formatted as <c>HH:mm</c>.</param>
    private static string Describe(ActivityEvent activity, string time) => activity switch
    {
        CommitEvent c => DescribeCommit(c, time),
        WorkingChangeEvent w =>
            $"{(w.TimestampIsApproximate ? "~" : " ")}{time} [yellow]±[/] [yellow]{Area(w.Entry.Area),-10}[/] {(w.Entry.Area == WorkingTreeArea.Untracked ? "" : Kind(w.Entry.Kind)),-12} "
            + Markup.Escape(w.Entry.OldPath is null ? w.Entry.Path : $"{w.Entry.OldPath} -> {w.Entry.Path}"),
        StashEvent s =>
            $" {time} [magenta]≡[/] [magenta]stash@{{{s.Stash.Index}}}[/] {Markup.Escape(s.Stash.Message)}",
        ReflogEvent r => $" {time} [blue]↪[/] {DescribeReflog(r.Entry)}",
        _ => $" {time} {Markup.Escape(activity.ToString())}",
    };

    /// <summary>
    /// Formats a commit: short hash, subject, branch, an "unpushed" marker when it is not on any remote,
    /// and file and line counts.
    /// </summary>
    /// <param name="c">The commit event.</param>
    /// <param name="time">The commit's local time, already formatted as <c>HH:mm</c>.</param>
    private static string DescribeCommit(CommitEvent c, string time)
    {
        var files = c.Commit.Files;
        var added = files.Sum(f => f.LinesAdded ?? 0);
        var deleted = files.Sum(f => f.LinesDeleted ?? 0);
        var branch = c.Commit.Branch is null ? string.Empty : $" [blue]({Markup.Escape(c.Commit.Branch)})[/]";
        var unpushed = c.IsPushed ? string.Empty : " [bold red]unpushed[/]";
        var stats = Invariant($"[dim]{files.Count} file{(files.Count == 1 ? "" : "s")}[/] [green]+{added}[/] [red]-{deleted}[/]");
        return $" {time} [green]●[/] [dim]{c.Commit.ShortSha}[/] {Markup.Escape(c.Commit.Subject)}{branch}{unpushed} {stats}";
    }

    /// <summary>Reflog wording as markup: hashes dimmed and branch names blue, as in commit lines; git's text escaped.</summary>
    private static readonly ReflogFormat ReflogMarkup =
        new(name => $"[blue]{Markup.Escape(name)}[/]", sha => $"[dim]{Markup.Escape(sha)}[/]", text => Markup.Escape(ReflogDescriber.SingleLine(text)));

    /// <summary>Describes a reflog entry as markup, in the shared wording of <see cref="ReflogDescriber"/>.</summary>
    /// <param name="entry">The reflog entry.</param>
    /// <returns>The escaped markup, without time and symbol.</returns>
    internal static string DescribeReflog(ReflogEntry entry) => ReflogDescriber.Describe(entry, ReflogMarkup);

    /// <summary>The working tree area as a lowercase word, e.g. "staged".</summary>
    private static string Area(WorkingTreeArea area) => area.ToString().ToLowerInvariant();

    /// <summary>The change kind as a lowercase word, e.g. "modified".</summary>
    private static string Kind(FileChangeKind kind) => kind.ToString().ToLowerInvariant();

    /// <summary>Formats an interpolated string with the invariant culture, so dates and numbers do not depend on the OS locale.</summary>
    private static string Invariant(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);

}

using System.Globalization;
using Spectre.Console;
using WhereWasI.Application.Scanning;
using WhereWasI.Application.Timelines;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Output;

internal static class TimelineTextRenderer
{
    private const int MaxChangesPerRepositoryDay = 10;

    public static void Render(Timeline timeline, ScanResult scan, TimelineQuery query, TimeZoneInfo timeZone)
    {
        var console = AnsiConsole.Console;
        var from = TimeZoneInfo.ConvertTime(timeline.Range.From, timeZone);
        var to = TimeZoneInfo.ConvertTime(timeline.Range.To, timeZone);
        var who = query.OnlyMine
            ? $"commits by {(scan.Identity.Emails.Count == 0 ? "(no e-mail configured)" : string.Join(", ", scan.Identity.Emails))}"
            : "commits by all authors";
        console.MarkupLine(Invariant($"[dim]{from:ddd d MMM HH:mm} – {to:ddd d MMM HH:mm} · {scan.Snapshots.Count} repositories · {Markup.Escape(who)}[/]"));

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

    private static string Describe(ActivityEvent activity, string time) => activity switch
    {
        CommitEvent c => DescribeCommit(c, time),
        WorkingChangeEvent w =>
            $"{(w.TimestampIsApproximate ? "~" : " ")}{time} [yellow]±[/] [yellow]{Area(w.Entry.Area),-10}[/] {(w.Entry.Area == WorkingTreeArea.Untracked ? "" : Kind(w.Entry.Kind)),-12} "
            + Markup.Escape(w.Entry.OldPath is null ? w.Entry.Path : $"{w.Entry.OldPath} -> {w.Entry.Path}"),
        StashEvent s =>
            $" {time} [magenta]≡[/] [magenta]stash@{{{s.Stash.Index}}}[/] {Markup.Escape(s.Stash.Message)}",
        _ => $" {time} {Markup.Escape(activity.ToString())}",
    };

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

    private static string Area(WorkingTreeArea area) => area.ToString().ToLowerInvariant();

    private static string Kind(FileChangeKind kind) => kind.ToString().ToLowerInvariant();

    private static string Invariant(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);
}

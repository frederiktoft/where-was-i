using System.Globalization;
using Spectre.Console;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Output;

/// <summary>Writes the <c>status</c> command's human-readable output: one table row per repository.</summary>
internal static class StatusTextRenderer
{
    /// <summary>
    /// Writes a table with branch, last activity, uncommitted changes, unpushed commits, stashes and warnings
    /// for each repository, or a notice when no repositories were found.
    /// </summary>
    /// <param name="overviews">The repositories to show, in display order.</param>
    /// <param name="now">Reference time for the relative "last activity" column (the scan time).</param>
    public static void Render(IReadOnlyList<RepositoryOverview> overviews, DateTimeOffset now)
    {
        if (overviews.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No repositories found.[/]");
            return;
        }

        var table = new Table().Border(TableBorder.Rounded)
            .AddColumns("Repository", "Branch", "Last activity", "Changes", "Unpushed", "Stashes", "Warnings");

        foreach (var o in overviews)
        {
            table.AddRow(
                $"[bold]{Markup.Escape(o.Repository.Name)}[/]",
                Branch(o),
                o.LastActivity is { } last ? Relative(now - last) : "[dim]-[/]",
                Changes(o),
                o.UnpushedCount is { } unpushed ? Count(unpushed, "red") : "[dim]-[/]",
                Count(o.StashCount, "magenta"),
                Warnings(o));
        }

        AnsiConsole.Write(table);
    }

    /// <summary>The current branch, "(detached)" for a detached HEAD, or a dash (e.g. no commits yet or scan failed).</summary>
    private static string Branch(RepositoryOverview o) =>
        o.CurrentBranch is not null ? Markup.Escape(o.CurrentBranch)
        : o.Warnings.Any(w => w.Kind == WarningKind.DetachedHead) ? "[dim](detached)[/]"
        : "[dim]-[/]";

    /// <summary>Summarizes uncommitted changes, e.g. "2 staged, 1 untracked", or a dimmed "clean".</summary>
    private static string Changes(RepositoryOverview o)
    {
        var parts = new[]
        {
            (o.StagedCount, "staged"),
            (o.UnstagedCount, "unstaged"),
            (o.UntrackedCount, "untracked"),
            (o.ConflictedCount, "conflicted"),
        }
        .Where(p => p.Item1 > 0)
        .Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Item1} {p.Item2}"))
        .ToList();
        return parts.Count == 0 ? "[dim]clean[/]" : $"[yellow]{string.Join(", ", parts)}[/]";
    }

    /// <summary>Formats a count in <paramref name="color"/>, or a dimmed 0 so non-zero values stand out.</summary>
    /// <param name="value">The count.</param>
    /// <param name="color">Spectre.Console color name used when <paramref name="value"/> is non-zero.</param>
    private static string Count(int value, string color) =>
        value == 0 ? "[dim]0[/]" : string.Create(CultureInfo.InvariantCulture, $"[{color}]{value}[/]");

    /// <summary>
    /// One line per warning, with the scan error (if any) first in red. The <see cref="WarningKind.ScanFailed"/>
    /// warning is skipped because it repeats that error.
    /// </summary>
    private static string Warnings(RepositoryOverview o)
    {
        var lines = o.Warnings
            .Where(w => w.Kind != WarningKind.ScanFailed)
            .Select(w => $"[yellow]{Markup.Escape(w.Message)}[/]")
            .ToList();
        if (o.Error is not null)
        {
            lines.Insert(0, $"[red]{Markup.Escape(o.Error)}[/]");
        }

        return lines.Count == 0 ? string.Empty : string.Join(Environment.NewLine, lines);
    }

    /// <summary>Formats an age compactly: "just now", "5m ago", "3h ago", "12d ago", or months ("4mo ago") from 60 days on.</summary>
    private static string Relative(TimeSpan age) => age switch
    {
        { TotalMinutes: < 1 } => "just now",
        { TotalHours: < 1 } => string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalMinutes}m ago"),
        { TotalDays: < 1 } => string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalHours}h ago"),
        { TotalDays: < 60 } => string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalDays}d ago"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{(int)(age.TotalDays / 30)}mo ago"),
    };
}

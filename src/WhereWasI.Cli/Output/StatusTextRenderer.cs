using System.Globalization;
using Spectre.Console;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Output;

internal static class StatusTextRenderer
{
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
                Count(o.UnpushedCount, "red"),
                Count(o.StashCount, "magenta"),
                Warnings(o));
        }

        AnsiConsole.Write(table);
    }

    private static string Branch(RepositoryOverview o) =>
        o.CurrentBranch is not null ? Markup.Escape(o.CurrentBranch)
        : o.Warnings.Any(w => w.Kind == WarningKind.DetachedHead) ? "[dim](detached)[/]"
        : "[dim]-[/]";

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

    private static string Count(int value, string color) =>
        value == 0 ? "[dim]0[/]" : string.Create(CultureInfo.InvariantCulture, $"[{color}]{value}[/]");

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

    private static string Relative(TimeSpan age) => age switch
    {
        { TotalMinutes: < 1 } => "just now",
        { TotalHours: < 1 } => string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalMinutes}m ago"),
        { TotalDays: < 1 } => string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalHours}h ago"),
        { TotalDays: < 60 } => string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalDays}d ago"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{(int)(age.TotalDays / 30)}mo ago"),
    };
}

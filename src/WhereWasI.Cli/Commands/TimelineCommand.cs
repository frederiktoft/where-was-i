using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Exports;
using WhereWasI.Application.Scanning;
using WhereWasI.Application.Timelines;
using WhereWasI.Cli.Output;
using WhereWasI.Cli.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Commands;

/// <summary>
/// Builds the <c>timeline</c> command: what you worked on, grouped by local day and repository.
/// </summary>
internal static class TimelineCommand
{
    /// <summary>
    /// Maps the <c>--kind</c> values (<c>commit</c>, <c>change</c>, <c>stash</c>, <c>reflog</c>; case-insensitive) to
    /// <see cref="ActivityKind"/>. Also used to write the kind filter back as names in the JSON output.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, ActivityKind> KindNames = new Dictionary<string, ActivityKind>(StringComparer.OrdinalIgnoreCase)
    {
        ["commit"] = ActivityKind.Commit,
        ["change"] = ActivityKind.WorkingChange,
        ["stash"] = ActivityKind.Stash,
        ["reflog"] = ActivityKind.Reflog,
    };

    /// <summary>
    /// Builds the <c>timeline</c> command: resolves the period from <c>--since</c>/<c>--until</c>, scans the
    /// roots, filters with the options and prints text, JSON or Markdown.
    /// </summary>
    /// <param name="settingsOption">The global <c>--settings</c> option, read to locate the settings file.</param>
    /// <remarks>
    /// See <see cref="PeriodOptions"/> for how the period is resolved; exits with 2 when <c>--until</c> resolves to
    /// before <c>--since</c>. With <c>--ticket</c>, exits with 1 before scanning when the configured ticket pattern is
    /// invalid.
    /// </remarks>
    public static Command Create(Option<string?> settingsOption)
    {
        var roots = CommonOptions.Roots();
        var emails = CommonOptions.Emails();
        var format = CommonOptions.Format(CommonOptions.Markdown);
        var period = new PeriodOptions();
        var allAuthors = CommonOptions.AllAuthors();
        var repo = CommonOptions.Repository();
        var search = new Option<string>("--search")
        {
            Description = "Only events whose commit subject, commit hash prefix, file path, branch, stash message or reflog message contains this text.",
            HelpName = "text",
        };
        var kinds = new Option<string[]>("--kind")
        {
            Description = "Only these event kinds (repeatable).",
        };
        kinds.AcceptOnlyFromAmong([.. KindNames.Keys]);
        var ticket = new Option<string>("--ticket")
        {
            Description = "Only events that mention this ticket ID, e.g. ABC-123 (case-insensitive; see the tickets command).",
            HelpName = "id",
        };

        var command = new Command("timeline", "Show what you worked on, day by day.")
        {
            roots, period.Since, period.Until, allAuthors, repo, search, kinds, ticket, emails, format,
        };

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            using var services = ScanRunner.BuildServices(parseResult.GetValue(settingsOption));
            var stored = await services.GetRequiredService<ISettingsStore>().LoadAsync(cancellationToken);
            var settings = ScanRunner.ApplyOverrides(stored, parseResult.GetValue(roots), parseResult.GetValue(emails));
            if (settings is null)
            {
                return 1;
            }

            var timeZone = TimeZoneInfo.Local;
            if (period.Resolve(parseResult, settings.DefaultDays, DateTimeOffset.Now, timeZone) is not { } range)
            {
                return 2;
            }

            var ticketId = parseResult.GetValue(ticket) is { } t && !string.IsNullOrWhiteSpace(t) ? t.Trim().ToUpperInvariant() : null;
            var extractor = ticketId is null ? null : ScanRunner.CreateTicketExtractor(settings);
            if (ticketId is not null && extractor is null)
            {
                return 1;
            }

            var outputFormat = parseResult.GetValue(format);
            var scan = await ScanRunner.ScanAsync(services, settings, range, showProgress: outputFormat == CommonOptions.Text, cancellationToken);

            var selectedKinds = parseResult.GetValue(kinds) is { Length: > 0 } k ? k.Select(name => KindNames[name]).ToHashSet() : null;
            var query = new TimelineQuery(
                OnlyMine: !parseResult.GetValue(allAuthors),
                Kinds: selectedKinds,
                RepositoryFilter: parseResult.GetValue(repo),
                SearchText: parseResult.GetValue(search));
            var timeline = TimelineBuilder.Build(scan, query, timeZone);
            if (ticketId is not null && extractor is not null)
            {
                timeline = TicketFilter.Apply(timeline, scan, extractor, ticketId);
            }

            switch (outputFormat)
            {
                case CommonOptions.Json:
                    JsonOutput.Write(TimelineJson.Map(timeline, scan, query, ticketId, timeZone));
                    break;
                case CommonOptions.Markdown:
                    Console.Out.Write(MarkdownExporter.Export(timeline, scan.Identity, timeZone));
                    WriteScanErrors(scan);
                    break;
                default:
                    TimelineTextRenderer.Render(AnsiConsole.Console, timeline, scan, query, timeZone);
                    break;
            }

            return 0;
        });

        return command;
    }

    /// <summary>
    /// Lists repositories that could not be scanned on stderr, so Markdown on stdout stays clean for pasting while
    /// the missing activity is still reported.
    /// </summary>
    /// <param name="scan">The scan whose failed repositories to report.</param>
    private static void WriteScanErrors(ScanResult scan)
    {
        foreach (var snapshot in scan.Snapshots.Where(s => s.Error is not null))
        {
            Console.Error.WriteLine($"Could not scan {snapshot.Repository.Name}: {snapshot.Error}");
        }
    }
}

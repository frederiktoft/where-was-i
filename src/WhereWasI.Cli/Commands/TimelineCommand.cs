using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Timelines;
using WhereWasI.Cli.Output;
using WhereWasI.Cli.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Commands;

internal static class TimelineCommand
{
    public static readonly IReadOnlyDictionary<string, ActivityKind> KindNames = new Dictionary<string, ActivityKind>(StringComparer.OrdinalIgnoreCase)
    {
        ["commit"] = ActivityKind.Commit,
        ["change"] = ActivityKind.WorkingChange,
        ["stash"] = ActivityKind.Stash,
    };

    public static Command Create(Option<string?> settingsOption)
    {
        var roots = CommonOptions.Roots();
        var emails = CommonOptions.Emails();
        var format = CommonOptions.Format();
        var since = new Option<string>("--since")
        {
            Description = $"Start of the period ({TimeRangeParser.Help}). Default: the configured number of days, today included.",
            HelpName = "when",
        };
        var until = new Option<string>("--until")
        {
            Description = $"End of the period ({TimeRangeParser.Help}); a day is included. Default: end of today.",
            HelpName = "when",
        };
        AddTimeValidator(since, TimeRangeParser.TryParseSince);
        AddTimeValidator(until, TimeRangeParser.TryParseUntil);
        var allAuthors = new Option<bool>("--all-authors") { Description = "Include commits by other authors." };
        var repo = new Option<string>("--repo")
        {
            Description = "Only repositories whose name contains this text.",
            HelpName = "filter",
        };
        var search = new Option<string>("--search")
        {
            Description = "Only events whose commit subject, file path, branch or stash message contains this text.",
            HelpName = "text",
        };
        var kinds = new Option<string[]>("--kind")
        {
            Description = "Only these event kinds (repeatable).",
        };
        kinds.AcceptOnlyFromAmong([.. KindNames.Keys]);

        var command = new Command("timeline", "Show what you worked on, day by day.")
        {
            roots, since, until, allAuthors, repo, search, kinds, emails, format,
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
            var now = DateTimeOffset.Now;
            var from = parseResult.GetValue(since) is { } sinceText && TimeRangeParser.TryParseSince(sinceText, now, timeZone, out var s)
                ? s
                : TimeRangeParser.StartOfRecentDays(now, timeZone, settings.DefaultDays);
            var to = parseResult.GetValue(until) is { } untilText && TimeRangeParser.TryParseUntil(untilText, now, timeZone, out var u)
                ? u
                : TimeRangeParser.StartOfTomorrow(now, timeZone);
            if (to < from)
            {
                Console.Error.WriteLine("--until must not be before --since.");
                return 2;
            }

            var json = parseResult.GetValue(format) == CommonOptions.Json;
            var scan = await ScanRunner.ScanAsync(services, settings, new DateRange(from, to), showProgress: !json, cancellationToken);

            var selectedKinds = parseResult.GetValue(kinds) is { Length: > 0 } k ? k.Select(name => KindNames[name]).ToHashSet() : null;
            var query = new TimelineQuery(
                OnlyMine: !parseResult.GetValue(allAuthors),
                Kinds: selectedKinds,
                RepositoryFilter: parseResult.GetValue(repo),
                SearchText: parseResult.GetValue(search));
            var timeline = TimelineBuilder.Build(scan, query, timeZone);

            if (json)
            {
                JsonOutput.Write(TimelineJson.Map(timeline, scan, query, timeZone));
            }
            else
            {
                TimelineTextRenderer.Render(timeline, scan, query, timeZone);
            }

            return 0;
        });

        return command;
    }

    private delegate bool TimeParser(string value, DateTimeOffset now, TimeZoneInfo timeZone, out DateTimeOffset result);

    private static void AddTimeValidator(Option<string> option, TimeParser parser) =>
        option.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<string>() is { } value && !parser(value, DateTimeOffset.Now, TimeZoneInfo.Local, out _))
            {
                result.AddError($"Invalid {option.Name} value '{value}'. Use {TimeRangeParser.Help}.");
            }
        });
}

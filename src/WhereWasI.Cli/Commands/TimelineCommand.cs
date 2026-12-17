using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using WhereWasI.Application.Abstractions;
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
    /// Maps the <c>--kind</c> values (<c>commit</c>, <c>change</c>, <c>stash</c>; case-insensitive) to
    /// <see cref="ActivityKind"/>. Also used to write the kind filter back as names in the JSON output.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, ActivityKind> KindNames = new Dictionary<string, ActivityKind>(StringComparer.OrdinalIgnoreCase)
    {
        ["commit"] = ActivityKind.Commit,
        ["change"] = ActivityKind.WorkingChange,
        ["stash"] = ActivityKind.Stash,
    };

    /// <summary>
    /// Builds the <c>timeline</c> command: resolves the period from <c>--since</c>/<c>--until</c>, scans the
    /// roots, filters with the options and prints text or JSON.
    /// </summary>
    /// <param name="settingsOption">The global <c>--settings</c> option, read to locate the settings file.</param>
    /// <remarks>
    /// The period is half-open: <c>--since</c> is inclusive and <c>--until</c> exclusive (a day given to
    /// <c>--until</c> is included by ending at the start of the next day). Without <c>--since</c> it starts at the
    /// configured number of whole days ago, today included; without <c>--until</c> it ends at the start of
    /// tomorrow. Exits with 2 when <c>--until</c> resolves to before <c>--since</c>.
    /// </remarks>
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
            Description = "Only events whose commit subject, commit hash prefix, file path, branch or stash message contains this text.",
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

    /// <summary>Signature shared by <see cref="TimeRangeParser.TryParseSince"/> and <see cref="TimeRangeParser.TryParseUntil"/>.</summary>
    private delegate bool TimeParser(string value, DateTimeOffset now, TimeZoneInfo timeZone, out DateTimeOffset result);

    /// <summary>
    /// Adds a validator that rejects values <paramref name="parser"/> cannot parse, so an invalid
    /// <c>--since</c>/<c>--until</c> is reported as a command-line error (exit code 2) before any scanning.
    /// </summary>
    /// <param name="option">The <c>--since</c> or <c>--until</c> option.</param>
    /// <param name="parser">The parser that defines which values are valid.</param>
    private static void AddTimeValidator(Option<string> option, TimeParser parser) =>
        option.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<string>() is { } value && !parser(value, DateTimeOffset.Now, TimeZoneInfo.Local, out _))
            {
                result.AddError($"Invalid {option.Name} value '{value}'. Use {TimeRangeParser.Help}.");
            }
        });
}

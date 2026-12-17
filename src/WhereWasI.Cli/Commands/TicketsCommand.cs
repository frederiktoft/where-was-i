using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Insights;
using WhereWasI.Application.Timelines;
using WhereWasI.Cli.Output;
using WhereWasI.Cli.Scanning;

namespace WhereWasI.Cli.Commands;

/// <summary>
/// Builds the <c>tickets</c> command: ticket IDs found in the period, with event counts, repositories and first and
/// last activity.
/// </summary>
internal static class TicketsCommand
{
    /// <summary>
    /// Builds the <c>tickets</c> command: checks the configured ticket pattern, scans the period like
    /// <c>timeline</c>, groups the events with <see cref="TicketGrouper"/> and prints text or JSON.
    /// </summary>
    /// <param name="settingsOption">The global <c>--settings</c> option, read to locate the settings file.</param>
    /// <remarks>
    /// The pattern is <see cref="AppSettings.TicketPattern"/>; when it is not a valid regular expression the command
    /// prints why to stderr and exits with 1 before scanning.
    /// </remarks>
    public static Command Create(Option<string?> settingsOption)
    {
        var roots = CommonOptions.Roots();
        var emails = CommonOptions.Emails();
        var format = CommonOptions.Format();
        var period = new PeriodOptions();
        var allAuthors = CommonOptions.AllAuthors();
        var repo = CommonOptions.Repository();

        var command = new Command("tickets", "Show the ticket IDs (e.g. ABC-123) you worked on, with activity per ticket.")
        {
            roots, period.Since, period.Until, allAuthors, repo, emails, format,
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

            if (ScanRunner.CreateTicketExtractor(settings) is not { } extractor)
            {
                return 1;
            }

            var json = parseResult.GetValue(format) == CommonOptions.Json;
            var scan = await ScanRunner.ScanAsync(services, settings, range, showProgress: !json, cancellationToken);

            var onlyMine = !parseResult.GetValue(allAuthors);
            var repositoryFilter = parseResult.GetValue(repo);
            var timeline = TimelineBuilder.Build(scan, new TimelineQuery(OnlyMine: onlyMine, RepositoryFilter: repositoryFilter), timeZone);
            var report = TicketGrouper.Group(timeline, scan, extractor);

            if (json)
            {
                JsonOutput.Write(TicketsJson.Map(report, timeline, scan, onlyMine, settings.TicketPattern, repositoryFilter, timeZone));
            }
            else
            {
                TicketsTextRenderer.Render(AnsiConsole.Console, report, timeline, scan, settings.TicketPattern, timeZone);
            }

            return 0;
        });

        return command;
    }
}

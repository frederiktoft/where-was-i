using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Overview;
using WhereWasI.Cli.Output;
using WhereWasI.Cli.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Commands;

internal static class StatusCommand
{
    public static Command Create(Option<string?> settingsOption)
    {
        var roots = CommonOptions.Roots();
        var emails = CommonOptions.Emails();
        var format = CommonOptions.Format();

        var command = new Command("status", "Show the current state of each repository and what is not safe yet.")
        {
            roots, emails, format,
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

            var now = DateTimeOffset.Now;
            var range = new DateRange(
                TimeRangeParser.StartOfRecentDays(now, TimeZoneInfo.Local, settings.DefaultDays),
                TimeRangeParser.StartOfTomorrow(now, TimeZoneInfo.Local));
            var json = parseResult.GetValue(format) == CommonOptions.Json;
            var scan = await ScanRunner.ScanAsync(services, settings, range, showProgress: !json, cancellationToken);
            var overviews = RepositoryOverviewBuilder.BuildAll(scan);

            if (json)
            {
                JsonOutput.Write(StatusJson.Map(overviews, scan, TimeZoneInfo.Local));
            }
            else
            {
                StatusTextRenderer.Render(overviews, scan.ScannedAt);
            }

            return 0;
        });

        return command;
    }
}

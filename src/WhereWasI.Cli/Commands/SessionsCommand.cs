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
/// Builds the <c>sessions</c> command: estimated time spent per day and per repository, for timesheets.
/// </summary>
internal static class SessionsCommand
{
    /// <summary>Smallest session gap used; matches what the settings editors accept.</summary>
    public const int MinSessionGapMinutes = 1;

    /// <summary>Largest session gap used (a day); sessions are split at midnight anyway.</summary>
    public const int MaxSessionGapMinutes = 1440;

    /// <summary>
    /// Builds the <c>sessions</c> command: scans the period like <c>timeline</c>, groups your events into work
    /// sessions with <see cref="WorkSessionEstimator"/> and prints text or JSON.
    /// </summary>
    /// <param name="settingsOption">The global <c>--settings</c> option, read to locate the settings file.</param>
    /// <remarks>
    /// <para>
    /// There is no <c>--all-authors</c>, <c>--kind</c> or <c>--search</c>: the estimator only counts your own
    /// activity, and estimating time for a subset of event kinds or a text match would understate the work. The
    /// timeline is built with "only mine" for the same reason.
    /// </para>
    /// <para>
    /// The session gap comes from <see cref="AppSettings.SessionGapMinutes"/>, clamped to
    /// <see cref="MinSessionGapMinutes"/>–<see cref="MaxSessionGapMinutes"/> like the desktop settings do, so a
    /// hand-edited value cannot make the estimator throw. The lead-in is the estimator's default.
    /// </para>
    /// </remarks>
    public static Command Create(Option<string?> settingsOption)
    {
        var roots = CommonOptions.Roots();
        var emails = CommonOptions.Emails();
        var format = CommonOptions.Format();
        var period = new PeriodOptions();
        var repo = CommonOptions.Repository();

        var command = new Command("sessions", "Estimate time spent per day and repository (for timesheets).")
        {
            roots, period.Since, period.Until, repo, emails, format,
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

            var json = parseResult.GetValue(format) == CommonOptions.Json;
            var scan = await ScanRunner.ScanAsync(services, settings, range, showProgress: !json, cancellationToken);

            var repositoryFilter = parseResult.GetValue(repo);
            var timeline = TimelineBuilder.Build(scan, new TimelineQuery(OnlyMine: true, RepositoryFilter: repositoryFilter), timeZone);
            var gap = TimeSpan.FromMinutes(Math.Clamp(settings.SessionGapMinutes, MinSessionGapMinutes, MaxSessionGapMinutes));
            var leadIn = WorkSessionEstimator.DefaultLeadIn;
            var days = WorkSessionEstimator.Estimate(timeline, scan.Identity, gap, leadIn);

            if (json)
            {
                JsonOutput.Write(SessionsJson.Map(days, range, scan, gap, leadIn, repositoryFilter, timeZone));
            }
            else
            {
                SessionsTextRenderer.Render(AnsiConsole.Console, days, range, scan, gap, leadIn, timeZone);
            }

            return 0;
        });

        return command;
    }
}

using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using WhereWasI.Application;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Insights;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;
using WhereWasI.Infrastructure;
using WhereWasI.Infrastructure.Settings;

namespace WhereWasI.Cli.Scanning;

/// <summary>
/// Shared plumbing for the commands: composes the services (the CLI's composition root), applies per-run
/// option overrides to the settings and runs the scan with optional console progress.
/// </summary>
internal static class ScanRunner
{
    /// <summary>
    /// Builds the service provider with the Application and Infrastructure registrations. Dispose it when the
    /// command finishes.
    /// </summary>
    /// <param name="settingsPath">
    /// Value of <c>--settings</c>, resolved against the current directory; <see langword="null"/> uses
    /// <see cref="SettingsLocation.DefaultFilePath"/> (next to the executable for a portable copy, otherwise
    /// <c>%APPDATA%\WhereWasI\settings.json</c>).
    /// </param>
    public static ServiceProvider BuildServices(string? settingsPath) =>
        new ServiceCollection()
            .AddApplication()
            .AddInfrastructure(settingsPath is null ? null : Path.GetFullPath(settingsPath))
            .BuildServiceProvider();

    /// <summary>
    /// Applies the per-run <c>--root</c> and <c>--email</c> overrides to the saved settings without saving them.
    /// </summary>
    /// <param name="settings">The saved settings.</param>
    /// <param name="roots">Root folders that replace the configured ones; null or empty keeps the configured ones.</param>
    /// <param name="emails">E-mails added to the configured additional e-mails.</param>
    /// <returns>
    /// The settings for this run, or <see langword="null"/> (after printing how to add a root folder to stderr)
    /// when no root folders are known. Callers then exit with code 1.
    /// </returns>
    public static AppSettings? ApplyOverrides(AppSettings settings, string[]? roots, string[]? emails)
    {
        var rootFolders = roots is { Length: > 0 } ? roots.Select(Path.GetFullPath).ToArray() : settings.RootFolders;
        if (rootFolders.Count == 0)
        {
            Console.Error.WriteLine("No root folders configured. Add one with:");
            Console.Error.WriteLine("  wherewasi config add-root <path>");
            Console.Error.WriteLine("or pass --root <path> for a single run.");
            return null;
        }

        return settings with
        {
            RootFolders = rootFolders,
            AdditionalEmails = [.. settings.AdditionalEmails, .. emails ?? []],
        };
    }

    /// <summary>
    /// Creates the ticket ID extractor from the configured <see cref="AppSettings.TicketPattern"/>, before scanning.
    /// </summary>
    /// <param name="settings">The settings for this run.</param>
    /// <returns>
    /// The extractor, or <see langword="null"/> (after printing why to stderr) when the saved pattern is not a valid
    /// regular expression. Callers then exit with code 1.
    /// </returns>
    public static TicketExtractor? CreateTicketExtractor(AppSettings settings)
    {
        try
        {
            return TicketExtractor.Create(settings.TicketPattern);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine("Fix it with: wherewasi config set-ticket-pattern <pattern>  (or config clear-ticket-pattern)");
            return null;
        }
    }

    /// <summary>Scans the root folders in <paramref name="settings"/> for activity in <paramref name="range"/>.</summary>
    /// <param name="services">Provider from <see cref="BuildServices"/>.</param>
    /// <param name="settings">Effective settings for this run (after <see cref="ApplyOverrides"/>).</param>
    /// <param name="range">Period to read commits for.</param>
    /// <param name="showProgress">Whether a progress bar may be shown; callers pass false for JSON output.</param>
    /// <param name="cancellationToken">Cancels the scan (Ctrl+C).</param>
    /// <remarks>
    /// The progress bar is drawn on stderr, so stdout carries only the result, and only when both stdout and
    /// stderr are interactive: a redirected stream would otherwise collect progress frames and control codes.
    /// It is cleared when the scan finishes.
    /// </remarks>
    public static async Task<ScanResult> ScanAsync(
        IServiceProvider services,
        AppSettings settings,
        DateRange range,
        bool showProgress,
        CancellationToken cancellationToken)
    {
        var scanner = services.GetRequiredService<IActivityScanner>();
        var request = ScanRequest.FromSettings(settings, range);
        if (!showProgress || Console.IsOutputRedirected || Console.IsErrorRedirected)
        {
            return await scanner.ScanAsync(request, null, cancellationToken);
        }

        var console = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(Console.Error) });
        return await console.Progress()
            .AutoClear(true)
            .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new SpinnerColumn())
            .StartAsync(async context =>
            {
                var task = context.AddTask("Finding repositories");
                task.IsIndeterminate = true;
                var progress = new DirectProgress(p =>
                {
                    task.IsIndeterminate = false;
                    task.MaxValue = Math.Max(1, p.Total);
                    task.Value = p.Completed;
                    task.Description = $"Scanning repositories {p.Completed}/{p.Total}";
                });
                return await scanner.ScanAsync(request, progress, cancellationToken);
            });
    }

    /// <summary>
    /// An <see cref="IProgress{T}"/> that invokes the callback synchronously on the reporting thread.
    /// </summary>
    /// <remarks>
    /// <see cref="Progress{T}"/> would post to the thread pool and could reorder updates, making the counter jump back.
    /// </remarks>
    /// <param name="report">Callback invoked for every progress report.</param>
    private sealed class DirectProgress(Action<ScanProgress> report) : IProgress<ScanProgress>
    {
        /// <summary>Invokes the callback immediately with <paramref name="value"/>.</summary>
        public void Report(ScanProgress value) => report(value);
    }
}

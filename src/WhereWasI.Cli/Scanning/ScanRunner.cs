using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using WhereWasI.Application;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;
using WhereWasI.Infrastructure;

namespace WhereWasI.Cli.Scanning;

internal static class ScanRunner
{
    public static ServiceProvider BuildServices(string? settingsPath) =>
        new ServiceCollection()
            .AddApplication()
            .AddInfrastructure(settingsPath is null ? null : Path.GetFullPath(settingsPath))
            .BuildServiceProvider();

    /// <summary>Applies per-run overrides; returns null (after printing help) when no root folders are known.</summary>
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

    /// <summary>Reports synchronously; <see cref="Progress{T}"/> would post to the thread pool and reorder updates.</summary>
    private sealed class DirectProgress(Action<ScanProgress> report) : IProgress<ScanProgress>
    {
        public void Report(ScanProgress value) => report(value);
    }
}

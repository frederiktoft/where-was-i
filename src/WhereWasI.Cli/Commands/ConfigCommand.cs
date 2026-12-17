using System.CommandLine;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using WhereWasI.Application.Abstractions;
using WhereWasI.Cli.Scanning;

namespace WhereWasI.Cli.Commands;

internal static class ConfigCommand
{
    public static Command Create(Option<string?> settingsOption) =>
        new("config", "Show or change the saved settings.")
        {
            Show(settingsOption),
            Edit(settingsOption, "add-root", "Add a root folder to scan.", "path", AddRoot),
            Edit(settingsOption, "remove-root", "Remove a root folder.", "path", RemoveRoot),
            Edit(settingsOption, "add-email", "Add an e-mail that counts as you (besides git config user.email).", "email", AddEmail),
            Edit(settingsOption, "remove-email", "Remove an additional e-mail.", "email", RemoveEmail),
        };

    private static Command Show(Option<string?> settingsOption)
    {
        var command = new Command("show", "Show the saved settings.");
        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var path = parseResult.GetValue(settingsOption);
            using var services = ScanRunner.BuildServices(path);
            var settings = await services.GetRequiredService<ISettingsStore>().LoadAsync(cancellationToken);

            var grid = new Grid().AddColumn(new GridColumn().NoWrap()).AddColumn();
            grid.AddRow("[bold]Settings file[/]", Markup.Escape(path is null ? @"%APPDATA%\WhereWasI\settings.json" : Path.GetFullPath(path)));
            grid.AddRow("[bold]Root folders[/]", List(settings.RootFolders));
            grid.AddRow("[bold]Additional e-mails[/]", List(settings.AdditionalEmails));
            grid.AddRow("[bold]Default days[/]", settings.DefaultDays.ToString(CultureInfo.InvariantCulture));
            grid.AddRow("[bold]Discovery depth[/]", settings.DiscoveryMaxDepth.ToString(CultureInfo.InvariantCulture));
            grid.AddRow("[bold]Excluded folders[/]", Markup.Escape(string.Join(", ", settings.ExcludedFolderNames)));
            grid.AddRow("[bold]Max parallelism[/]", settings.MaxParallelism.ToString(CultureInfo.InvariantCulture));
            AnsiConsole.Write(grid);
        });
        return command;
    }

    private static string List(IReadOnlyList<string> values) =>
        values.Count == 0 ? "[dim](none)[/]" : Markup.Escape(string.Join(Environment.NewLine, values));

    /// <summary>Returns the changed settings, or an error message.</summary>
    private delegate (AppSettings? Settings, string Message) SettingsEdit(AppSettings settings, string value);

    private static Command Edit(Option<string?> settingsOption, string name, string description, string valueName, SettingsEdit edit)
    {
        var value = new Argument<string>(valueName);
        var command = new Command(name, description) { value };
        command.SetAction(async (parseResult, cancellationToken) =>
        {
            using var services = ScanRunner.BuildServices(parseResult.GetValue(settingsOption));
            var store = services.GetRequiredService<ISettingsStore>();
            var (changed, message) = edit(await store.LoadAsync(cancellationToken), parseResult.GetRequiredValue(value));
            if (changed is null)
            {
                Console.Error.WriteLine(message);
                return 1;
            }

            await store.SaveAsync(changed, cancellationToken);
            Console.WriteLine(message);
            return 0;
        });
        return command;
    }

    private static (AppSettings?, string) AddRoot(AppSettings settings, string value)
    {
        var path = NormalizePath(value);
        if (!Directory.Exists(path))
        {
            return (null, $"Folder not found: {path}");
        }

        return settings.RootFolders.Any(p => SamePath(p, path))
            ? (settings, $"Already configured: {path}")
            : (settings with { RootFolders = [.. settings.RootFolders, path] }, $"Added root folder: {path}");
    }

    private static (AppSettings?, string) RemoveRoot(AppSettings settings, string value)
    {
        var path = NormalizePath(value);
        var remaining = settings.RootFolders.Where(p => !SamePath(p, path) && !SamePath(p, value)).ToArray();
        return remaining.Length == settings.RootFolders.Count
            ? (null, $"Not a configured root folder: {path}")
            : (settings with { RootFolders = remaining }, $"Removed root folder: {path}");
    }

    private static (AppSettings?, string) AddEmail(AppSettings settings, string value)
    {
        var email = value.Trim();
        return settings.AdditionalEmails.Contains(email, StringComparer.OrdinalIgnoreCase)
            ? (settings, $"Already configured: {email}")
            : (settings with { AdditionalEmails = [.. settings.AdditionalEmails, email] }, $"Added e-mail: {email}");
    }

    private static (AppSettings?, string) RemoveEmail(AppSettings settings, string value)
    {
        var email = value.Trim();
        var remaining = settings.AdditionalEmails.Where(e => !e.Equals(email, StringComparison.OrdinalIgnoreCase)).ToArray();
        return remaining.Length == settings.AdditionalEmails.Count
            ? (null, $"Not a configured e-mail: {email}")
            : (settings with { AdditionalEmails = remaining }, $"Removed e-mail: {email}");
    }

    private static string NormalizePath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);
}

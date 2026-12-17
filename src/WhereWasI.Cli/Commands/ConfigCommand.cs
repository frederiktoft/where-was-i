using System.CommandLine;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using WhereWasI.Application.Abstractions;
using WhereWasI.Cli.Scanning;

namespace WhereWasI.Cli.Commands;

/// <summary>
/// Builds the <c>config</c> command and its subcommands (<c>show</c>, <c>add-root</c>, <c>remove-root</c>,
/// <c>add-email</c>, <c>remove-email</c>), which read and edit the saved settings through
/// <see cref="ISettingsStore"/>.
/// </summary>
internal static class ConfigCommand
{
    /// <summary>Builds the <c>config</c> command with all its subcommands.</summary>
    /// <param name="settingsOption">The global <c>--settings</c> option, read to locate the settings file.</param>
    public static Command Create(Option<string?> settingsOption) =>
        new("config", "Show or change the saved settings.")
        {
            Show(settingsOption),
            Edit(settingsOption, "add-root", "Add a root folder to scan.", "path", AddRoot),
            Edit(settingsOption, "remove-root", "Remove a root folder.", "path", RemoveRoot),
            Edit(settingsOption, "add-email", "Add an e-mail that counts as you (besides git config user.email).", "email", AddEmail),
            Edit(settingsOption, "remove-email", "Remove an additional e-mail.", "email", RemoveEmail),
        };

    /// <summary>Builds <c>config show</c>: prints the settings file location and every setting as a grid.</summary>
    /// <param name="settingsOption">The global <c>--settings</c> option.</param>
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

    /// <summary>Formats a list as escaped Spectre markup, one value per line, or a dimmed "(none)" when empty.</summary>
    private static string List(IReadOnlyList<string> values) =>
        values.Count == 0 ? "[dim](none)[/]" : Markup.Escape(string.Join(Environment.NewLine, values));

    /// <summary>A pure edit of the settings for one <c>config</c> subcommand.</summary>
    /// <param name="settings">The currently saved settings.</param>
    /// <param name="value">The subcommand's argument (a path or an e-mail).</param>
    /// <returns>
    /// The settings to save and a message for stdout; or <see langword="null"/> settings and an error message
    /// for stderr when the edit is rejected.
    /// </returns>
    private delegate (AppSettings? Settings, string Message) SettingsEdit(AppSettings settings, string value);

    /// <summary>
    /// Builds a subcommand that loads the settings, applies <paramref name="edit"/> to its single argument
    /// and saves the result. Exits with 0 on success and 1 when the edit is rejected (nothing is saved).
    /// </summary>
    /// <param name="settingsOption">The global <c>--settings</c> option.</param>
    /// <param name="name">Subcommand name, e.g. <c>add-root</c>.</param>
    /// <param name="description">Help text for the subcommand.</param>
    /// <param name="valueName">Name of the single argument shown in help, e.g. <c>path</c>.</param>
    /// <param name="edit">The settings change to apply.</param>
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

    /// <summary>
    /// Adds a root folder, stored as a full path without a trailing separator. Rejected when the folder does
    /// not exist; an already configured folder (compared case-insensitively) is reported, not duplicated.
    /// </summary>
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

    /// <summary>
    /// Removes a root folder, matching either the normalized full path or the value exactly as typed.
    /// Rejected when nothing matches.
    /// </summary>
    private static (AppSettings?, string) RemoveRoot(AppSettings settings, string value)
    {
        var path = NormalizePath(value);
        var remaining = settings.RootFolders.Where(p => !SamePath(p, path) && !SamePath(p, value)).ToArray();
        return remaining.Length == settings.RootFolders.Count
            ? (null, $"Not a configured root folder: {path}")
            : (settings with { RootFolders = remaining }, $"Removed root folder: {path}");
    }

    /// <summary>Adds an additional e-mail (trimmed); an existing one (case-insensitive) is reported, not duplicated.</summary>
    private static (AppSettings?, string) AddEmail(AppSettings settings, string value)
    {
        var email = value.Trim();
        return settings.AdditionalEmails.Contains(email, StringComparer.OrdinalIgnoreCase)
            ? (settings, $"Already configured: {email}")
            : (settings with { AdditionalEmails = [.. settings.AdditionalEmails, email] }, $"Added e-mail: {email}");
    }

    /// <summary>Removes an additional e-mail (case-insensitive). Rejected when it is not configured.</summary>
    private static (AppSettings?, string) RemoveEmail(AppSettings settings, string value)
    {
        var email = value.Trim();
        var remaining = settings.AdditionalEmails.Where(e => !e.Equals(email, StringComparison.OrdinalIgnoreCase)).ToArray();
        return remaining.Length == settings.AdditionalEmails.Count
            ? (null, $"Not a configured e-mail: {email}")
            : (settings with { AdditionalEmails = remaining }, $"Removed e-mail: {email}");
    }

    /// <summary>Resolves <paramref name="path"/> against the current directory and drops any trailing separator.</summary>
    private static string NormalizePath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    /// <summary>Compares two paths case-insensitively, ignoring a trailing separator (Windows semantics).</summary>
    private static bool SamePath(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);
}

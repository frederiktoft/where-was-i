using System.CommandLine;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Insights;
using WhereWasI.Cli.Scanning;
using WhereWasI.Infrastructure.Settings;

namespace WhereWasI.Cli.Commands;

/// <summary>
/// Builds the <c>config</c> command and its subcommands (<c>show</c>, <c>add-root</c>, <c>remove-root</c>,
/// <c>add-email</c>, <c>remove-email</c>, <c>set-session-gap</c>, <c>set-ticket-pattern</c>,
/// <c>clear-ticket-pattern</c>, <c>set-editor</c>, <c>clear-editor</c>), which read and edit the saved settings
/// through <see cref="ISettingsStore"/>.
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
            Edit(settingsOption, "set-session-gap", "Set the longest pause (minutes) within one work session, for the sessions command.", "minutes", SetSessionGap),
            Edit(settingsOption, "set-ticket-pattern", "Set a regular expression that finds ticket IDs, replacing the built-in ABC-123 pattern.", "pattern", SetTicketPattern),
            Clear(settingsOption, "clear-ticket-pattern", "Go back to the built-in ticket pattern (IDs like ABC-123).", ClearTicketPattern),
            Edit(settingsOption, "set-editor", "Set the program that opens a repository folder in the desktop app (e.g. code).", "command", SetEditor),
            Clear(settingsOption, "clear-editor", "Go back to the default editor (Visual Studio Code when on the PATH).", ClearEditor),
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
            grid.AddRow("[bold]Settings file[/]", Markup.Escape(path is null ? SettingsLocation.DefaultFilePath : Path.GetFullPath(path)));
            grid.AddRow("[bold]Root folders[/]", List(settings.RootFolders));
            grid.AddRow("[bold]Additional e-mails[/]", List(settings.AdditionalEmails));
            grid.AddRow("[bold]Default days[/]", settings.DefaultDays.ToString(CultureInfo.InvariantCulture));
            grid.AddRow("[bold]Discovery depth[/]", settings.DiscoveryMaxDepth.ToString(CultureInfo.InvariantCulture));
            grid.AddRow("[bold]Excluded folders[/]", Markup.Escape(string.Join(", ", settings.ExcludedFolderNames)));
            grid.AddRow("[bold]Max parallelism[/]", settings.MaxParallelism.ToString(CultureInfo.InvariantCulture));
            grid.AddRow("[bold]Session gap[/]", string.Create(CultureInfo.InvariantCulture, $"{settings.SessionGapMinutes} minutes"));
            grid.AddRow("[bold]Ticket pattern[/]", OrDefault(settings.TicketPattern, "built-in, IDs like ABC-123"));
            grid.AddRow("[bold]Editor[/]", OrDefault(settings.EditorCommand, "Visual Studio Code when on the PATH"));
            AnsiConsole.Write(grid);
        });
        return command;
    }

    /// <summary>Formats a list as escaped Spectre markup, one value per line, or a dimmed "(none)" when empty.</summary>
    private static string List(IReadOnlyList<string> values) =>
        values.Count == 0 ? "[dim](none)[/]" : Markup.Escape(string.Join(Environment.NewLine, values));

    /// <summary>Formats an optional setting as escaped markup, or a dimmed description of the default when it is not set.</summary>
    /// <param name="value">The saved value; null or blank when not set.</param>
    /// <param name="defaultText">What is used instead, e.g. "built-in, IDs like ABC-123".</param>
    private static string OrDefault(string? value, string defaultText) =>
        string.IsNullOrWhiteSpace(value) ? $"[dim](default: {Markup.Escape(defaultText)})[/]" : Markup.Escape(value);

    /// <summary>A pure edit of the settings for one <c>config</c> subcommand.</summary>
    /// <param name="settings">The currently saved settings.</param>
    /// <param name="value">The subcommand's argument (a path, an e-mail, a number of minutes, a pattern or a command).</param>
    /// <returns>
    /// The settings to save and a message for stdout; or <see langword="null"/> settings and an error message
    /// for stderr when the edit is rejected.
    /// </returns>
    private delegate (AppSettings? Settings, string Message) SettingsEdit(AppSettings settings, string value);

    /// <summary>A pure edit of the settings for a <c>config</c> subcommand without an argument (the <c>clear-</c> ones).</summary>
    /// <param name="settings">The currently saved settings.</param>
    /// <returns>The settings to save and a message for stdout.</returns>
    private delegate (AppSettings Settings, string Message) SettingsClear(AppSettings settings);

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
        SetEditAction(command, settingsOption, (settings, parseResult) => edit(settings, parseResult.GetRequiredValue(value)));
        return command;
    }

    /// <summary>
    /// Builds a subcommand without arguments that loads the settings, applies <paramref name="clear"/> and saves the
    /// result. Always exits with 0.
    /// </summary>
    /// <param name="settingsOption">The global <c>--settings</c> option.</param>
    /// <param name="name">Subcommand name, e.g. <c>clear-editor</c>.</param>
    /// <param name="description">Help text for the subcommand.</param>
    /// <param name="clear">The settings change to apply.</param>
    private static Command Clear(Option<string?> settingsOption, string name, string description, SettingsClear clear)
    {
        var command = new Command(name, description);
        SetEditAction(command, settingsOption, (settings, _) => clear(settings));
        return command;
    }

    /// <summary>
    /// Sets the action shared by <see cref="Edit"/> and <see cref="Clear"/>: load, apply the edit, then save and
    /// print its message to stdout (exit code 0), or print the rejection to stderr without saving (exit code 1).
    /// </summary>
    /// <param name="command">The subcommand to set the action on.</param>
    /// <param name="settingsOption">The global <c>--settings</c> option.</param>
    /// <param name="edit">The edit, given the saved settings and the parsed command line.</param>
    private static void SetEditAction(Command command, Option<string?> settingsOption, Func<AppSettings, ParseResult, (AppSettings? Settings, string Message)> edit) =>
        command.SetAction(async (parseResult, cancellationToken) =>
        {
            using var services = ScanRunner.BuildServices(parseResult.GetValue(settingsOption));
            var store = services.GetRequiredService<ISettingsStore>();
            var (changed, message) = edit(await store.LoadAsync(cancellationToken), parseResult);
            if (changed is null)
            {
                Console.Error.WriteLine(message);
                return 1;
            }

            await store.SaveAsync(changed, cancellationToken);
            Console.WriteLine(message);
            return 0;
        });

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

    /// <summary>
    /// Sets the session gap in whole minutes. Rejected unless it is a number from
    /// <see cref="SessionsCommand.MinSessionGapMinutes"/> to <see cref="SessionsCommand.MaxSessionGapMinutes"/>, the
    /// same range the desktop settings accept.
    /// </summary>
    internal static (AppSettings?, string) SetSessionGap(AppSettings settings, string value)
    {
        if (!int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || minutes is < SessionsCommand.MinSessionGapMinutes or > SessionsCommand.MaxSessionGapMinutes)
        {
            return (null, string.Create(
                CultureInfo.InvariantCulture,
                $"Not a valid session gap: {value}. Use whole minutes from {SessionsCommand.MinSessionGapMinutes} to {SessionsCommand.MaxSessionGapMinutes}."));
        }

        return (settings with { SessionGapMinutes = minutes }, string.Create(CultureInfo.InvariantCulture, $"Session gap set to {minutes} minutes."));
    }

    /// <summary>
    /// Sets a custom ticket pattern, stored as typed. Rejected when it is blank (use <c>clear-ticket-pattern</c>) or not
    /// a valid regular expression, with the reason from <see cref="TicketExtractor.Create"/>.
    /// </summary>
    internal static (AppSettings?, string) SetTicketPattern(AppSettings settings, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return (null, "The ticket pattern must not be empty. Use clear-ticket-pattern to go back to the built-in pattern.");
        }

        try
        {
            TicketExtractor.Create(value);
        }
        catch (ArgumentException ex)
        {
            return (null, ex.Message);
        }

        return (settings with { TicketPattern = value }, $"Ticket pattern set to: {value}");
    }

    /// <summary>Removes the custom ticket pattern, so the built-in one is used.</summary>
    internal static (AppSettings, string) ClearTicketPattern(AppSettings settings) =>
        (settings with { TicketPattern = null }, "Ticket pattern cleared; using the built-in pattern (IDs like ABC-123).");

    /// <summary>
    /// Sets the editor program (trimmed). Not checked for existence, because a bare name such as <c>code</c> is
    /// resolved on the PATH when the desktop app launches it. Rejected when blank (use <c>clear-editor</c>).
    /// </summary>
    internal static (AppSettings?, string) SetEditor(AppSettings settings, string value)
    {
        var editor = value.Trim();
        return editor.Length == 0
            ? (null, "The editor command must not be empty. Use clear-editor to go back to the default.")
            : (settings with { EditorCommand = editor }, $"Editor set to: {editor}");
    }

    /// <summary>Removes the configured editor, so the default (Visual Studio Code when on the PATH) is used.</summary>
    internal static (AppSettings, string) ClearEditor(AppSettings settings) =>
        (settings with { EditorCommand = null }, "Editor cleared; using Visual Studio Code when it is on the PATH.");

    /// <summary>Resolves <paramref name="path"/> against the current directory and drops any trailing separator.</summary>
    private static string NormalizePath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    /// <summary>Compares two paths case-insensitively, ignoring a trailing separator (Windows semantics).</summary>
    private static bool SamePath(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);
}

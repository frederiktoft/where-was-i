using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereWasI.Application.Abstractions;
using WhereWasI.Presentation.About;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation.Settings;

/// <summary>Edits a copy of the settings; nothing changes until <see cref="SaveCommand"/> runs.</summary>
/// <remarks>
/// <see cref="MainViewModel"/> calls <see cref="Load"/> each time the settings page opens, so edits
/// that were cancelled are discarded. Settings that have no editor here (such as excluded folder
/// names) are carried over unchanged on save.
/// </remarks>
public sealed partial class SettingsViewModel : ObservableObject
{
    /// <summary>Where saved settings are persisted.</summary>
    private readonly ISettingsStore _store;

    /// <summary>Front-end specific folder dialog used by <see cref="AddFolderCommand"/>.</summary>
    private readonly IFolderPicker _folderPicker;

    /// <summary>Called after a successful save, so the owner can apply the new settings and rescan.</summary>
    private readonly Func<AppSettings, Task> _onSaved;

    /// <summary>Front-end specific About box used by <see cref="ShowAboutCommand"/>.</summary>
    private readonly IAboutDialog _aboutDialog;

    /// <summary>The settings being edited; the base for the saved copy, so fields without an editor are preserved.</summary>
    private AppSettings _loaded = new();

    /// <summary>Creates the editor. Call <see cref="Load"/> before showing it.</summary>
    /// <param name="store">Persists the settings on save.</param>
    /// <param name="folderPicker">Lets the user choose a root folder.</param>
    /// <param name="onSaved">Invoked with the saved settings after they were persisted; awaited by <see cref="SaveCommand"/>.</param>
    /// <param name="about">Version, build and copyright, shown in the About section and box.</param>
    /// <param name="aboutDialog">Shows the About box.</param>
    public SettingsViewModel(ISettingsStore store, IFolderPicker folderPicker, Func<AppSettings, Task> onSaved, AboutInfo about, IAboutDialog aboutDialog)
    {
        _store = store;
        _folderPicker = folderPicker;
        _onSaved = onSaved;
        About = about;
        _aboutDialog = aboutDialog;
    }

    /// <summary>Version, build and copyright, shown in the About section at the bottom of the page and in the About box.</summary>
    public AboutInfo About { get; }

    /// <summary>Opens the About box.</summary>
    [RelayCommand]
    private void ShowAbout() => _aboutDialog.Show(About);

    /// <summary>Folders searched for git repositories. Edited with <see cref="AddFolderCommand"/> and <see cref="RemoveFolderCommand"/>.</summary>
    public ObservableCollection<string> RootFolders { get; } = [];

    /// <summary>
    /// E-mail addresses whose commits count as yours, in addition to <c>user.email</c> from git config.
    /// Edited with <see cref="AddEmailCommand"/> and <see cref="RemoveEmailCommand"/>.
    /// </summary>
    public ObservableCollection<string> AdditionalEmails { get; } = [];

    /// <summary>The folder selected in the list; <see cref="RemoveFolderCommand"/> can execute only while it is set.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveFolderCommand))]
    public partial string? SelectedRootFolder { get; set; }

    /// <summary>The e-mail selected in the list; <see cref="RemoveEmailCommand"/> can execute only while it is set.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveEmailCommand))]
    public partial string? SelectedEmail { get; set; }

    /// <summary>Text of the "new e-mail" box; <see cref="AddEmailCommand"/> can execute only when it is not blank.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddEmailCommand))]
    public partial string NewEmail { get; set; } = string.Empty;

    /// <summary>Length of the "Last N days" range preset. Clamped to 1-365 on save.</summary>
    [ObservableProperty]
    public partial int DefaultDays { get; set; }

    /// <summary>How many folder levels below each root are searched for repositories. Clamped to 0-10 on save.</summary>
    [ObservableProperty]
    public partial int DiscoveryMaxDepth { get; set; }

    /// <summary>How many minutes of pause separate two work sessions. Clamped to 1-1440 (one day) on save.</summary>
    [ObservableProperty]
    public partial int SessionGapMinutes { get; set; }

    /// <summary>
    /// Program that opens a repository for editing (a name on the PATH or a full path); blank means
    /// automatic (Visual Studio Code). Saved trimmed, blank as null.
    /// </summary>
    [ObservableProperty]
    public partial string EditorCommand { get; set; } = string.Empty;

    /// <summary>
    /// Regular expression that finds ticket IDs; blank means the built-in pattern. Must be a valid .NET
    /// regular expression, otherwise <see cref="SaveCommand"/> sets <see cref="TicketPatternError"/> and does not save.
    /// </summary>
    [ObservableProperty]
    public partial string TicketPattern { get; set; } = string.Empty;

    /// <summary>Why <see cref="TicketPattern"/> is not a valid regular expression; null when it is valid or not checked yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTicketPatternError))]
    public partial string? TicketPatternError { get; private set; }

    /// <summary>True when <see cref="TicketPatternError"/> is set; shows the validation message under the ticket pattern.</summary>
    public bool HasTicketPatternError => TicketPatternError is not null;

    /// <summary>Why the last save failed; null when there is nothing to report.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; private set; }

    /// <summary>True when <see cref="ErrorMessage"/> is set; shows the error text.</summary>
    public bool HasError => ErrorMessage is not null;

    /// <summary>Fills the editor from <paramref name="settings"/>, discarding unsaved edits and any previous error.</summary>
    /// <param name="settings">The currently active settings.</param>
    public void Load(AppSettings settings)
    {
        _loaded = settings;
        RootFolders.Clear();
        foreach (var folder in settings.RootFolders)
        {
            RootFolders.Add(folder);
        }

        AdditionalEmails.Clear();
        foreach (var email in settings.AdditionalEmails)
        {
            AdditionalEmails.Add(email);
        }

        NewEmail = string.Empty;
        DefaultDays = settings.DefaultDays;
        DiscoveryMaxDepth = settings.DiscoveryMaxDepth;
        SessionGapMinutes = settings.SessionGapMinutes;
        EditorCommand = settings.EditorCommand ?? string.Empty;
        TicketPattern = settings.TicketPattern ?? string.Empty;
        TicketPatternError = null;
        ErrorMessage = null;
    }

    /// <summary>Clears the validation message once the user edits the ticket pattern; it is checked again on save.</summary>
    partial void OnTicketPatternChanged(string value) => TicketPatternError = null;

    /// <summary>
    /// Backs <c>AddFolderCommand</c>: asks the user for a folder and adds it to <see cref="RootFolders"/>
    /// unless it is already listed (case-insensitive). Always executable.
    /// </summary>
    [RelayCommand]
    private void AddFolder()
    {
        var folder = _folderPicker.PickFolder();
        if (folder is not null && !RootFolders.Contains(folder, StringComparer.OrdinalIgnoreCase))
        {
            RootFolders.Add(folder);
        }
    }

    /// <summary>Backs <c>RemoveFolderCommand</c>: removes <see cref="SelectedRootFolder"/> from <see cref="RootFolders"/>.</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveFolder))]
    private void RemoveFolder() => RootFolders.Remove(SelectedRootFolder!);

    /// <summary>Whether <see cref="RemoveFolderCommand"/> can execute: a folder is selected.</summary>
    private bool CanRemoveFolder() => SelectedRootFolder is not null;

    /// <summary>
    /// Backs <c>AddEmailCommand</c>: adds the trimmed <see cref="NewEmail"/> unless it is already listed
    /// (case-insensitive), then clears the box.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAddEmail))]
    private void AddEmail()
    {
        var email = NewEmail.Trim();
        if (!AdditionalEmails.Contains(email, StringComparer.OrdinalIgnoreCase))
        {
            AdditionalEmails.Add(email);
        }

        NewEmail = string.Empty;
    }

    /// <summary>Whether <see cref="AddEmailCommand"/> can execute: <see cref="NewEmail"/> is not blank.</summary>
    private bool CanAddEmail() => !string.IsNullOrWhiteSpace(NewEmail);

    /// <summary>Backs <c>RemoveEmailCommand</c>: removes <see cref="SelectedEmail"/> from <see cref="AdditionalEmails"/>.</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveEmail))]
    private void RemoveEmail() => AdditionalEmails.Remove(SelectedEmail!);

    /// <summary>Whether <see cref="RemoveEmailCommand"/> can execute: an e-mail is selected.</summary>
    private bool CanRemoveEmail() => SelectedEmail is not null;

    /// <summary>
    /// Backs <c>SaveCommand</c>: validates the ticket pattern, clamps the numbers, persists the edited copy
    /// and then hands it to the owner (which closes the page and rescans).
    /// </summary>
    /// <remarks>
    /// An invalid ticket pattern is shown in <see cref="TicketPatternError"/> and nothing is saved. I/O and
    /// access errors are shown in <see cref="ErrorMessage"/>; in both cases the page stays open. The command
    /// is not executable again until the save, including the owner's rescan, has finished.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the write when the command is cancelled.</param>
    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        var ticketPattern = string.IsNullOrWhiteSpace(TicketPattern) ? null : TicketPattern;
        if (ticketPattern is not null && RegexError(ticketPattern) is { } error)
        {
            TicketPatternError = $"Not a valid regular expression: {error}";
            return;
        }

        var settings = _loaded with
        {
            RootFolders = [.. RootFolders],
            AdditionalEmails = [.. AdditionalEmails],
            DefaultDays = Math.Clamp(DefaultDays, 1, 365),
            DiscoveryMaxDepth = Math.Clamp(DiscoveryMaxDepth, 0, 10),
            SessionGapMinutes = Math.Clamp(SessionGapMinutes, 1, 1440),
            EditorCommand = string.IsNullOrWhiteSpace(EditorCommand) ? null : EditorCommand.Trim(),
            TicketPattern = ticketPattern,
        };

        try
        {
            await _store.SaveAsync(settings, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorMessage = $"Could not save settings: {ex.Message}";
            return;
        }

        _loaded = settings;
        ErrorMessage = null;
        await _onSaved(settings);
    }

    /// <summary>Parses <paramref name="pattern"/> as a .NET regular expression.</summary>
    /// <returns>The parser's explanation when the pattern is invalid; null when it is valid.</returns>
    private static string? RegexError(string pattern)
    {
        try
        {
            _ = new Regex(pattern, RegexOptions.None, TimeSpan.FromSeconds(1));
            return null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }
}

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;
using WhereWasI.Presentation.About;
using WhereWasI.Presentation.Common;
using WhereWasI.Presentation.Launching;
using WhereWasI.Presentation.Overview;
using WhereWasI.Presentation.Settings;
using WhereWasI.Presentation.Timeline;

namespace WhereWasI.Presentation;

/// <summary>
/// Root view model of the main window: owns the date range, runs scans, and feeds the results to the
/// <see cref="Timeline"/> and <see cref="Overview"/> child view models. Also switches between the
/// activity view, the empty state (no root folders) and the settings page.
/// </summary>
/// <remarks>
/// <para>
/// This project deliberately has no WPF (or other UI framework) references: everything a view needs is
/// exposed as bindable properties and commands, and the UI services (<see cref="IFolderPicker"/>,
/// <see cref="IFolderLauncher"/>, <see cref="IClipboard"/> and <see cref="IAboutDialog"/>) are injected. Another XAML front end (Avalonia, MAUI) can bind to the same view models.
/// </para>
/// <para>
/// All members are meant to be used from the UI thread. Scan progress is reported through a
/// <see cref="Progress{T}"/> created inside the scan, which captures the caller's synchronization
/// context, so progress properties are updated on the UI thread.
/// </para>
/// </remarks>
public sealed partial class MainViewModel : ObservableObject
{
    /// <summary>Scans the configured root folders for repository activity.</summary>
    private readonly IActivityScanner _scanner;

    /// <summary>Loads the settings at startup; also handed to <see cref="Settings"/> for saving.</summary>
    private readonly ISettingsStore _settingsStore;

    /// <summary>Opens repository folders in the editor, a terminal or Explorer for the "open" commands.</summary>
    private readonly IFolderLauncher _folderLauncher;

    /// <summary>Clock and local time zone for "today", date ranges and the last-scan time.</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>The active settings: defaults until <see cref="InitializeAsync"/> loads them, replaced after each save.</summary>
    private AppSettings _settings = new();

    /// <summary>Cancellation of the scan in progress; null when no scan runs. Also identifies the current scan.</summary>
    private CancellationTokenSource? _scanCts;

    /// <summary>
    /// Set once <see cref="InitializeAsync"/> has loaded the settings. Until then range changes (such as
    /// the initial values set by the constructor) do not trigger scans.
    /// </summary>
    private bool _initialized;

    /// <summary>
    /// Set while <see cref="OnSettingsSavedAsync"/> applies new settings, so a preset change it causes does
    /// not start a scan of its own on top of the rescan that follows.
    /// </summary>
    private bool _applyingSettings;

    /// <summary>Creates the view model and its children. Nothing is loaded or scanned until <see cref="InitializeAsync"/>.</summary>
    /// <param name="scanner">Scans repositories for activity.</param>
    /// <param name="settingsStore">Loads and saves the settings.</param>
    /// <param name="folderPicker">Front-end folder dialog used by the settings page.</param>
    /// <param name="folderLauncher">Front-end service that opens a repository folder in another program.</param>
    /// <param name="clipboard">Front-end clipboard used by the timeline's "Copy as Markdown".</param>
    /// <param name="timeProvider">Clock and local time zone.</param>
    /// <param name="about">Version, build and copyright, shown on the settings page.</param>
    /// <param name="aboutDialog">Front-end About box, opened from the settings page.</param>
    public MainViewModel(
        IActivityScanner scanner,
        ISettingsStore settingsStore,
        IFolderPicker folderPicker,
        IFolderLauncher folderLauncher,
        IClipboard clipboard,
        TimeProvider timeProvider,
        AboutInfo about,
        IAboutDialog aboutDialog)
    {
        _scanner = scanner;
        _settingsStore = settingsStore;
        _folderLauncher = folderLauncher;
        _timeProvider = timeProvider;
        Timeline = new TimelineViewModel(timeProvider, clipboard);
        Overview = new OverviewViewModel(timeProvider);
        Settings = new SettingsViewModel(settingsStore, folderPicker, OnSettingsSavedAsync, about, aboutDialog);

        var today = LocalTime.Today(timeProvider).ToDateTime(TimeOnly.MinValue);
        CustomFrom = today.AddDays(-6);
        CustomTo = today;
        RangeOptions = RangePresets.Options(_settings.DefaultDays);
    }

    /// <summary>Application name, used as the window title and page heading.</summary>
    public string Title { get; } = "Where was I?";

    /// <summary>The filterable timeline of the last scan.</summary>
    public TimelineViewModel Timeline { get; }

    /// <summary>The repository list with per-repository state and warnings from the last scan.</summary>
    public OverviewViewModel Overview { get; }

    /// <summary>The settings page; shown while <see cref="IsSettingsOpen"/> is true.</summary>
    public SettingsViewModel Settings { get; }

    /// <summary>Entries of the range drop-down. Rebuilt when the settings change, because the "Last N days" label depends on them.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<RangePresetOption> RangeOptions { get; private set; }

    /// <summary>
    /// The selected range preset. Changing it rescans (a range change needs new data, unlike the
    /// timeline filters).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomRange))]
    public partial RangePreset SelectedPreset { get; set; } = RangePreset.RecentDays;

    /// <summary>Start of the custom range (date part only). Changing it rescans while the custom preset is selected.</summary>
    [ObservableProperty]
    public partial DateTime CustomFrom { get; set; }

    /// <summary>End of the custom range, inclusive (date part only). Changing it rescans while the custom preset is selected.</summary>
    [ObservableProperty]
    public partial DateTime CustomTo { get; set; }

    /// <summary>True when <see cref="RangePreset.Custom"/> is selected; shows the from/to date pickers.</summary>
    public bool IsCustomRange => SelectedPreset == RangePreset.Custom;

    /// <summary>True while a scan runs; shows progress and enables <see cref="CancelScanCommand"/> instead of <see cref="RefreshCommand"/>.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(CancelScanCommand))]
    [NotifyPropertyChangedFor(nameof(ShowFirstScan), nameof(ShowResults), nameof(ShowProgressBar))]
    public partial bool IsBusy { get; private set; }

    /// <summary>Number of repositories scanned so far in the running scan.</summary>
    [ObservableProperty]
    public partial int ProgressCompleted { get; private set; }

    /// <summary>Number of repositories the running scan will scan; 0 while repositories are still being discovered.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProgressIndeterminate))]
    public partial int ProgressTotal { get; private set; }

    /// <summary>True while the total is not known yet (discovery phase); the progress bar should be indeterminate.</summary>
    public bool IsProgressIndeterminate => ProgressTotal == 0;

    /// <summary>Status text next to the progress bar, e.g. "Scanning 3/12 · alpha"; empty when idle.</summary>
    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    /// <summary>When the last successful scan was taken; null before the first one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowFirstScan), nameof(ShowResults), nameof(ShowProgressBar))]
    public partial DateTimeOffset? LastScanned { get; private set; }

    /// <summary>Subtitle under the heading, e.g. "Last scan 14:05 · 12 repositories"; empty before the first scan.</summary>
    [ObservableProperty]
    public partial string LastScannedText { get; private set; } = string.Empty;

    /// <summary>
    /// A settings load failure, a failed scan or a folder that could not be opened, shown in the error
    /// banner; null when there is nothing to report. Cleared when the next scan starts, except for an invalid ticket
    /// pattern (<see cref="TimelineViewModel.TicketPatternError"/>), which stays until the settings are fixed.
    /// Failures of single repositories are not errors here: they are listed by <see cref="TimelineViewModel.FailedRepositories"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; private set; }

    /// <summary>True when <see cref="ErrorMessage"/> is set; shows the error banner.</summary>
    public bool HasError => ErrorMessage is not null;

    /// <summary>True when no root folders are configured: the user must add some before anything can be shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowActivity), nameof(ShowEmptyState), nameof(ShowFirstScan), nameof(ShowResults), nameof(ShowProgressBar))]
    public partial bool IsEmptyState { get; private set; }

    /// <summary>True while the settings page is shown in place of the activity view or empty state.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowActivity), nameof(ShowEmptyState), nameof(ShowFirstScan), nameof(ShowResults), nameof(ShowProgressBar))]
    public partial bool IsSettingsOpen { get; private set; }

    /// <summary>True when the toolbar range controls should be visible: there are folders and the settings page is closed.</summary>
    public bool ShowActivity => !IsEmptyState && !IsSettingsOpen;

    /// <summary>
    /// True while the first scan runs, before there is anything to show: the main area shows a "Scanning your
    /// repositories" page with the progress, instead of an empty repository list and timeline.
    /// </summary>
    /// <remarks>
    /// This is the case at every start and right after the first folders are added. Once a scan has
    /// succeeded, later scans keep showing its results and use the progress bar under the toolbar
    /// (<see cref="ShowProgressBar"/>). A failed or cancelled first scan ends the page too, so the error banner shows.
    /// </remarks>
    public bool ShowFirstScan => ShowActivity && IsBusy && LastScanned is null;

    /// <summary>True when the repository list and timeline should be visible.</summary>
    public bool ShowResults => ShowActivity && !ShowFirstScan;

    /// <summary>True when the progress bar under the toolbar should be visible: a scan runs while earlier results are shown.</summary>
    public bool ShowProgressBar => IsBusy && !ShowFirstScan;

    /// <summary>True when the "no folders yet" page should be visible.</summary>
    public bool ShowEmptyState => IsEmptyState && !IsSettingsOpen;

    /// <summary>The concrete range for the selected preset, computed from the current date on every read.</summary>
    /// <remarks>Whole local days, ending at the start of tomorrow when today is included (see <see cref="RangePresets.Compute"/>).</remarks>
    public DateRange CurrentRange => RangePresets.Compute(
        SelectedPreset,
        LocalTime.Today(_timeProvider),
        _settings.DefaultDays,
        DateOnly.FromDateTime(CustomFrom),
        DateOnly.FromDateTime(CustomTo),
        _timeProvider.LocalTimeZone);

    /// <summary>
    /// Loads the settings and runs the first scan. Call once, on the UI thread, after the view is shown.
    /// </summary>
    /// <remarks>
    /// An unreadable or invalid settings file is reported in <see cref="ErrorMessage"/> and the defaults
    /// are used, which means the empty state is shown until folders are added.
    /// </remarks>
    /// <param name="cancellationToken">Cancels loading the settings (not the scan).</param>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            _settings = await _settingsStore.LoadAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or InvalidOperationException)
        {
            ErrorMessage = $"Could not load settings, using defaults: {ex.Message}";
        }

        ApplySettings();
        _initialized = true;
        await ScanAsync();
    }

    /// <summary>Backs <c>RefreshCommand</c>: scans again with the current settings and range. Executable while no scan runs.</summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync() => ScanAsync();

    /// <summary>Whether <see cref="RefreshCommand"/> can execute: no scan is running.</summary>
    private bool CanRefresh() => !IsBusy;

    /// <summary>
    /// Backs <c>CancelScanCommand</c>: cancels the running scan, keeping the previous results. Executable
    /// only while <see cref="IsBusy"/>.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void CancelScan() => _scanCts?.Cancel();

    /// <summary>Backs <c>OpenSettingsCommand</c>: loads the active settings into <see cref="Settings"/> and shows the settings page.</summary>
    [RelayCommand]
    private void OpenSettings()
    {
        Settings.Load(_settings);
        IsSettingsOpen = true;
    }

    /// <summary>Backs <c>CloseSettingsCommand</c>: hides the settings page, discarding unsaved edits.</summary>
    [RelayCommand]
    private void CloseSettings() => IsSettingsOpen = false;

    /// <summary>
    /// Backs <c>OpenInEditorCommand</c>: opens a repository folder in the configured editor
    /// (<see cref="AppSettings.EditorCommand"/>, Visual Studio Code by default).
    /// </summary>
    /// <param name="folder">Full path of the repository; the command parameter. Ignored when blank.</param>
    [RelayCommand]
    private void OpenInEditor(string? folder) => Launch(folder, f => _folderLauncher.OpenInEditor(f, _settings.EditorCommand));

    /// <summary>Backs <c>OpenInTerminalCommand</c>: opens a terminal in a repository folder.</summary>
    /// <param name="folder">Full path of the repository; the command parameter. Ignored when blank.</param>
    [RelayCommand]
    private void OpenInTerminal(string? folder) => Launch(folder, _folderLauncher.OpenInTerminal);

    /// <summary>Backs <c>ShowInExplorerCommand</c>: shows a repository folder in Explorer.</summary>
    /// <param name="folder">Full path of the repository; the command parameter. Ignored when blank.</param>
    [RelayCommand]
    private void ShowInExplorer(string? folder) => Launch(folder, _folderLauncher.ShowInExplorer);

    /// <summary>
    /// Runs one of the "open folder" actions, reporting a <see cref="FolderLaunchException"/> (e.g. the
    /// editor is not installed) in <see cref="ErrorMessage"/> instead of letting it reach the UI.
    /// </summary>
    private void Launch(string? folder, Action<string> open)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        try
        {
            open(folder);
        }
        catch (FolderLaunchException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    /// <summary>Rescans when the user picks another range preset.</summary>
    partial void OnSelectedPresetChanged(RangePreset value) => RescanForNewRange();

    /// <summary>Rescans when the custom start date changes while the custom range is active.</summary>
    partial void OnCustomFromChanged(DateTime value)
    {
        if (IsCustomRange)
        {
            RescanForNewRange();
        }
    }

    /// <summary>Rescans when the custom end date changes while the custom range is active.</summary>
    partial void OnCustomToChanged(DateTime value)
    {
        if (IsCustomRange)
        {
            RescanForNewRange();
        }
    }

    /// <summary>
    /// Starts a scan (fire-and-forget) for a changed range, once initialized and unless new settings are being
    /// applied. <see cref="ScanAsync"/> handles its own errors.
    /// </summary>
    private void RescanForNewRange()
    {
        if (_initialized && !_applyingSettings)
        {
            _ = ScanAsync();
        }
    }

    /// <summary>Called by <see cref="Settings"/> after a successful save: applies the new settings, closes the page and rescans.</summary>
    private async Task OnSettingsSavedAsync(AppSettings settings)
    {
        _settings = settings;
        _applyingSettings = true;
        try
        {
            ApplySettings();
        }
        finally
        {
            _applyingSettings = false;
        }

        IsSettingsOpen = false;
        await ScanAsync();
    }

    /// <summary>
    /// Updates everything derived from <see cref="_settings"/>: the range options (keeping the selected
    /// preset when it is still offered, otherwise falling back to <see cref="RangePreset.RecentDays"/>),
    /// the empty state, and the timeline's session gap and ticket pattern.
    /// </summary>
    private void ApplySettings()
    {
        var preset = SelectedPreset;
        RangeOptions = RangePresets.Options(_settings.DefaultDays);
        SelectedPreset = RangeOptions.Any(o => o.Preset == preset) ? preset : RangePreset.RecentDays;
        IsEmptyState = _settings.RootFolders.Count == 0;
        Timeline.Configure(_settings.SessionGapMinutes, _settings.TicketPattern);
    }

    /// <summary>Scans with the current settings and range. Starting a new scan cancels a running one.</summary>
    /// <remarks>
    /// Each scan owns a <see cref="CancellationTokenSource"/> stored in <see cref="_scanCts"/>; a scan that
    /// is no longer the current one ignores its progress reports and results, and only the current scan
    /// resets <see cref="IsBusy"/>. Results are applied only when the scan was not cancelled. Never throws:
    /// failures of the current scan end up in <see cref="ErrorMessage"/>; a replaced scan's failure is dropped. Does nothing (beyond cancelling) in the empty state.
    /// </remarks>
    private async Task ScanAsync()
    {
        _scanCts?.Cancel();

        if (IsEmptyState)
        {
            return;
        }

        using var cts = new CancellationTokenSource();
        _scanCts = cts;
        IsBusy = true;
        ErrorMessage = Timeline.TicketPatternError;
        ProgressCompleted = 0;
        ProgressTotal = 0;
        ProgressText = "Looking for repositories…";

        try
        {
            var progress = new Progress<ScanProgress>(p =>
            {
                if (_scanCts != cts)
                {
                    return;
                }

                ProgressCompleted = p.Completed;
                ProgressTotal = p.Total;
                ProgressText = string.Create(CultureInfo.InvariantCulture, $"Scanning {p.Completed}/{p.Total}") +
                    (p.Repository is null ? string.Empty : $" · {p.Repository}");
            });

            var result = await _scanner.ScanAsync(ScanRequest.FromSettings(_settings, CurrentRange), progress, cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            Timeline.SetScan(result);
            Overview.SetScan(result);
            LastScanned = result.ScannedAt;
            var local = TimeZoneInfo.ConvertTime(result.ScannedAt, _timeProvider.LocalTimeZone);
            LastScannedText = string.Create(
                CultureInfo.InvariantCulture,
                $"Last scan {local:HH:mm} · {result.Snapshots.Count} {(result.Snapshots.Count == 1 ? "repository" : "repositories")}");
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
#pragma warning disable CA1031 // A failed scan is reported to the user instead of crashing the UI.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (_scanCts == cts)
            {
                ErrorMessage = $"Scan failed: {ex.Message}";
            }
        }
        finally
        {
            if (_scanCts == cts)
            {
                _scanCts = null;
                IsBusy = false;
                ProgressText = string.Empty;
            }
        }
    }
}

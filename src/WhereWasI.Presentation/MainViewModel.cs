using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;
using WhereWasI.Presentation.Common;
using WhereWasI.Presentation.Overview;
using WhereWasI.Presentation.Settings;
using WhereWasI.Presentation.Timeline;

namespace WhereWasI.Presentation;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IActivityScanner _scanner;
    private readonly ISettingsStore _settingsStore;
    private readonly TimeProvider _timeProvider;
    private AppSettings _settings = new();
    private CancellationTokenSource? _scanCts;
    private bool _initialized;

    public MainViewModel(IActivityScanner scanner, ISettingsStore settingsStore, IFolderPicker folderPicker, TimeProvider timeProvider)
    {
        _scanner = scanner;
        _settingsStore = settingsStore;
        _timeProvider = timeProvider;
        Timeline = new TimelineViewModel(timeProvider);
        Overview = new OverviewViewModel(timeProvider);
        Settings = new SettingsViewModel(settingsStore, folderPicker, OnSettingsSavedAsync);

        var today = LocalTime.Today(timeProvider).ToDateTime(TimeOnly.MinValue);
        CustomFrom = today.AddDays(-6);
        CustomTo = today;
        RangeOptions = RangePresets.Options(_settings.DefaultDays);
    }

    public string Title { get; } = "Where was I?";

    public TimelineViewModel Timeline { get; }

    public OverviewViewModel Overview { get; }

    public SettingsViewModel Settings { get; }

    [ObservableProperty]
    public partial IReadOnlyList<RangePresetOption> RangeOptions { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomRange))]
    public partial RangePreset SelectedPreset { get; set; } = RangePreset.RecentDays;

    /// <summary>Start of the custom range (date part only).</summary>
    [ObservableProperty]
    public partial DateTime CustomFrom { get; set; }

    /// <summary>End of the custom range, inclusive (date part only).</summary>
    [ObservableProperty]
    public partial DateTime CustomTo { get; set; }

    public bool IsCustomRange => SelectedPreset == RangePreset.Custom;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(CancelScanCommand))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    public partial int ProgressCompleted { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProgressIndeterminate))]
    public partial int ProgressTotal { get; private set; }

    public bool IsProgressIndeterminate => ProgressTotal == 0;

    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial DateTimeOffset? LastScanned { get; private set; }

    [ObservableProperty]
    public partial string LastScannedText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; private set; }

    public bool HasError => ErrorMessage is not null;

    /// <summary>True when no root folders are configured: the user must add some before anything can be shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowActivity), nameof(ShowEmptyState))]
    public partial bool IsEmptyState { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowActivity), nameof(ShowEmptyState))]
    public partial bool IsSettingsOpen { get; private set; }

    public bool ShowActivity => !IsEmptyState && !IsSettingsOpen;

    public bool ShowEmptyState => IsEmptyState && !IsSettingsOpen;

    public DateRange CurrentRange => RangePresets.Compute(
        SelectedPreset,
        LocalTime.Today(_timeProvider),
        _settings.DefaultDays,
        DateOnly.FromDateTime(CustomFrom),
        DateOnly.FromDateTime(CustomTo),
        _timeProvider.LocalTimeZone);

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

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync() => ScanAsync();

    private bool CanRefresh() => !IsBusy;

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void CancelScan() => _scanCts?.Cancel();

    [RelayCommand]
    private void OpenSettings()
    {
        Settings.Load(_settings);
        IsSettingsOpen = true;
    }

    [RelayCommand]
    private void CloseSettings() => IsSettingsOpen = false;

    partial void OnSelectedPresetChanged(RangePreset value) => RescanForNewRange();

    partial void OnCustomFromChanged(DateTime value)
    {
        if (IsCustomRange)
        {
            RescanForNewRange();
        }
    }

    partial void OnCustomToChanged(DateTime value)
    {
        if (IsCustomRange)
        {
            RescanForNewRange();
        }
    }

    private void RescanForNewRange()
    {
        if (_initialized)
        {
            _ = ScanAsync();
        }
    }

    private async Task OnSettingsSavedAsync(AppSettings settings)
    {
        _settings = settings;
        ApplySettings();
        IsSettingsOpen = false;
        await ScanAsync();
    }

    private void ApplySettings()
    {
        var preset = SelectedPreset;
        RangeOptions = RangePresets.Options(_settings.DefaultDays);
        SelectedPreset = RangeOptions.Any(o => o.Preset == preset) ? preset : RangePreset.RecentDays;
        IsEmptyState = _settings.RootFolders.Count == 0;
    }

    /// <summary>Scans with the current settings and range. Starting a new scan cancels a running one.</summary>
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
        ErrorMessage = null;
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
            ErrorMessage = $"Scan failed: {ex.Message}";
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

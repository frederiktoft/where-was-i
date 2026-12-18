using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;
using WhereWasI.Presentation.Launching;

namespace WhereWasI.Presentation.Tests;

/// <summary>
/// Tests of <see cref="MainViewModel"/> with fake ports: startup, empty state, range changes, filters,
/// saving settings, opening repositories and error reporting.
/// </summary>
public sealed class MainViewModelTests
{
    /// <summary>Records the scans the view model starts; shared by the view models created in a test.</summary>
    private readonly FakeScanner _scanner = new();

    /// <summary>Records the folders the view model asks to open; never starts a program.</summary>
    private readonly FakeFolderLauncher _launcher = new();

    /// <summary>Receives what "Copy as Markdown" copies.</summary>
    private readonly FakeClipboard _clipboard = new();

    /// <summary>Creates a view model over <paramref name="settings"/> with the fake scanner, launcher and clipboard and the fixed test clock.</summary>
    /// <param name="settings">What the settings store loads.</param>
    /// <param name="store">The fake store, to inspect saves or inject load errors.</param>
    /// <param name="pickedFolder">What the folder picker returns; null simulates cancelling.</param>
    private MainViewModel Create(AppSettings settings, out FakeSettingsStore store, string? pickedFolder = null)
    {
        store = new FakeSettingsStore(settings);
        return new MainViewModel(_scanner, store, new FakeFolderPicker(pickedFolder), _launcher, _clipboard, TestData.Clock(), FakeAboutDialog.Info, new FakeAboutDialog());
    }

    /// <summary>Default settings with one root folder, so the view model scans instead of showing the empty state.</summary>
    private static AppSettings WithRoots() => new() { RootFolders = [@"C:\src"] };

    [Fact]
    public async Task InitializeAsync_without_root_folders_shows_empty_state_and_does_not_scan()
    {
        var vm = Create(new AppSettings(), out _);

        await vm.InitializeAsync();

        Assert.Empty(_scanner.Requests);
        Assert.True(vm.IsEmptyState);
        Assert.True(vm.ShowEmptyState);
        Assert.False(vm.ShowActivity);
    }

    [Fact]
    public async Task InitializeAsync_with_root_folders_scans_and_fills_timeline_and_overview()
    {
        var vm = Create(WithRoots(), out _);

        await vm.InitializeAsync();

        var request = Assert.Single(_scanner.Requests);
        Assert.Equal([@"C:\src"], request.RootFolders);
        Assert.False(vm.IsEmptyState);
        Assert.False(vm.IsBusy);
        Assert.NotNull(vm.LastScanned);
        Assert.NotEmpty(vm.Timeline.Days);
        Assert.Equal(2, vm.Overview.Rows.Count);
        Assert.Contains(vm.Timeline.FailedRepositories, f => f.StartsWith("beta", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_first_scan_shows_the_scanning_page_instead_of_the_empty_timeline()
    {
        var scan = new TaskCompletionSource<ScanResult>();
        _scanner.AsyncResult = _ => scan.Task;
        var vm = Create(WithRoots(), out _);

        var initialization = vm.InitializeAsync();

        Assert.True(vm.IsBusy);
        Assert.True(vm.ShowFirstScan);
        Assert.False(vm.ShowResults);
        Assert.False(vm.ShowProgressBar);
        Assert.True(vm.ShowActivity);

        scan.SetResult(TestData.Scan(_scanner.Requests[0]));
        await initialization;

        Assert.False(vm.ShowFirstScan);
        Assert.True(vm.ShowResults);
        Assert.False(vm.ShowProgressBar);
    }

    [Fact]
    public async Task A_later_scan_keeps_the_results_and_shows_the_progress_bar()
    {
        var vm = Create(WithRoots(), out _);
        await vm.InitializeAsync();
        var scan = new TaskCompletionSource<ScanResult>();
        _scanner.AsyncResult = _ => scan.Task;

        var refresh = vm.RefreshCommand.ExecuteAsync(null);

        Assert.True(vm.IsBusy);
        Assert.False(vm.ShowFirstScan);
        Assert.True(vm.ShowResults);
        Assert.True(vm.ShowProgressBar);

        scan.SetResult(TestData.Scan(_scanner.Requests[1]));
        await refresh;
        Assert.False(vm.ShowProgressBar);
    }

    [Fact]
    public async Task Saving_the_first_folders_shows_the_scanning_page()
    {
        var vm = Create(new AppSettings(), out _, pickedFolder: @"D:\work");
        await vm.InitializeAsync();
        var scan = new TaskCompletionSource<ScanResult>();
        _scanner.AsyncResult = _ => scan.Task;

        vm.OpenSettingsCommand.Execute(null);
        vm.Settings.AddFolderCommand.Execute(null);
        var save = vm.Settings.SaveCommand.ExecuteAsync(null);

        Assert.False(vm.ShowEmptyState);
        Assert.True(vm.ShowFirstScan);
        Assert.False(vm.ShowResults);

        scan.SetResult(TestData.Scan(_scanner.Requests[0]));
        await save;
        Assert.True(vm.ShowResults);
    }

    [Fact]
    public async Task InitializeAsync_uses_the_default_days_range()
    {
        var vm = Create(WithRoots() with { DefaultDays = 7 }, out _);

        await vm.InitializeAsync();

        var range = Assert.Single(_scanner.Requests).Range;
        Assert.Equal(TestData.Local(11, 0), range.From);
        Assert.Equal(TestData.Local(18, 0), range.To);
    }

    [Fact]
    public async Task Changing_filters_rebuilds_the_timeline_without_rescanning()
    {
        var vm = Create(WithRoots(), out _);
        await vm.InitializeAsync();
        var mineOnly = AllEvents(vm);

        vm.Timeline.OnlyMine = false;
        var everyone = AllEvents(vm);
        vm.Timeline.ShowCommits = false;
        var noCommits = AllEvents(vm);
        vm.Timeline.SearchText = "Program";
        var searched = AllEvents(vm);

        Assert.Single(_scanner.Requests);
        Assert.Equal(mineOnly.Count + 1, everyone.Count);
        Assert.DoesNotContain(noCommits, e => e.Kind == ActivityKind.Commit);
        Assert.Equal("src/Program.cs", Assert.Single(searched).Title);
    }

    [Fact]
    public async Task Changing_the_range_rescans_with_the_new_range()
    {
        var vm = Create(WithRoots(), out _);
        await vm.InitializeAsync();

        vm.SelectedPreset = RangePreset.Yesterday;

        Assert.Equal(2, _scanner.Requests.Count);
        Assert.Equal(new DateRange(TestData.Local(16, 0), TestData.Local(17, 0)), _scanner.Requests[^1].Range);
    }

    [Fact]
    public async Task Saving_settings_persists_them_and_rescans()
    {
        var vm = Create(new AppSettings(), out var store, pickedFolder: @"D:\work");
        await vm.InitializeAsync();

        vm.OpenSettingsCommand.Execute(null);
        vm.Settings.AddFolderCommand.Execute(null);
        vm.Settings.NewEmail = "work@example.com";
        vm.Settings.AddEmailCommand.Execute(null);
        await vm.Settings.SaveCommand.ExecuteAsync(null);

        Assert.Equal(1, store.SaveCount);
        Assert.Equal([@"D:\work"], store.Current.RootFolders);
        Assert.Equal(["work@example.com"], store.Current.AdditionalEmails);
        var request = Assert.Single(_scanner.Requests);
        Assert.Equal([@"D:\work"], request.RootFolders);
        Assert.False(vm.IsSettingsOpen);
        Assert.False(vm.IsEmptyState);
        Assert.True(vm.ShowActivity);
    }

    [Fact]
    public async Task A_corrupt_settings_file_falls_back_to_defaults_and_shows_the_error()
    {
        var vm = Create(WithRoots(), out var store);
        store.LoadError = new InvalidDataException("The settings file 'x' is not valid JSON");

        await vm.InitializeAsync();

        Assert.True(vm.IsEmptyState);
        Assert.Contains("not valid JSON", vm.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(_scanner.Requests);
    }

    [Fact]
    public async Task A_failing_scan_is_reported_as_an_error()
    {
        _scanner.Result = _ => throw new InvalidOperationException("boom");
        var vm = Create(WithRoots(), out _);

        await vm.InitializeAsync();

        Assert.True(vm.HasError);
        Assert.Contains("boom", vm.ErrorMessage, StringComparison.Ordinal);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task A_replaced_scan_that_fails_does_not_show_an_error()
    {
        var first = new TaskCompletionSource<ScanResult>();
        _scanner.AsyncResult = request => _scanner.Requests.Count == 1 ? first.Task : Task.FromResult(TestData.Scan(request));
        var vm = Create(WithRoots(), out _);

        var initialization = vm.InitializeAsync();
        vm.SelectedPreset = RangePreset.Today;
        first.SetException(new InvalidOperationException("stale"));
        await initialization;

        Assert.Equal(2, _scanner.Requests.Count);
        Assert.Null(vm.ErrorMessage);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task Saving_settings_that_drop_the_selected_preset_scans_once()
    {
        var vm = Create(WithRoots(), out _);
        await vm.InitializeAsync();
        vm.SelectedPreset = RangePreset.Last30Days;
        Assert.Equal(2, _scanner.Requests.Count);

        vm.OpenSettingsCommand.Execute(null);
        vm.Settings.DefaultDays = 30;
        await vm.Settings.SaveCommand.ExecuteAsync(null);

        Assert.Equal(RangePreset.RecentDays, vm.SelectedPreset);
        Assert.Equal(3, _scanner.Requests.Count);
    }

    [Fact]
    public async Task Open_commands_pass_the_repository_path_and_the_configured_editor_to_the_launcher()
    {
        var vm = Create(WithRoots() with { EditorCommand = "notepad++" }, out _);
        await vm.InitializeAsync();
        var overviewPath = vm.Overview.Rows[0].Path;
        var timelinePath = vm.Timeline.Days[0].Repositories[0].Path;

        vm.OpenInEditorCommand.Execute(overviewPath);
        vm.OpenInTerminalCommand.Execute(timelinePath);
        vm.ShowInExplorerCommand.Execute(overviewPath);

        Assert.Equal(
            [$"editor: {overviewPath} (notepad++)", $"terminal: {timelinePath}", $"explorer: {overviewPath}"],
            _launcher.Calls);
        Assert.Null(vm.ErrorMessage);
    }

    [Fact]
    public async Task Open_in_editor_uses_the_editor_from_newly_saved_settings()
    {
        var vm = Create(WithRoots(), out _);
        await vm.InitializeAsync();

        vm.OpenInEditorCommand.Execute(TestData.Alpha.Path);
        vm.OpenSettingsCommand.Execute(null);
        vm.Settings.EditorCommand = @"C:\Tools\editor.exe";
        await vm.Settings.SaveCommand.ExecuteAsync(null);
        vm.OpenInEditorCommand.Execute(TestData.Alpha.Path);

        Assert.Equal([$"editor: {TestData.Alpha.Path} (automatic)", $@"editor: {TestData.Alpha.Path} (C:\Tools\editor.exe)"], _launcher.Calls);
    }

    [Fact]
    public async Task A_launch_failure_is_shown_in_the_error_banner_instead_of_thrown()
    {
        var vm = Create(WithRoots(), out _);
        await vm.InitializeAsync();
        _launcher.Error = new FolderLaunchException("Visual Studio Code was not found on the PATH.");

        vm.OpenInEditorCommand.Execute(TestData.Alpha.Path);

        Assert.True(vm.HasError);
        Assert.Equal("Visual Studio Code was not found on the PATH.", vm.ErrorMessage);
    }

    [Fact]
    public async Task Open_commands_ignore_a_missing_path()
    {
        var vm = Create(WithRoots(), out _);
        await vm.InitializeAsync();

        vm.OpenInEditorCommand.Execute(null);
        vm.OpenInTerminalCommand.Execute(" ");

        Assert.Empty(_launcher.Calls);
    }

    /// <summary>All events currently on the timeline, flattened across days and repositories.</summary>
    private static List<Timeline.TimelineEventViewModel> AllEvents(MainViewModel vm) =>
        vm.Timeline.Days.SelectMany(d => d.Repositories).SelectMany(r => r.Events).ToList();
}

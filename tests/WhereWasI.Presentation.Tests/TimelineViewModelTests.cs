using Microsoft.Extensions.Time.Testing;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;
using WhereWasI.Presentation.Timeline;

namespace WhereWasI.Presentation.Tests;

/// <summary>
/// Tests of <see cref="TimelineViewModel"/> for reflog rows and the kind toggles, estimated work times, the ticket
/// filter (including an invalid ticket pattern) and "Copy as Markdown".
/// </summary>
public sealed class TimelineViewModelTests
{
    /// <summary>A second repository, so sessions and work times can span repositories.</summary>
    private static readonly RepositoryInfo Gamma = new("gamma", @"C:\src\gamma");

    /// <summary>The fixed test clock (17 Dec 2026, 15:30 local); advanced to clear the "Copied" feedback.</summary>
    private readonly FakeTimeProvider _clock = TestData.Clock();

    /// <summary>Receives what "Copy as Markdown" copies.</summary>
    private readonly FakeClipboard _clipboard = new();

    /// <summary>Creates a timeline view model with the default session gap and ticket pattern, showing <paramref name="scan"/>.</summary>
    private TimelineViewModel Create(ScanResult scan)
    {
        var vm = new TimelineViewModel(_clock, _clipboard);
        vm.Configure(new AppSettings().SessionGapMinutes, null);
        vm.SetScan(scan);
        return vm;
    }

    [Fact]
    public void Reflog_entries_are_shown_with_plain_titles_the_action_and_the_git_message()
    {
        var vm = Create(Scan(Snapshot(
            TestData.Alpha,
            [],
            [
                Reflog("1111111aa", 15, ReflogAction.Checkout, "checkout: moving from main to feature/x"),
                Reflog("2222222bb", 14, ReflogAction.Rebase, "rebase (finish): returning to refs/heads/feature/x"),
                Reflog("3333333cc", 13, ReflogAction.Amend, "commit (amend): Fix login"),
                Reflog("4444444dd", 12, ReflogAction.Reset, "reset: moving to HEAD~1"),
                Reflog("5555555ee", 11, ReflogAction.Checkout, "checkout: moving from feature/x to 5555555ee"),
                Reflog("6666666ff", 10, ReflogAction.Pull, "pull: Fast-forward"),
                Reflog("7777777aa", 9, ReflogAction.Merge, "merge feature/y: Fast-forward"),
                Reflog("8888888bb", 8, ReflogAction.CherryPick, "cherry-pick: Port fix"),
            ])));

        var events = Events(vm);

        Assert.All(events, e => Assert.Equal(ActivityKind.Reflog, e.Kind));
        Assert.Equal(
            [
                "Switched to feature/x", "Rebased feature/x", "Amended 3333333: Fix login", "Reset to HEAD~1",
                "Checked out 5555555 (detached HEAD)", "Pulled, now at 6666666", "Merged feature/y", "Cherry-picked 8888888: Port fix",
            ],
            events.Select(e => e.Title));
        Assert.Equal("Branch switch", events[0].KindLabel);
        Assert.Equal("Rebase", events[1].KindLabel);
        Assert.Equal("1111111 · checkout: moving from main to feature/x", events[0].Detail);
        Assert.Equal("15:00", events[0].TimeText);
        Assert.False(events[0].HasFiles);
    }

    [Fact]
    public void All_kind_toggles_on_shows_every_kind_and_the_branch_activity_toggle_hides_reflog_entries()
    {
        var vm = Create(MixedScan());

        var all = Events(vm).Select(e => e.Kind).ToHashSet();
        vm.ShowBranchActivity = false;
        var withoutReflog = Events(vm).Select(e => e.Kind).ToHashSet();
        vm.ShowBranchActivity = true;
        vm.ShowCommits = false;
        var withoutCommits = Events(vm).Select(e => e.Kind).ToHashSet();

        Assert.Equal([ActivityKind.Commit, ActivityKind.WorkingChange, ActivityKind.Stash, ActivityKind.Reflog], all);
        Assert.Equal([ActivityKind.Commit, ActivityKind.WorkingChange, ActivityKind.Stash], withoutReflog);
        Assert.Equal([ActivityKind.WorkingChange, ActivityKind.Stash, ActivityKind.Reflog], withoutCommits);
    }

    [Fact]
    public void Counts_include_branch_events()
    {
        var vm = Create(MixedScan());

        Assert.Equal("1 commit · 1 change · 1 stash · 2 branch events", vm.Summary);
        Assert.Equal("1 commit · 1 change · 1 stash · 2 branch events", vm.Days[0].Summary);
        Assert.Equal("1 commit · 1 change · 1 stash · 2 branch events", vm.Days[0].Repositories[0].Summary);
    }

    [Fact]
    public void Day_and_repository_headers_show_estimated_work_time_with_the_sessions_in_the_tooltip()
    {
        var vm = Create(WorkScan());

        var today = vm.Days[0];
        var alpha = today.Repositories.Single(r => r.Name == "alpha");
        var gamma = today.Repositories.Single(r => r.Name == "gamma");

        // Sessions (30 min gap): 09:00-09:40 (40 min + 15 min lead-in) and 14:00 (lead-in only).
        Assert.Equal("~1h 10m", today.WorkTimeText);
        Assert.True(today.HasWorkTime);
        Assert.Contains("Estimated", today.WorkTimeToolTip, StringComparison.Ordinal);
        Assert.Contains("09:00–09:40 · ~55m · gamma, alpha", today.WorkTimeToolTip, StringComparison.Ordinal);
        Assert.Contains("14:00 · ~15m · alpha", today.WorkTimeToolTip, StringComparison.Ordinal);

        // Per repository: alpha 09:00-09:20 (35 min) and 14:00 (15 min); gamma 09:40 (15 min).
        Assert.Equal("~50m", alpha.WorkTimeText);
        Assert.Equal("~15m", gamma.WorkTimeText);
    }

    [Fact]
    public void A_day_with_only_colleagues_commits_has_no_work_time()
    {
        var vm = Create(WorkScan());

        vm.OnlyMine = false;
        var yesterday = vm.Days.Single(d => d.Date == new DateOnly(2026, 12, 16));

        Assert.False(yesterday.HasWorkTime);
        Assert.Equal(string.Empty, yesterday.WorkTimeText);
        Assert.Equal(string.Empty, yesterday.WorkTimeToolTip);
        Assert.False(yesterday.Repositories[0].HasWorkTime);
    }

    [Fact]
    public void Work_time_follows_the_filters_and_the_session_gap()
    {
        var vm = Create(WorkScan());

        vm.RepositoryFilter = "alpha";
        var alphaOnly = vm.Days[0].WorkTimeText;
        vm.RepositoryFilter = string.Empty;
        vm.Configure(300, null);
        var longGap = vm.Days[0].WorkTimeText;

        Assert.Equal("~50m", alphaOnly);
        Assert.Equal("~5h 15m", longGap);
    }

    [Fact]
    public void Ticket_options_list_tickets_with_counts_most_recent_first()
    {
        var vm = Create(TicketScan());

        Assert.True(vm.HasTickets);
        Assert.Equal(["All tickets", "ABC-1 (2)", "ABC-2 (1)"], vm.TicketOptions.Select(o => o.Label));
        Assert.Null(vm.TicketOptions[0].TicketId);
        Assert.Equal("All tickets", vm.SelectedTicket?.Label);
    }

    [Fact]
    public void Choosing_a_ticket_limits_the_timeline_to_its_events_and_keeps_the_other_tickets_listed()
    {
        var vm = Create(TicketScan());

        vm.SelectedTicket = vm.TicketOptions.Single(o => o.TicketId == "ABC-2");

        Assert.Equal(["Polish"], Events(vm).Select(e => e.Title));
        Assert.Equal("1 commit", vm.Summary);
        Assert.Equal(3, vm.TicketOptions.Count);
        Assert.Equal("~15m", vm.Days[0].WorkTimeText);
    }

    [Fact]
    public void The_chosen_ticket_survives_filter_changes_and_falls_back_to_all_when_it_disappears()
    {
        var vm = Create(TicketScan());
        vm.SelectedTicket = vm.TicketOptions.Single(o => o.TicketId == "ABC-1");

        vm.OnlyMine = false;
        var afterOwnerChange = Events(vm).Select(e => e.Title).ToList();
        var selectedAfterOwnerChange = vm.SelectedTicket?.TicketId;
        vm.SearchText = "Polish";

        Assert.Equal(["ABC-1 Fix login", "ABC-1 Add login"], afterOwnerChange);
        Assert.Equal("ABC-1", selectedAfterOwnerChange);
        Assert.Null(vm.SelectedTicket?.TicketId);
        Assert.Equal(["Polish"], Events(vm).Select(e => e.Title));
    }

    [Fact]
    public void Without_tickets_the_filter_is_hidden()
    {
        var vm = Create(WorkScan());

        Assert.False(vm.HasTickets);
        Assert.Equal(["All tickets"], vm.TicketOptions.Select(o => o.Label));
    }

    [Fact]
    public void An_invalid_ticket_pattern_falls_back_to_the_built_in_pattern_and_reports_why()
    {
        var vm = new TimelineViewModel(_clock, _clipboard);

        vm.Configure(30, "[unclosed");
        vm.SetScan(TicketScan());

        Assert.Contains("not a valid regular expression", vm.TicketPatternError, StringComparison.Ordinal);
        Assert.Equal(["All tickets", "ABC-1 (2)", "ABC-2 (1)"], vm.TicketOptions.Select(o => o.Label));

        vm.Configure(30, @"#\d+");

        Assert.Null(vm.TicketPatternError);
        Assert.False(vm.HasTickets);
    }

    [Fact]
    public async Task An_invalid_saved_ticket_pattern_is_shown_in_the_error_banner_and_the_scan_still_works()
    {
        var scanner = new FakeScanner { Result = _ => TicketScan() };
        var store = new FakeSettingsStore(new AppSettings { RootFolders = [@"C:\src"], TicketPattern = "(" });
        var vm = new MainViewModel(scanner, store, new FakeFolderPicker(null), new FakeFolderLauncher(), _clipboard, _clock, FakeAboutDialog.Info, new FakeAboutDialog());

        await vm.InitializeAsync();

        Assert.True(vm.HasError);
        Assert.Contains("ticket pattern", vm.ErrorMessage, StringComparison.Ordinal);
        Assert.NotEmpty(vm.Timeline.Days);
        Assert.True(vm.Timeline.HasTickets);
    }

    [Fact]
    public void Copy_as_Markdown_copies_the_filtered_timeline_and_shows_brief_feedback()
    {
        var vm = Create(TicketScan());
        vm.SelectedTicket = vm.TicketOptions.Single(o => o.TicketId == "ABC-2");

        vm.CopyAsMarkdownCommand.Execute(null);

        var markdown = Assert.Single(_clipboard.Texts);
        Assert.StartsWith("## Thursday 17 Dec 2026", markdown, StringComparison.Ordinal);
        Assert.Contains("Polish", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("login", markdown, StringComparison.Ordinal);
        Assert.Equal("Copied", vm.CopyStatus);
    }

    [Fact]
    public async Task The_copy_feedback_disappears_after_two_seconds()
    {
        var vm = Create(TicketScan());
        vm.CopyAsMarkdownCommand.Execute(null);

        _clock.Advance(TimeSpan.FromSeconds(2));
        for (var i = 0; i < 200 && vm.CopyStatus.Length > 0; i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(string.Empty, vm.CopyStatus);
    }

    [Fact]
    public void A_locked_clipboard_is_reported_in_the_copy_feedback()
    {
        var vm = Create(TicketScan());
        _clipboard.IsLocked = true;

        vm.CopyAsMarkdownCommand.Execute(null);

        Assert.Empty(_clipboard.Texts);
        Assert.StartsWith("Could not copy", vm.CopyStatus, StringComparison.Ordinal);
    }

    [Fact]
    public void Copy_as_Markdown_is_disabled_while_the_timeline_is_empty()
    {
        var vm = new TimelineViewModel(_clock, _clipboard);
        var beforeScan = vm.CopyAsMarkdownCommand.CanExecute(null);
        vm.SetScan(TicketScan());
        var withDays = vm.CopyAsMarkdownCommand.CanExecute(null);
        vm.SearchText = "nothing matches this";

        Assert.False(beforeScan);
        Assert.True(withDays);
        Assert.False(vm.CopyAsMarkdownCommand.CanExecute(null));
    }

    /// <summary>
    /// One day (17 Dec) in "alpha" with one of each kind: your commit, an unstaged change, a stash and two reflog
    /// entries (a branch switch and a reset).
    /// </summary>
    private static ScanResult MixedScan() => Scan(Snapshot(
        TestData.Alpha,
        [Commit("c1", TestData.MyEmail, TestData.Local(17, 10), "Add feature")],
        [
            Reflog("aaaaaaa11", 9, ReflogAction.Checkout, "checkout: moving from main to feature/x"),
            Reflog("bbbbbbb22", 11, ReflogAction.Reset, "reset: moving to HEAD~1"),
        ]) with
    {
        WorkingTree = new WorkingTreeStatus("feature/x", "abc", [new WorkingTreeEntry("src/a.cs", WorkingTreeArea.Unstaged, FileChangeKind.Modified, null, TestData.Local(17, 12))]),
        Stashes = [new Stash(0, "WIP on feature/x", TestData.Local(17, 13), "feature/x")],
    });

    /// <summary>
    /// Today: your commits in "alpha" at 09:00, 09:20 and 14:00 and in "gamma" at 09:40. Yesterday: only a
    /// colleague's commit in "alpha".
    /// </summary>
    private static ScanResult WorkScan() => Scan(
        Snapshot(
            TestData.Alpha,
            [
                Commit("a1", TestData.MyEmail, TestData.Local(17, 9), "Start"),
                Commit("a2", TestData.MyEmail, TestData.Local(17, 9, 20), "Continue"),
                Commit("a3", TestData.MyEmail, TestData.Local(17, 14), "Afternoon"),
                Commit("a4", "someone@example.com", TestData.Local(16, 11), "Colleague's work"),
            ],
            []),
        Snapshot(Gamma, [Commit("g1", TestData.MyEmail, TestData.Local(17, 9, 40), "Elsewhere")], []));

    /// <summary>
    /// Today in "alpha": "ABC-1 Add login" (10:00), "Polish" on branch feature/abc-2-polish (11:00) and "ABC-1 Fix
    /// login" (12:00); a colleague's "Unrelated" commit in "gamma" (09:00).
    /// </summary>
    private static ScanResult TicketScan() => Scan(
        Snapshot(
            TestData.Alpha,
            [
                Commit("a1", TestData.MyEmail, TestData.Local(17, 10), "ABC-1 Add login"),
                Commit("a2", TestData.MyEmail, TestData.Local(17, 11), "Polish", "feature/abc-2-polish"),
                Commit("a3", TestData.MyEmail, TestData.Local(17, 12), "ABC-1 Fix login"),
            ],
            []),
        Snapshot(Gamma, [Commit("g1", "someone@example.com", TestData.Local(17, 9), "Unrelated")], []));

    /// <summary>A scan of 11-17 Dec with you (<see cref="TestData.MyEmail"/>) as the identity.</summary>
    private static ScanResult Scan(params RepositorySnapshot[] snapshots)
    {
        var scannedAt = TestData.Local(17, 15, 30);
        return new ScanResult(snapshots, new AuthorIdentity([TestData.MyEmail]), new DateRange(TestData.Local(11, 0), TestData.Local(18, 0)), scannedAt);
    }

    /// <summary>A clean snapshot on "main" without remotes, with the given commits and reflog entries.</summary>
    private static RepositorySnapshot Snapshot(RepositoryInfo repository, IReadOnlyList<Commit> commits, IReadOnlyList<ReflogEntry> reflog) =>
        new(repository, new WorkingTreeStatus("main", "abc", []), new RepositoryRefs([], []), commits, [], [], TestData.Local(17, 15, 30))
        {
            Reflog = reflog,
        };

    /// <summary>A commit without files; the author name is the e-mail's local part.</summary>
    private static Commit Commit(string sha, string email, DateTimeOffset date, string subject, string branch = "main") =>
        new(sha, email.Split('@')[0], email, date, date, subject, branch, []);

    /// <summary>A reflog entry on 17 Dec at <paramref name="hour"/>:00 local time.</summary>
    private static ReflogEntry Reflog(string sha, int hour, ReflogAction action, string message) =>
        new(sha, TestData.Local(17, hour), action, message);

    /// <summary>All events currently on the timeline, flattened across days and repositories, newest first within a repository.</summary>
    private static List<TimelineEventViewModel> Events(TimelineViewModel vm) =>
        vm.Days.SelectMany(d => d.Repositories).SelectMany(r => r.Events).ToList();
}

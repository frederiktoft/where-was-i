using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Exports;
using WhereWasI.Application.Insights;
using WhereWasI.Application.Scanning;
using WhereWasI.Application.Timelines;
using WhereWasI.Domain;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation.Timeline;

/// <summary>
/// The timeline of the last scan, with estimated work times, a ticket filter and "Copy as Markdown". Filter
/// changes rebuild it from that scan without rescanning.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="MainViewModel"/> hands over each completed scan through <see cref="SetScan"/> and the relevant
/// settings through <see cref="Configure"/>. Every filter property rebuilds <see cref="Days"/> synchronously on
/// change, so the view should debounce free-text input (the WPF view uses a binding delay).
/// </para>
/// <para>
/// The ticket list is computed from the timeline with all other filters applied but before the ticket filter, so
/// choosing a ticket does not remove the other tickets from the list. Work times are estimated from the timeline
/// as shown, ticket filter included, so they follow the filters like everything else.
/// </para>
/// </remarks>
public sealed partial class TimelineViewModel : ObservableObject
{
    /// <summary>How long the "Copied" feedback stays visible.</summary>
    private static readonly TimeSpan CopyStatusDuration = TimeSpan.FromSeconds(2);

    /// <summary>The first entry of <see cref="TicketOptions"/>, which shows every event.</summary>
    private static readonly TicketFilterOption AllTickets = new(null, "All tickets");

    /// <summary>Clock and time zone used to group events into local days and label "Today" and "Yesterday".</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>Front-end clipboard used by <see cref="CopyAsMarkdownCommand"/>.</summary>
    private readonly IClipboard _clipboard;

    /// <summary>The scan the timeline is built from; null until the first scan completes.</summary>
    private ScanResult? _scan;

    /// <summary>The timeline as currently shown (all filters applied); what <see cref="CopyAsMarkdownCommand"/> exports. Null before the first scan.</summary>
    private Domain.Timeline? _timeline;

    /// <summary>Longest pause inside one work session, from <see cref="AppSettings.SessionGapMinutes"/>.</summary>
    private TimeSpan _sessionGap = TimeSpan.FromMinutes(new AppSettings().SessionGapMinutes);

    /// <summary>Finds ticket IDs; the built-in pattern until <see cref="Configure"/> supplies a valid custom one.</summary>
    private TicketExtractor _ticketExtractor = TicketExtractor.Default;

    /// <summary>
    /// Set while <see cref="Rebuild"/> replaces <see cref="TicketOptions"/> and <see cref="SelectedTicket"/>, so the
    /// selection changes it makes (and those a view makes when its item list is replaced) do not rebuild again.
    /// </summary>
    private bool _rebuilding;

    /// <summary>Incremented for each copy, so only the latest copy's timer clears <see cref="CopyStatus"/>.</summary>
    private int _copyStatusVersion;

    /// <summary>Creates an empty timeline; days appear after the first <see cref="SetScan"/>.</summary>
    /// <param name="timeProvider">Clock and local time zone for day grouping and event times.</param>
    /// <param name="clipboard">Receives the Markdown from <see cref="CopyAsMarkdownCommand"/>.</param>
    public TimelineViewModel(TimeProvider timeProvider, IClipboard clipboard)
    {
        _timeProvider = timeProvider;
        _clipboard = clipboard;
    }

    /// <summary>
    /// When true (the default), only commits authored by one of your e-mail addresses are shown.
    /// Uncommitted changes, stashes and reflog entries are always considered yours.
    /// </summary>
    [ObservableProperty]
    public partial bool OnlyMine { get; set; } = true;

    /// <summary>Whether commits are shown. Toggling it rebuilds the timeline without rescanning.</summary>
    [ObservableProperty]
    public partial bool ShowCommits { get; set; } = true;

    /// <summary>Whether uncommitted (staged, unstaged, untracked, conflicted) changes are shown.</summary>
    [ObservableProperty]
    public partial bool ShowChanges { get; set; } = true;

    /// <summary>Whether stashes are shown.</summary>
    [ObservableProperty]
    public partial bool ShowStashes { get; set; } = true;

    /// <summary>Whether reflog entries (branch switches, rebases, amends, resets, merges, pulls, cherry-picks) are shown.</summary>
    [ObservableProperty]
    public partial bool ShowBranchActivity { get; set; } = true;

    /// <summary>
    /// Case-insensitive text matched against repository names; blank shows all repositories.
    /// Changing it rebuilds the timeline without rescanning.
    /// </summary>
    [ObservableProperty]
    public partial string RepositoryFilter { get; set; } = string.Empty;

    /// <summary>
    /// Case-insensitive text matched against commit subjects, SHA prefixes, file paths, branches and
    /// stash messages; blank matches everything. Changing it rebuilds the timeline without rescanning.
    /// </summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>
    /// Entries of the ticket filter: "All tickets", then each ticket found in the timeline (other filters applied)
    /// with its event count, most recently active first. Replaced on every rebuild.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTickets))]
    public partial IReadOnlyList<TicketFilterOption> TicketOptions { get; private set; } = [AllTickets];

    /// <summary>
    /// The chosen entry of <see cref="TicketOptions"/>; limits the timeline to that ticket's events. Null or "All
    /// tickets" shows everything. Falls back to "All tickets" when a rebuild no longer finds the ticket.
    /// </summary>
    [ObservableProperty]
    public partial TicketFilterOption? SelectedTicket { get; set; } = AllTickets;

    /// <summary>True when the timeline mentions at least one ticket; shows the ticket filter.</summary>
    public bool HasTickets => TicketOptions.Count > 1;

    /// <summary>
    /// Why the configured ticket pattern is not used (it is not a valid regular expression, so the built-in pattern
    /// is used instead); null when it is fine. <see cref="MainViewModel"/> shows it in the error banner.
    /// </summary>
    [ObservableProperty]
    public partial string? TicketPatternError { get; private set; }

    /// <summary>Short feedback after <see cref="CopyAsMarkdownCommand"/>, e.g. "Copied"; empty again after two seconds.</summary>
    [ObservableProperty]
    public partial string CopyStatus { get; private set; } = string.Empty;

    /// <summary>The filtered timeline, grouped by local day. Replaced as a whole on every rebuild.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyCanExecuteChangedFor(nameof(CopyAsMarkdownCommand))]
    public partial IReadOnlyList<TimelineDayViewModel> Days { get; private set; } = [];

    /// <summary>"name: error" for each repository whose scan failed, shown in a warning banner above the timeline.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFailedRepositories))]
    public partial IReadOnlyList<string> FailedRepositories { get; private set; } = [];

    /// <summary>Total event counts of the filtered timeline, e.g. "12 commits · 4 changes"; empty when nothing matches.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>
    /// True when a scan has completed but nothing in it matches the range and filters; shows the
    /// "no activity" message. False before the first scan, so the message does not flash at startup.
    /// </summary>
    public bool IsEmpty => _scan is not null && Days.Count == 0;

    /// <summary>True when at least one repository failed to scan; shows the failed repositories banner.</summary>
    public bool HasFailedRepositories => FailedRepositories.Count > 0;

    /// <summary>Applies the settings that shape the timeline and rebuilds it.</summary>
    /// <remarks>
    /// An invalid <paramref name="ticketPattern"/> (possible only in a hand-edited settings file, because the settings
    /// page validates it) does not fail: the built-in pattern is used and <see cref="TicketPatternError"/> says why.
    /// </remarks>
    /// <param name="sessionGapMinutes">Longest pause in minutes inside one work session; negative values count as zero.</param>
    /// <param name="ticketPattern">Custom regular expression for ticket IDs; null or blank for the built-in pattern.</param>
    public void Configure(int sessionGapMinutes, string? ticketPattern)
    {
        _sessionGap = TimeSpan.FromMinutes(Math.Max(0, sessionGapMinutes));
        try
        {
            _ticketExtractor = TicketExtractor.Create(ticketPattern);
            TicketPatternError = null;
        }
        catch (ArgumentException ex)
        {
            _ticketExtractor = TicketExtractor.Default;
            TicketPatternError = $"The ticket pattern in the settings is not a valid regular expression, so the built-in pattern is used. {(ex.InnerException ?? ex).Message}";
        }

        Rebuild();
    }

    /// <summary>Remembers a completed scan and rebuilds the timeline from it with the current filters.</summary>
    /// <param name="scan">The scan result; its range bounds which events are shown.</param>
    public void SetScan(ScanResult scan)
    {
        _scan = scan;
        FailedRepositories = scan.Snapshots
            .Where(s => s.Error is not null)
            .Select(s => $"{s.Repository.Name}: {s.Error}")
            .ToList();
        Rebuild();
    }

    /// <summary>Rebuilds the timeline when <see cref="OnlyMine"/> changes.</summary>
    partial void OnOnlyMineChanged(bool value) => Rebuild();

    /// <summary>Rebuilds the timeline when <see cref="ShowCommits"/> changes.</summary>
    partial void OnShowCommitsChanged(bool value) => Rebuild();

    /// <summary>Rebuilds the timeline when <see cref="ShowChanges"/> changes.</summary>
    partial void OnShowChangesChanged(bool value) => Rebuild();

    /// <summary>Rebuilds the timeline when <see cref="ShowStashes"/> changes.</summary>
    partial void OnShowStashesChanged(bool value) => Rebuild();

    /// <summary>Rebuilds the timeline when <see cref="ShowBranchActivity"/> changes.</summary>
    partial void OnShowBranchActivityChanged(bool value) => Rebuild();

    /// <summary>Rebuilds the timeline when the user picks another ticket; ignored while a rebuild sets it.</summary>
    partial void OnSelectedTicketChanged(TicketFilterOption? value)
    {
        if (!_rebuilding)
        {
            Rebuild();
        }
    }

    /// <summary>Rebuilds the timeline when <see cref="RepositoryFilter"/> changes.</summary>
    partial void OnRepositoryFilterChanged(string value) => Rebuild();

    /// <summary>Rebuilds the timeline when <see cref="SearchText"/> changes.</summary>
    partial void OnSearchTextChanged(string value) => Rebuild();

    /// <summary>
    /// Backs <c>CopyAsMarkdownCommand</c>: copies the timeline as shown (all filters applied) as Markdown and sets
    /// <see cref="CopyStatus"/>. Executable while the timeline has days.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCopyAsMarkdown))]
    private void CopyAsMarkdown()
    {
        if (_scan is null || _timeline is null)
        {
            return;
        }

        var markdown = MarkdownExporter.Export(_timeline, _scan.Identity, _timeProvider.LocalTimeZone);
        ShowCopyStatus(_clipboard.TrySetText(markdown) ? "Copied" : "Could not copy, the clipboard is in use");
    }

    /// <summary>Whether <see cref="CopyAsMarkdownCommand"/> can execute: there is something on the timeline.</summary>
    private bool CanCopyAsMarkdown() => Days.Count > 0;

    /// <summary>Shows <paramref name="text"/> in <see cref="CopyStatus"/> and clears it after <see cref="CopyStatusDuration"/>.</summary>
    private void ShowCopyStatus(string text)
    {
        CopyStatus = text;
        _ = ClearCopyStatusAsync(++_copyStatusVersion);
    }

    /// <summary>Waits <see cref="CopyStatusDuration"/> on the injected clock, then clears <see cref="CopyStatus"/> unless a newer copy replaced it.</summary>
    /// <remarks>Awaited without <c>ConfigureAwait(false)</c>, so the property changes on the UI thread.</remarks>
    private async Task ClearCopyStatusAsync(int version)
    {
        await Task.Delay(CopyStatusDuration, _timeProvider);
        if (version == _copyStatusVersion)
        {
            CopyStatus = string.Empty;
        }
    }

    /// <summary>
    /// Applies the current filters to the last scan and replaces <see cref="Days"/>, <see cref="Summary"/>, the
    /// ticket options and the exported timeline. Does nothing before the first scan.
    /// </summary>
    private void Rebuild()
    {
        if (_scan is null)
        {
            return;
        }

        _rebuilding = true;
        try
        {
            var timeZone = _timeProvider.LocalTimeZone;
            var timeline = TimelineBuilder.Build(_scan, BuildQuery(), timeZone);

            var tickets = TicketGrouper.Group(timeline, _scan, _ticketExtractor).Tickets;
            var selected = tickets.FirstOrDefault(t => t.Id == SelectedTicket?.TicketId);
            TicketOptions = [AllTickets, .. tickets.Select(t => new TicketFilterOption(t.Id, string.Create(CultureInfo.InvariantCulture, $"{t.Id} ({t.Events.Count})")))];
            SelectedTicket = selected is null ? AllTickets : TicketOptions.First(o => o.TicketId == selected.Id);
            if (selected is not null)
            {
                timeline = OnlyEvents(timeline, selected.Events);
            }

            _timeline = timeline;
            var workDays = WorkSessionEstimator.Estimate(timeline, _scan.Identity, _sessionGap).ToDictionary(d => d.Date);
            var today = LocalTime.Today(_timeProvider);
            Days = timeline.Days.Select(d => ToDay(d, workDays.GetValueOrDefault(d.Date), today, timeZone)).ToList();

            var events = timeline.Days.SelectMany(d => d.Repositories).SelectMany(r => r.Events).ToList();
            Summary = events.Count == 0 ? string.Empty : CountsText(events);
        }
        finally
        {
            _rebuilding = false;
        }
    }

    /// <summary>Keeps only <paramref name="events"/> in <paramref name="timeline"/>, dropping repositories and days left empty.</summary>
    /// <param name="timeline">The timeline to narrow down.</param>
    /// <param name="events">The events to keep; instances taken from <paramref name="timeline"/> (compared by reference).</param>
    /// <returns>The narrowed timeline, with repositories re-ordered by their latest remaining event as the builder does.</returns>
    private static Domain.Timeline OnlyEvents(Domain.Timeline timeline, IReadOnlyList<ActivityEvent> events)
    {
        var keep = new HashSet<ActivityEvent>(events, ReferenceEqualityComparer.Instance);
        var days = timeline.Days
            .Select(d => new TimelineDay(
                d.Date,
                d.Repositories
                    .Select(r => new RepositoryActivity(r.Repository, r.Events.Where(keep.Contains).ToList()))
                    .Where(r => r.Events.Count > 0)
                    .OrderByDescending(r => r.Events[0].Timestamp)
                    .ToList()))
            .Where(d => d.Repositories.Count > 0)
            .ToList();
        return timeline with { Days = days };
    }

    /// <summary>Translates the filter properties into a <see cref="TimelineQuery"/>; blank texts and "all kinds" become null (no filter).</summary>
    /// <remarks>"All kinds" means every kind toggle is on, so a kind without a toggle is never hidden by accident.</remarks>
    private TimelineQuery BuildQuery()
    {
        var kinds = new HashSet<ActivityKind>();
        if (ShowCommits)
        {
            kinds.Add(ActivityKind.Commit);
        }

        if (ShowChanges)
        {
            kinds.Add(ActivityKind.WorkingChange);
        }

        if (ShowStashes)
        {
            kinds.Add(ActivityKind.Stash);
        }

        if (ShowBranchActivity)
        {
            kinds.Add(ActivityKind.Reflog);
        }

        var allKinds = ShowCommits && ShowChanges && ShowStashes && ShowBranchActivity;
        return new TimelineQuery(
            OnlyMine,
            allKinds ? null : kinds,
            string.IsNullOrWhiteSpace(RepositoryFilter) ? null : RepositoryFilter.Trim(),
            string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim());
    }

    /// <summary>
    /// Formats a domain timeline day: header with "Today"/"Yesterday" prefix (current culture), counts, estimated
    /// work time and repository cards.
    /// </summary>
    /// <param name="day">The day to format.</param>
    /// <param name="workDay">The day's work estimate; null when none of its events count towards it.</param>
    /// <param name="today">The current local date.</param>
    /// <param name="timeZone">Time zone for event and session times.</param>
    private TimelineDayViewModel ToDay(TimelineDay day, WorkDay? workDay, DateOnly today, TimeZoneInfo timeZone)
    {
        var dateText = day.Date.ToString("dddd d MMMM yyyy", CultureInfo.CurrentCulture);
        var header = day.Date == today ? $"Today · {dateText}"
            : day.Date == today.AddDays(-1) ? $"Yesterday · {dateText}"
            : dateText;
        var repositories = day.Repositories
            .Select(r => new TimelineRepositoryViewModel(
                r.Repository.Name,
                r.Repository.Path,
                CountsText(r.Events),
                workDay?.Repositories.FirstOrDefault(w => w.Repository == r.Repository) is { } time ? EstimateText(time.EstimatedDuration) : string.Empty,
                r.Events.Select(e => TimelineEventViewModel.From(e, timeZone)).ToList()))
            .ToList();
        return new TimelineDayViewModel(
            day.Date,
            header,
            CountsText(day.Repositories.SelectMany(r => r.Events).ToList()),
            workDay is null ? string.Empty : EstimateText(workDay.EstimatedDuration),
            workDay is null ? string.Empty : SessionsToolTip(workDay, timeZone),
            repositories);
    }

    /// <summary>
    /// The tooltip of a day's work time: what the estimate is based on, then one line per session such as
    /// "09:05–11:40 · ~2h 50m · alpha, beta".
    /// </summary>
    /// <param name="workDay">The day's work estimate.</param>
    /// <param name="timeZone">Time zone for the session times.</param>
    private string SessionsToolTip(WorkDay workDay, TimeZoneInfo timeZone)
    {
        var lines = new List<string> { "Estimated work time, from the times of your activity:" };
        foreach (var session in workDay.Sessions)
        {
            var start = TimeZoneInfo.ConvertTime(session.Start, timeZone).ToString("HH:mm", CultureInfo.InvariantCulture);
            var end = TimeZoneInfo.ConvertTime(session.End, timeZone).ToString("HH:mm", CultureInfo.InvariantCulture);
            var span = start == end ? start : $"{start}–{end}";
            lines.Add($"{span} · {EstimateText(session.EstimatedDuration)} · {string.Join(", ", session.Repositories.Select(r => r.Name))}");
        }

        lines.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"A pause of more than {(int)_sessionGap.TotalMinutes} min starts a new session; each session includes {(int)WorkSessionEstimator.DefaultLeadIn.TotalMinutes} min before its first event."));
        return string.Join("\n", lines);
    }

    /// <summary>An estimated duration rounded to whole minutes, with "~" to mark it as an estimate: "~45m", "~2h", "~2h 15m".</summary>
    /// <param name="duration">The estimated duration.</param>
    private static string EstimateText(TimeSpan duration)
    {
        var minutes = (int)Math.Round(duration.TotalMinutes, MidpointRounding.AwayFromZero);
        var (hours, rest) = Math.DivRem(minutes, 60);
        return hours == 0 ? string.Create(CultureInfo.InvariantCulture, $"~{rest}m")
            : rest == 0 ? string.Create(CultureInfo.InvariantCulture, $"~{hours}h")
            : string.Create(CultureInfo.InvariantCulture, $"~{hours}h {rest}m");
    }

    /// <summary>"n commits · n changes · n stashes · n branch events", leaving out kinds with no events.</summary>
    private static string CountsText(IReadOnlyCollection<ActivityEvent> events)
    {
        var parts = new List<string>();
        AddCount(parts, events.Count(e => e.Kind == ActivityKind.Commit), "commit", "commits");
        AddCount(parts, events.Count(e => e.Kind == ActivityKind.WorkingChange), "change", "changes");
        AddCount(parts, events.Count(e => e.Kind == ActivityKind.Stash), "stash", "stashes");
        AddCount(parts, events.Count(e => e.Kind == ActivityKind.Reflog), "branch event", "branch events");
        return string.Join(" · ", parts);
    }

    /// <summary>Adds "count noun" (singular or plural) to <paramref name="parts"/>, skipping zero counts.</summary>
    private static void AddCount(List<string> parts, int count, string singular, string plural)
    {
        if (count > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? singular : plural)}"));
        }
    }
}

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WhereWasI.Application.Scanning;
using WhereWasI.Application.Timelines;
using WhereWasI.Domain;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation.Timeline;

/// <summary>The timeline of the last scan. Filter changes rebuild it from that scan without rescanning.</summary>
/// <remarks>
/// <see cref="MainViewModel"/> hands over each completed scan through <see cref="SetScan"/>. Every
/// filter property rebuilds <see cref="Days"/> synchronously on change, so the view should debounce
/// free-text input (the WPF view uses a binding delay).
/// </remarks>
public sealed partial class TimelineViewModel : ObservableObject
{
    /// <summary>Clock and time zone used to group events into local days and label "Today" and "Yesterday".</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>The scan the timeline is built from; null until the first scan completes.</summary>
    private ScanResult? _scan;

    /// <summary>Creates an empty timeline; days appear after the first <see cref="SetScan"/>.</summary>
    /// <param name="timeProvider">Clock and local time zone for day grouping and event times.</param>
    public TimelineViewModel(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// When true (the default), only commits authored by one of your e-mail addresses are shown.
    /// Uncommitted changes and stashes are always considered yours.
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

    /// <summary>The filtered timeline, grouped by local day. Replaced as a whole on every rebuild.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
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

    /// <summary>Rebuilds the timeline when <see cref="RepositoryFilter"/> changes.</summary>
    partial void OnRepositoryFilterChanged(string value) => Rebuild();

    /// <summary>Rebuilds the timeline when <see cref="SearchText"/> changes.</summary>
    partial void OnSearchTextChanged(string value) => Rebuild();

    /// <summary>Applies the current filters to the last scan and replaces <see cref="Days"/> and <see cref="Summary"/>. Does nothing before the first scan.</summary>
    private void Rebuild()
    {
        if (_scan is null)
        {
            return;
        }

        var timeZone = _timeProvider.LocalTimeZone;
        var timeline = TimelineBuilder.Build(_scan, BuildQuery(), timeZone);
        var today = LocalTime.Today(_timeProvider);
        Days = timeline.Days.Select(d => ToDay(d, today, timeZone)).ToList();

        var events = timeline.Days.SelectMany(d => d.Repositories).SelectMany(r => r.Events).ToList();
        Summary = events.Count == 0 ? string.Empty : CountsText(events);
    }

    /// <summary>Translates the filter properties into a <see cref="TimelineQuery"/>; blank texts and "all kinds" become null (no filter).</summary>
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

        return new TimelineQuery(
            OnlyMine,
            kinds.Count == 3 ? null : kinds,
            string.IsNullOrWhiteSpace(RepositoryFilter) ? null : RepositoryFilter.Trim(),
            string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim());
    }

    /// <summary>Formats a domain timeline day: header with "Today"/"Yesterday" prefix (current culture), counts and repository cards.</summary>
    private static TimelineDayViewModel ToDay(TimelineDay day, DateOnly today, TimeZoneInfo timeZone)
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
                r.Events.Select(e => TimelineEventViewModel.From(e, timeZone)).ToList()))
            .ToList();
        return new TimelineDayViewModel(day.Date, header, CountsText(day.Repositories.SelectMany(r => r.Events).ToList()), repositories);
    }

    /// <summary>"n commits · n changes · n stashes", leaving out kinds with no events.</summary>
    private static string CountsText(IReadOnlyCollection<ActivityEvent> events)
    {
        var parts = new List<string>();
        AddCount(parts, events.Count(e => e.Kind == ActivityKind.Commit), "commit", "commits");
        AddCount(parts, events.Count(e => e.Kind == ActivityKind.WorkingChange), "change", "changes");
        AddCount(parts, events.Count(e => e.Kind == ActivityKind.Stash), "stash", "stashes");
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

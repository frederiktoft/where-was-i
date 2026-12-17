using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WhereWasI.Application.Scanning;
using WhereWasI.Application.Timelines;
using WhereWasI.Domain;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation.Timeline;

/// <summary>The timeline of the last scan. Filter changes rebuild it from that scan without rescanning.</summary>
public sealed partial class TimelineViewModel : ObservableObject
{
    private readonly TimeProvider _timeProvider;
    private ScanResult? _scan;

    public TimelineViewModel(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    [ObservableProperty]
    public partial bool OnlyMine { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowCommits { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowChanges { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowStashes { get; set; } = true;

    [ObservableProperty]
    public partial string RepositoryFilter { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial IReadOnlyList<TimelineDayViewModel> Days { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFailedRepositories))]
    public partial IReadOnlyList<string> FailedRepositories { get; private set; } = [];

    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    public bool IsEmpty => _scan is not null && Days.Count == 0;

    public bool HasFailedRepositories => FailedRepositories.Count > 0;

    public void SetScan(ScanResult scan)
    {
        _scan = scan;
        FailedRepositories = scan.Snapshots
            .Where(s => s.Error is not null)
            .Select(s => $"{s.Repository.Name}: {s.Error}")
            .ToList();
        Rebuild();
    }

    partial void OnOnlyMineChanged(bool value) => Rebuild();

    partial void OnShowCommitsChanged(bool value) => Rebuild();

    partial void OnShowChangesChanged(bool value) => Rebuild();

    partial void OnShowStashesChanged(bool value) => Rebuild();

    partial void OnRepositoryFilterChanged(string value) => Rebuild();

    partial void OnSearchTextChanged(string value) => Rebuild();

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

    private static string CountsText(IReadOnlyCollection<ActivityEvent> events)
    {
        var parts = new List<string>();
        AddCount(parts, events.Count(e => e.Kind == ActivityKind.Commit), "commit", "commits");
        AddCount(parts, events.Count(e => e.Kind == ActivityKind.WorkingChange), "change", "changes");
        AddCount(parts, events.Count(e => e.Kind == ActivityKind.Stash), "stash", "stashes");
        return string.Join(" · ", parts);
    }

    private static void AddCount(List<string> parts, int count, string singular, string plural)
    {
        if (count > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? singular : plural)}"));
        }
    }
}

using System.Globalization;
using WhereWasI.Domain;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation.Timeline;

/// <summary>One local day of the timeline: a header and the repositories with activity that day.</summary>
/// <param name="Date">The local calendar day.</param>
/// <param name="Header">Long date, prefixed with "Today" or "Yesterday" when applicable.</param>
/// <param name="Summary">Event counts for the day, e.g. "3 commits · 2 changes".</param>
/// <param name="WorkTimeText">
/// Estimated work time of the day, e.g. "~2h 15m"; empty when none of the day's events count towards it (such as
/// only colleagues' commits).
/// </param>
/// <param name="WorkTimeToolTip">Explains the estimate and lists the day's work sessions; empty when <paramref name="WorkTimeText"/> is.</param>
/// <param name="Repositories">Repositories with activity that day, in the order produced by the timeline builder.</param>
public sealed record TimelineDayViewModel(
    DateOnly Date,
    string Header,
    string Summary,
    string WorkTimeText,
    string WorkTimeToolTip,
    IReadOnlyList<TimelineRepositoryViewModel> Repositories)
{
    /// <summary>True when the day has an estimated work time; shows it in the day header.</summary>
    public bool HasWorkTime => WorkTimeText.Length > 0;
}

/// <summary>A repository card within a timeline day, listing that day's events in it.</summary>
/// <param name="Name">Repository folder name, shown as the card title.</param>
/// <param name="Path">Full path of the working tree, shown as a tooltip.</param>
/// <param name="Summary">Event counts for this repository on this day.</param>
/// <param name="WorkTimeText">Estimated time spent in this repository that day, e.g. "~45m"; empty when none of its events count.</param>
/// <param name="Events">The events, in the order produced by the timeline builder.</param>
public sealed record TimelineRepositoryViewModel(
    string Name,
    string Path,
    string Summary,
    string WorkTimeText,
    IReadOnlyList<TimelineEventViewModel> Events)
{
    /// <summary>True when the repository has an estimated work time; shows it in the card header.</summary>
    public bool HasWorkTime => WorkTimeText.Length > 0;
}

/// <summary>A file changed by a commit, shown in the event's expandable file list.</summary>
/// <param name="Path">Repository-relative path; renames and copies show as "old → new".</param>
/// <param name="KindText">One-letter change kind as in <c>git status</c> (A, M, D, R, C, T, U); the view colors A and D.</param>
/// <param name="StatsText">Line counts such as "+12 −3", or "binary" when git reports no line counts.</param>
public sealed record TimelineFileViewModel(string Path, string KindText, string StatsText);

/// <summary>
/// One timeline entry (a commit, an uncommitted change, a stash or a reflog entry), already formatted for display.
/// Created with <see cref="From"/>.
/// </summary>
/// <param name="Kind">What kind of activity it is; the view picks the icon and color from it.</param>
/// <param name="TimeText">Local time of day, "HH:mm".</param>
/// <param name="KindLabel">"Commit", "Change", "Stash" or the reflog action (e.g. "Branch switch"), used as the icon's tooltip.</param>
/// <param name="Title">Commit subject, changed file path, stash message, or what a reflog entry did (e.g. "Switched to feature/x").</param>
/// <param name="Detail">
/// Secondary line: short SHA, branch and author for commits; change kind (and rename source) for
/// changes; <c>stash@{n}</c> and branch for stashes; short SHA and git's reflog message for reflog entries.
/// </param>
/// <param name="Badges">State pills such as "unpushed", "staged" or "approximate time".</param>
/// <param name="Files">Files changed by a commit; empty for changes and stashes.</param>
/// <param name="FilesSummary">Header of the file list, e.g. "3 files  +40 −2"; empty when there are no files.</param>
public sealed record TimelineEventViewModel(
    ActivityKind Kind,
    string TimeText,
    string KindLabel,
    string Title,
    string Detail,
    IReadOnlyList<Badge> Badges,
    IReadOnlyList<TimelineFileViewModel> Files,
    string FilesSummary)
{
    /// <summary>True when the event has a file list; shows the expandable "files" section.</summary>
    public bool HasFiles => Files.Count > 0;

    /// <summary>Formats a domain activity event for display.</summary>
    /// <param name="activity">A <see cref="CommitEvent"/>, <see cref="WorkingChangeEvent"/>, <see cref="StashEvent"/> or <see cref="ReflogEvent"/>.</param>
    /// <param name="timeZone">Time zone the event time is shown in.</param>
    /// <exception cref="ArgumentOutOfRangeException">The event type is unknown.</exception>
    public static TimelineEventViewModel From(ActivityEvent activity, TimeZoneInfo timeZone)
    {
        var time = TimeZoneInfo.ConvertTime(activity.Timestamp, timeZone).ToString("HH:mm", CultureInfo.InvariantCulture);
        return activity switch
        {
            CommitEvent c => FromCommit(c, time),
            WorkingChangeEvent w => FromChange(w, time),
            StashEvent s => FromStash(s, time),
            ReflogEvent r => FromReflog(r, time),
            _ => throw new ArgumentOutOfRangeException(nameof(activity), activity.GetType().Name, null),
        };
    }

    /// <summary>A commit: subject as title, an "unpushed" badge when needed, and its changed files.</summary>
    private static TimelineEventViewModel FromCommit(CommitEvent e, string time)
    {
        var commit = e.Commit;
        var detail = string.Join(" · ", new[] { commit.ShortSha, commit.Branch, commit.AuthorName }.Where(s => !string.IsNullOrEmpty(s)));
        Badge[] badges = e.IsPushed ? [] : [new Badge("unpushed", BadgeTone.Warning)];
        var files = commit.Files.Select(f => new TimelineFileViewModel(DisplayPath(f.Path, f.OldPath), KindLetter(f.Kind), Stats(f))).ToList();
        return new TimelineEventViewModel(ActivityKind.Commit, time, "Commit", commit.Subject, detail, badges, files, SummarizeFiles(commit.Files));
    }

    /// <summary>An uncommitted change: the file path as title and badges for its area and timestamp quality.</summary>
    private static TimelineEventViewModel FromChange(WorkingChangeEvent e, string time)
    {
        var entry = e.Entry;
        var badges = new List<Badge>
        {
            entry.Area switch
            {
                WorkingTreeArea.Staged => new Badge("staged", BadgeTone.Info),
                WorkingTreeArea.Unstaged => new Badge("unstaged", BadgeTone.Warning),
                WorkingTreeArea.Untracked => new Badge("untracked", BadgeTone.Neutral),
                _ => new Badge("conflicted", BadgeTone.Danger),
            },
        };
        if (e.TimestampIsApproximate)
        {
            badges.Add(new Badge("approximate time", BadgeTone.Neutral));
        }

        var detail = entry.OldPath is null ? KindName(entry.Kind) : $"{KindName(entry.Kind)} from {entry.OldPath}";
        return new TimelineEventViewModel(ActivityKind.WorkingChange, time, "Change", entry.Path, detail, badges, [], string.Empty);
    }

    /// <summary>A stash: its message as title, with the stash reference and branch as detail.</summary>
    private static TimelineEventViewModel FromStash(StashEvent e, string time)
    {
        var stash = e.Stash;
        var detail = string.Create(CultureInfo.InvariantCulture, $"stash@{{{stash.Index}}}") + (stash.Branch is null ? string.Empty : $" · on {stash.Branch}");
        return new TimelineEventViewModel(ActivityKind.Stash, time, "Stash", stash.Message, detail, [new Badge("stash", BadgeTone.Info)], [], string.Empty);
    }

    /// <summary>A reflog entry: what it did in plain words as title, the short SHA and git's message as detail.</summary>
    private static TimelineEventViewModel FromReflog(ReflogEvent e, string time)
    {
        var entry = e.Entry;
        var detail = $"{entry.ShortSha} · {ReflogText.SingleLine(entry.Message)}";
        return new TimelineEventViewModel(ActivityKind.Reflog, time, ReflogText.ActionLabel(entry.Action), ReflogText.Title(entry), detail, [], [], string.Empty);
    }

    /// <summary>The path, or "old → new" for renames and copies.</summary>
    private static string DisplayPath(string path, string? oldPath) => oldPath is null ? path : $"{oldPath} → {path}";

    /// <summary>"+added −deleted", or "binary" when git reports no line counts.</summary>
    private static string Stats(FileChange file) =>
        file.LinesAdded is null || file.LinesDeleted is null
            ? "binary"
            : string.Create(CultureInfo.InvariantCulture, $"+{file.LinesAdded} −{file.LinesDeleted}");

    /// <summary>File count and total line changes of a commit; binary files count as zero lines.</summary>
    private static string SummarizeFiles(IReadOnlyList<FileChange> files)
    {
        if (files.Count == 0)
        {
            return string.Empty;
        }

        var added = files.Sum(f => f.LinesAdded ?? 0);
        var deleted = files.Sum(f => f.LinesDeleted ?? 0);
        var noun = files.Count == 1 ? "file" : "files";
        return string.Create(CultureInfo.InvariantCulture, $"{files.Count} {noun}  +{added} −{deleted}");
    }

    /// <summary>The <c>git status</c> letter for a change kind.</summary>
    private static string KindLetter(FileChangeKind kind) => kind switch
    {
        FileChangeKind.Added => "A",
        FileChangeKind.Modified => "M",
        FileChangeKind.Deleted => "D",
        FileChangeKind.Renamed => "R",
        FileChangeKind.Copied => "C",
        FileChangeKind.TypeChanged => "T",
        FileChangeKind.Unmerged => "U",
        _ => "?",
    };

    /// <summary>A readable name for a change kind, e.g. "Modified" or "Type changed".</summary>
    private static string KindName(FileChangeKind kind) => kind switch
    {
        FileChangeKind.TypeChanged => "Type changed",
        _ => kind.ToString(),
    };
}

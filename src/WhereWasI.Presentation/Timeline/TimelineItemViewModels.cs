using System.Globalization;
using WhereWasI.Domain;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation.Timeline;

public sealed record TimelineDayViewModel(
    DateOnly Date,
    string Header,
    string Summary,
    IReadOnlyList<TimelineRepositoryViewModel> Repositories);

public sealed record TimelineRepositoryViewModel(
    string Name,
    string Path,
    string Summary,
    IReadOnlyList<TimelineEventViewModel> Events);

public sealed record TimelineFileViewModel(string Path, string KindText, string StatsText);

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
    public bool HasFiles => Files.Count > 0;

    public static TimelineEventViewModel From(ActivityEvent activity, TimeZoneInfo timeZone)
    {
        var time = TimeZoneInfo.ConvertTime(activity.Timestamp, timeZone).ToString("HH:mm", CultureInfo.InvariantCulture);
        return activity switch
        {
            CommitEvent c => FromCommit(c, time),
            WorkingChangeEvent w => FromChange(w, time),
            StashEvent s => FromStash(s, time),
            _ => throw new ArgumentOutOfRangeException(nameof(activity), activity.GetType().Name, null),
        };
    }

    private static TimelineEventViewModel FromCommit(CommitEvent e, string time)
    {
        var commit = e.Commit;
        var detail = string.Join(" · ", new[] { commit.ShortSha, commit.Branch, commit.AuthorName }.Where(s => !string.IsNullOrEmpty(s)));
        Badge[] badges = e.IsPushed ? [] : [new Badge("unpushed", BadgeTone.Warning)];
        var files = commit.Files.Select(f => new TimelineFileViewModel(DisplayPath(f.Path, f.OldPath), KindLetter(f.Kind), Stats(f))).ToList();
        return new TimelineEventViewModel(ActivityKind.Commit, time, "Commit", commit.Subject, detail, badges, files, SummarizeFiles(commit.Files));
    }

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

    private static TimelineEventViewModel FromStash(StashEvent e, string time)
    {
        var stash = e.Stash;
        var detail = string.Create(CultureInfo.InvariantCulture, $"stash@{{{stash.Index}}}") + (stash.Branch is null ? string.Empty : $" · on {stash.Branch}");
        return new TimelineEventViewModel(ActivityKind.Stash, time, "Stash", stash.Message, detail, [new Badge("stash", BadgeTone.Info)], [], string.Empty);
    }

    private static string DisplayPath(string path, string? oldPath) => oldPath is null ? path : $"{oldPath} → {path}";

    private static string Stats(FileChange file) =>
        file.LinesAdded is null || file.LinesDeleted is null
            ? "binary"
            : string.Create(CultureInfo.InvariantCulture, $"+{file.LinesAdded} −{file.LinesDeleted}");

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

    private static string KindName(FileChangeKind kind) => kind switch
    {
        FileChangeKind.TypeChanged => "Type changed",
        _ => kind.ToString(),
    };
}

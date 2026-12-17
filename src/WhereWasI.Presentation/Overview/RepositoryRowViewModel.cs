using System.Globalization;
using WhereWasI.Domain;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation.Overview;

/// <param name="Counts">Working tree breakdown (conflicted, staged, unstaged, untracked). Unpushed commits and stashes show up as warnings.</param>
public sealed record RepositoryRowViewModel(
    string Name,
    string Path,
    string BranchText,
    string LastActivityText,
    int StagedCount,
    int UnstagedCount,
    int UntrackedCount,
    int ConflictedCount,
    int UnpushedCount,
    int StashCount,
    IReadOnlyList<Badge> Counts,
    IReadOnlyList<Badge> Warnings,
    string? Error)
{
    public bool HasWarnings => Warnings.Count > 0;

    public bool HasCounts => Counts.Count > 0;

    public bool HasError => Error is not null;

    private static string BranchlessLabel(RepositoryOverview overview) =>
        overview.Warnings.Any(w => w.Kind == WarningKind.DetachedHead) ? "detached" : "no commits";

    public static RepositoryRowViewModel From(RepositoryOverview overview, DateTimeOffset now)
    {
        var counts = new List<Badge>();
        AddCount(counts, overview.ConflictedCount, "conflicted", BadgeTone.Danger);
        AddCount(counts, overview.StagedCount, "staged", BadgeTone.Info);
        AddCount(counts, overview.UnstagedCount, "unstaged", BadgeTone.Warning);
        AddCount(counts, overview.UntrackedCount, "untracked", BadgeTone.Neutral);

        return new RepositoryRowViewModel(
            overview.Repository.Name,
            overview.Repository.Path,
            overview.Error is not null ? "scan failed" : overview.CurrentBranch ?? BranchlessLabel(overview),
            overview.LastActivity is { } last ? RelativeTime.Format(last, now) : "no activity",
            overview.StagedCount,
            overview.UnstagedCount,
            overview.UntrackedCount,
            overview.ConflictedCount,
            overview.UnpushedCount,
            overview.StashCount,
            counts,
            overview.Warnings.Select(w => new Badge(w.Message, ToneOf(w.Kind))).ToList(),
            overview.Error);
    }

    private static void AddCount(List<Badge> badges, int count, string label, BadgeTone tone)
    {
        if (count > 0)
        {
            badges.Add(new Badge(string.Create(CultureInfo.InvariantCulture, $"{count} {label}"), tone));
        }
    }

    private static BadgeTone ToneOf(WarningKind kind) => kind switch
    {
        WarningKind.ScanFailed or WarningKind.UpstreamGone => BadgeTone.Danger,
        WarningKind.Stashes => BadgeTone.Info,
        _ => BadgeTone.Warning,
    };
}

using System.Globalization;
using WhereWasI.Domain;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation.Overview;

/// <summary>
/// One card in the repository list: name, current branch, last activity, working tree counts and
/// warnings, already formatted for display. Immutable; created with <see cref="From"/>.
/// </summary>
/// <param name="Name">Repository folder name, shown as the card title.</param>
/// <param name="Path">Full path of the working tree, shown as a tooltip.</param>
/// <param name="BranchText">Current branch, or "detached", "no commits" or "scan failed".</param>
/// <param name="LastActivityText">Your most recent activity relative to the scan, e.g. "3h ago", or "no activity".</param>
/// <param name="StagedCount">Number of staged entries.</param>
/// <param name="UnstagedCount">Number of modified but unstaged entries.</param>
/// <param name="UntrackedCount">Number of untracked files.</param>
/// <param name="ConflictedCount">Number of entries with merge conflicts.</param>
/// <param name="UnpushedCount">Number of local commits not on any remote.</param>
/// <param name="StashCount">Number of stashes.</param>
/// <param name="Counts">Working tree breakdown (conflicted, staged, unstaged, untracked). Unpushed commits and stashes show up as warnings.</param>
/// <param name="Warnings">Work at risk or problems, one badge per warning.</param>
/// <param name="Error">Why the scan of this repository failed, or null when it succeeded.</param>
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
    /// <summary>True when the repository has warnings; shows the warning list and counts towards "need attention".</summary>
    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>True when the working tree is not clean; shows the count badges.</summary>
    public bool HasCounts => Counts.Count > 0;

    /// <summary>True when scanning this repository failed (see <see cref="Error"/>).</summary>
    public bool HasError => Error is not null;

    /// <summary>Branch text for a repository without a current branch: a detached HEAD or an unborn branch.</summary>
    private static string BranchlessLabel(RepositoryOverview overview) =>
        overview.Warnings.Any(w => w.Kind == WarningKind.DetachedHead) ? "detached" : "no commits";

    /// <summary>Formats an application-level overview for display.</summary>
    /// <param name="overview">State and warnings of one repository.</param>
    /// <param name="now">Reference time for <see cref="LastActivityText"/>.</param>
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

    /// <summary>Adds a "<paramref name="count"/> <paramref name="label"/>" badge, skipping zero counts.</summary>
    private static void AddCount(List<Badge> badges, int count, string label, BadgeTone tone)
    {
        if (count > 0)
        {
            badges.Add(new Badge(string.Create(CultureInfo.InvariantCulture, $"{count} {label}"), tone));
        }
    }

    /// <summary>Maps a warning to its color: failures and deleted upstreams are dangerous, stashes informational, the rest warnings.</summary>
    private static BadgeTone ToneOf(WarningKind kind) => kind switch
    {
        WarningKind.ScanFailed or WarningKind.UpstreamGone => BadgeTone.Danger,
        WarningKind.Stashes => BadgeTone.Info,
        _ => BadgeTone.Warning,
    };
}

using WhereWasI.Application.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Output;

internal sealed record StatusDocument(DateTimeOffset GeneratedAt, IReadOnlyList<RepositoryStatusDto> Repositories);

/// <param name="Unpushed">Commits on local branches that are not on any remote.</param>
internal sealed record RepositoryStatusDto(
    string Name,
    string Path,
    string? CurrentBranch,
    DateTimeOffset? LastActivity,
    int Staged,
    int Unstaged,
    int Untracked,
    int Conflicted,
    int Unpushed,
    int Stashes,
    IReadOnlyList<BranchDto> Branches,
    IReadOnlyList<WarningDto> Warnings,
    string? Error);

internal sealed record BranchDto(string Name, string? Upstream, int Ahead, int Behind, bool UpstreamGone, DateTimeOffset? LastCommitDate);

internal sealed record WarningDto(WarningKind Kind, string Message, string? Branch);

internal static class StatusJson
{
    public static StatusDocument Map(IReadOnlyList<RepositoryOverview> overviews, ScanResult scan, TimeZoneInfo timeZone)
    {
        DateTimeOffset? Local(DateTimeOffset? value) => value is { } v ? TimeZoneInfo.ConvertTime(v, timeZone) : null;

        return new StatusDocument(
            TimeZoneInfo.ConvertTime(scan.ScannedAt, timeZone),
            [.. overviews.Select(o => new RepositoryStatusDto(
                o.Repository.Name,
                o.Repository.Path,
                o.CurrentBranch,
                Local(o.LastActivity),
                o.StagedCount,
                o.UnstagedCount,
                o.UntrackedCount,
                o.ConflictedCount,
                o.UnpushedCount,
                o.StashCount,
                [.. o.Branches.Select(b => new BranchDto(b.Name, b.Upstream, b.Ahead, b.Behind, b.UpstreamGone, Local(b.LastCommitDate)))],
                [.. o.Warnings.Select(w => new WarningDto(w.Kind, w.Message, w.Branch))],
                o.Error))]);
    }
}

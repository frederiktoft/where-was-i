namespace WhereWasI.Domain;

/// <summary>A local branch and how it relates to its upstream.</summary>
/// <param name="Upstream">e.g. "origin/main"; null when no upstream is configured.</param>
/// <param name="UpstreamGone">Upstream is configured but the remote branch no longer exists.</param>
/// <param name="LastCommitDate">Committer date of the branch tip.</param>
/// <param name="LastCommitAuthorEmail">Author e-mail of the branch tip.</param>
public sealed record BranchStatus(
    string Name,
    string? Upstream,
    int Ahead,
    int Behind,
    bool UpstreamGone,
    DateTimeOffset? LastCommitDate,
    string? LastCommitAuthorEmail = null);

public sealed record RepositoryRefs(
    IReadOnlyList<BranchStatus> Branches,
    IReadOnlyList<string> Remotes);

/// <param name="Index">N in stash@{N}.</param>
public sealed record Stash(int Index, string Message, DateTimeOffset Date, string? Branch);

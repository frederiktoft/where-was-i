namespace WhereWasI.Domain;

/// <summary>A local branch and how it relates to its upstream.</summary>
/// <param name="Name">Branch name without <c>refs/heads/</c>, e.g. <c>feature/login</c>.</param>
/// <param name="Upstream">The tracked remote branch, e.g. <c>origin/main</c>; null when no upstream is configured.</param>
/// <param name="Ahead">Commits on this branch that are not on its upstream; 0 without an upstream.</param>
/// <param name="Behind">Commits on the upstream that are not on this branch; 0 without an upstream.</param>
/// <param name="UpstreamGone">
/// An upstream is configured but the remote branch does not exist (deleted after a merge, or never pushed),
/// as of the last fetch.
/// </param>
/// <param name="LastCommitDate">Committer date of the branch tip.</param>
/// <param name="LastCommitAuthorEmail">Author e-mail of the branch tip, so only the user's own tips count as their activity.</param>
public sealed record BranchStatus(
    string Name,
    string? Upstream,
    int Ahead,
    int Behind,
    bool UpstreamGone,
    DateTimeOffset? LastCommitDate,
    string? LastCommitAuthorEmail = null);

/// <summary>The local branches and configured remotes of a repository.</summary>
/// <param name="Branches">Every local branch (<c>refs/heads</c>) with its tracking state.</param>
/// <param name="Remotes">Names of the configured remotes, e.g. <c>origin</c>. Empty means nothing is backed up anywhere.</param>
public sealed record RepositoryRefs(
    IReadOnlyList<BranchStatus> Branches,
    IReadOnlyList<string> Remotes);

/// <summary>A stash entry: work set aside with <c>git stash</c>.</summary>
/// <param name="Index">N in <c>stash@{N}</c>; 0 is the most recent stash.</param>
/// <param name="Message">The stash message, e.g. <c>WIP on main: 1a2b3c4 Fix login</c>.</param>
/// <param name="Date">When the stash was created.</param>
/// <param name="Branch">The branch the stash was made on, taken from the message; null for a detached HEAD.</param>
public sealed record Stash(int Index, string Message, DateTimeOffset Date, string? Branch);

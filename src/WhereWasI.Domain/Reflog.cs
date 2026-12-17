namespace WhereWasI.Domain;

/// <summary>What a reflog entry records. Plain commits are not listed: they are already on the timeline as commits.</summary>
public enum ReflogAction
{
    /// <summary>Switched branch or checked out a commit (<c>checkout: moving from a to b</c>, <c>git switch</c>).</summary>
    Checkout,

    /// <summary>Moved the branch with <c>git reset</c>.</summary>
    Reset,

    /// <summary>Finished a rebase; one entry per rebase, not one per picked commit.</summary>
    Rebase,

    /// <summary>Rewrote the last commit with <c>git commit --amend</c>.</summary>
    Amend,

    /// <summary>Merged another branch (<c>git merge</c>, or a merge commit).</summary>
    Merge,

    /// <summary>Updated the branch with <c>git pull</c>.</summary>
    Pull,

    /// <summary>Applied a commit with <c>git cherry-pick</c>.</summary>
    CherryPick,
}

/// <summary>
/// One entry of a repository's HEAD reflog: something the user did locally that moved HEAD. Shows work that commits
/// alone hide, such as branch switches and commits that were later rebased or squashed away.
/// </summary>
/// <param name="Sha">The commit HEAD pointed to after the action (full hash).</param>
/// <param name="Timestamp">When the action happened.</param>
/// <param name="Action">What kind of action it was.</param>
/// <param name="Message">The reflog message as git wrote it, e.g. <c>checkout: moving from main to feature/x</c>.</param>
public sealed record ReflogEntry(string Sha, DateTimeOffset Timestamp, ReflogAction Action, string Message)
{
    /// <summary>The first 7 characters of <see cref="Sha"/>, for display.</summary>
    public string ShortSha => Sha.Length > 7 ? Sha[..7] : Sha;
}

namespace WhereWasI.Domain;

/// <summary>A commit as read from git history.</summary>
/// <param name="Sha">Full commit hash.</param>
/// <param name="AuthorName">Name of the person who wrote the change.</param>
/// <param name="AuthorEmail">E-mail of the author; matched against <see cref="AuthorIdentity"/> to find the user's own commits.</param>
/// <param name="AuthorDate">When the change was written. The timeline places commits by this date, so rebased work stays where it was written.</param>
/// <param name="CommitDate">When the commit was created or last rewritten (rebase, amend, cherry-pick).</param>
/// <param name="Subject">First line of the commit message.</param>
/// <param name="Branch">The local branch the commit was reached from (e.g. <c>main</c>), or null if unknown or reached only from a detached HEAD.</param>
/// <param name="Files">Files changed by the commit. Empty for merge commits, and when the reader did not ask git for file lists.</param>
public sealed record Commit(
    string Sha,
    string AuthorName,
    string AuthorEmail,
    DateTimeOffset AuthorDate,
    DateTimeOffset CommitDate,
    string Subject,
    string? Branch,
    IReadOnlyList<FileChange> Files)
{
    /// <summary>The first 7 characters of <see cref="Sha"/>, as git shows abbreviated hashes.</summary>
    public string ShortSha => Sha.Length > 7 ? Sha[..7] : Sha;
}

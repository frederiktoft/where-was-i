namespace WhereWasI.Domain;

/// <param name="Branch">The local branch the commit was reached from (e.g. "main"), or null if unknown.</param>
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
    public string ShortSha => Sha.Length > 7 ? Sha[..7] : Sha;
}

using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>
/// Maps git's single-letter change status codes, shared by <c>git status --porcelain=v2</c> and
/// <c>git log --raw</c>, to <see cref="FileChangeKind"/>.
/// </summary>
internal static class GitChangeCodes
{
    /// <summary>Converts one status letter to its <see cref="FileChangeKind"/>.</summary>
    /// <param name="code">
    /// The status letter, e.g. <c>A</c> or <c>D</c>; for a scored raw status such as <c>R085</c> pass only the first
    /// character.
    /// </param>
    /// <returns>The matching kind; <c>M</c> and any unrecognised letter map to <see cref="FileChangeKind.Modified"/>.</returns>
    public static FileChangeKind ToKind(char code) => code switch
    {
        'A' => FileChangeKind.Added,
        'D' => FileChangeKind.Deleted,
        'R' => FileChangeKind.Renamed,
        'C' => FileChangeKind.Copied,
        'T' => FileChangeKind.TypeChanged,
        'U' => FileChangeKind.Unmerged,
        _ => FileChangeKind.Modified,
    };
}

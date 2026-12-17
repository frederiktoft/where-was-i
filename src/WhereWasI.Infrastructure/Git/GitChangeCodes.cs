using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

internal static class GitChangeCodes
{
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

using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>Parses <c>git status --porcelain=v2 -z --branch</c>.</summary>
internal static class GitStatusParser
{
    /// <param name="lastModified">Returns the modification time of a repository-relative path, or null if unknown.</param>
    public static WorkingTreeStatus Parse(string output, Func<string, DateTimeOffset?> lastModified)
    {
        string? branch = null;
        string? headSha = null;
        var entries = new List<WorkingTreeEntry>();
        var tokens = output.Split('\0');

        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (token.Length < 2)
            {
                continue;
            }

            switch (token[0])
            {
                case '#':
                    ParseHeader(token, ref branch, ref headSha);
                    break;
                case '1':
                {
                    var fields = token.Split(' ', 9);
                    AddOrdinary(entries, fields[1], fields[8], null, lastModified);
                    break;
                }

                case '2':
                {
                    var fields = token.Split(' ', 10);
                    AddOrdinary(entries, fields[1], fields[9], tokens[++i], lastModified);
                    break;
                }

                case 'u':
                {
                    var path = token.Split(' ', 11)[10];
                    entries.Add(new WorkingTreeEntry(path, WorkingTreeArea.Conflicted, FileChangeKind.Unmerged, null, lastModified(path)));
                    break;
                }

                case '?':
                {
                    var path = token[2..];
                    entries.Add(new WorkingTreeEntry(path, WorkingTreeArea.Untracked, FileChangeKind.Untracked, null, lastModified(path)));
                    break;
                }
            }
        }

        return new WorkingTreeStatus(headSha is null ? null : branch, headSha, entries);
    }

    private static void ParseHeader(string token, ref string? branch, ref string? headSha)
    {
        const string oidPrefix = "# branch.oid ";
        const string headPrefix = "# branch.head ";
        if (token.StartsWith(oidPrefix, StringComparison.Ordinal))
        {
            var oid = token[oidPrefix.Length..];
            headSha = oid == "(initial)" ? null : oid;
        }
        else if (token.StartsWith(headPrefix, StringComparison.Ordinal))
        {
            var head = token[headPrefix.Length..];
            branch = head == "(detached)" ? null : head;
        }
    }

    private static void AddOrdinary(
        List<WorkingTreeEntry> entries, string xy, string path, string? originalPath, Func<string, DateTimeOffset?> lastModified)
    {
        var modified = lastModified(path);
        Add(WorkingTreeArea.Staged, xy[0]);
        Add(WorkingTreeArea.Unstaged, xy[1]);

        void Add(WorkingTreeArea area, char code)
        {
            if (code == '.')
            {
                return;
            }

            var kind = GitChangeCodes.ToKind(code);
            var oldPath = kind is FileChangeKind.Renamed or FileChangeKind.Copied ? originalPath : null;
            entries.Add(new WorkingTreeEntry(path, area, kind, oldPath, modified));
        }
    }
}

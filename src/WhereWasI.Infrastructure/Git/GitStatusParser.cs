using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>Parses <c>git status --porcelain=v2 -z --branch</c>.</summary>
/// <remarks>
/// With <c>-z</c> every entry is NUL-terminated and paths are never quoted; a rename or copy entry (type <c>2</c>) is
/// followed by an extra token holding the original path. Ignored entries (<c>!</c>) are skipped. Stateless and
/// thread-safe.
/// </remarks>
internal static class GitStatusParser
{
    /// <summary>
    /// Parses complete status output into the current branch, the HEAD commit and the changed files.
    /// </summary>
    /// <param name="output">The raw standard output of git.</param>
    /// <param name="lastModified">Returns the modification time of a repository-relative path, or null if unknown.</param>
    /// <returns>
    /// The status. A file changed both in the index and in the working tree yields two entries (staged and unstaged).
    /// <see cref="WorkingTreeStatus.CurrentBranch"/> is null on a detached HEAD and on an unborn branch (no commits
    /// yet); <see cref="WorkingTreeStatus.HeadSha"/> is null on an unborn branch.
    /// </returns>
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

    /// <summary>
    /// Reads the <c># branch.oid</c> and <c># branch.head</c> header lines. Other headers (upstream, ahead/behind)
    /// are ignored: branch tracking comes from <see cref="GitRefParser"/>.
    /// </summary>
    /// <param name="token">One header line.</param>
    /// <param name="branch">Set to the branch name, or null on a detached HEAD.</param>
    /// <param name="headSha">Set to the HEAD commit, or null before the first commit (<c>(initial)</c>).</param>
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

    /// <summary>
    /// Adds the entries of an ordinary (type <c>1</c>) or rename/copy (type <c>2</c>) record: one per side of the
    /// <c>XY</c> code that is not <c>.</c>, where X is the staged and Y the unstaged change.
    /// </summary>
    /// <param name="entries">The list to add to.</param>
    /// <param name="xy">The two-letter status code; <c>.</c> means unchanged on that side.</param>
    /// <param name="path">The file's current repository-relative path.</param>
    /// <param name="originalPath">
    /// The path before a rename or copy (type <c>2</c> only); attached only to the side whose code is R or C.
    /// </param>
    /// <param name="lastModified">Supplies the file's modification time, looked up once for both sides.</param>
    private static void AddOrdinary(
        List<WorkingTreeEntry> entries, string xy, string path, string? originalPath, Func<string, DateTimeOffset?> lastModified)
    {
        var modified = lastModified(path);
        Add(WorkingTreeArea.Staged, xy[0]);
        Add(WorkingTreeArea.Unstaged, xy[1]);

        // Adds one entry for a side of the XY code, unless that side is unchanged.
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

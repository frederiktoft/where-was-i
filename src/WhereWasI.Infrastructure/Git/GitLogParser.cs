using System.Buffers;
using System.Globalization;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>Parses <c>git log -z --format=<see cref="Format"/></c>, optionally with <c>--raw --numstat</c>.</summary>
internal static class GitLogParser
{
    private const char RecordSeparator = '\x1e';
    private const char FieldSeparator = '\x1f';
    private const int FieldCount = 7;
    private static readonly SearchValues<char> HexDigits = SearchValues.Create("0123456789abcdef");

    /// <summary>The subject is last so that separators inside it cannot shift the other fields.</summary>
    public const string Format = "%x1e%H%x1f%an%x1f%ae%x1f%aI%x1f%cI%x1f%S%x1f%s";

    public static IReadOnlyList<Commit> Parse(string output)
    {
        var commits = new List<Commit>();
        foreach (var record in Records(output))
        {
            var headerEnd = record.IndexOf('\0', StringComparison.Ordinal);
            var header = headerEnd < 0 ? record : record[..headerEnd];
            var body = headerEnd < 0 ? string.Empty : record[(headerEnd + 1)..];

            var fields = header.Split(FieldSeparator, FieldCount);
            if (fields.Length != FieldCount)
            {
                throw new FormatException($"Unexpected git log record: '{header}'.");
            }

            commits.Add(new Commit(
                Sha: fields[0],
                AuthorName: fields[1],
                AuthorEmail: fields[2],
                AuthorDate: ParseDate(fields[3]),
                CommitDate: ParseDate(fields[4]),
                Subject: fields[6],
                Branch: BranchFromSource(fields[5]),
                Files: ParseFiles(body)));
        }

        return commits;
    }

    /// <summary>
    /// Splits on the record separator, rejoining pieces that do not start with "&lt;sha&gt;\x1f":
    /// those come from a separator character inside a commit subject.
    /// </summary>
    private static List<string> Records(string output)
    {
        var records = new List<string>();
        foreach (var part in output.Split(RecordSeparator))
        {
            if (records.Count > 0 && !StartsWithSha(part))
            {
                records[^1] += RecordSeparator + part;
            }
            else if (part.Length > 0)
            {
                records.Add(part);
            }
        }

        return records;
    }

    private static bool StartsWithSha(string part)
    {
        var end = part.IndexOf(FieldSeparator, StringComparison.Ordinal);
        return end is 40 or 64 && part.AsSpan(0, end).ContainsAnyExcept(HexDigits) is false;
    }

    internal static DateTimeOffset ParseDate(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.None);

    private static string? BranchFromSource(string source)
    {
        const string headsPrefix = "refs/heads/";
        if (source.Length == 0 || source == "HEAD")
        {
            return null;
        }

        return source.StartsWith(headsPrefix, StringComparison.Ordinal) ? source[headsPrefix.Length..] : source;
    }

    /// <summary>
    /// Raw entries (":mode mode sha sha STATUS\0path\0[newpath\0]") give the kind; numstat entries
    /// ("added\tdeleted\tpath\0" or "added\tdeleted\t\0old\0new\0") give line counts.
    /// </summary>
    private static List<FileChange> ParseFiles(string body)
    {
        var tokens = body.TrimStart('\n').Split('\0');
        var changes = new List<(string Path, FileChangeKind Kind, string? OldPath)>();
        var counts = new Dictionary<string, (int? Added, int? Deleted)>(StringComparer.Ordinal);

        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (token.Length == 0)
            {
                continue;
            }

            if (token[0] == ':')
            {
                var status = token[(token.LastIndexOf(' ') + 1)..];
                var kind = GitChangeCodes.ToKind(status[0]);
                if (kind is FileChangeKind.Renamed or FileChangeKind.Copied)
                {
                    var oldPath = tokens[++i];
                    changes.Add((tokens[++i], kind, oldPath));
                }
                else
                {
                    changes.Add((tokens[++i], kind, null));
                }
            }
            else
            {
                var parts = token.Split('\t', 3);
                var path = parts[2];
                if (path.Length == 0)
                {
                    i += 2;
                    path = tokens[i];
                }

                counts[path] = (ParseCount(parts[0]), ParseCount(parts[1]));
            }
        }

        return changes
            .Select(c =>
            {
                var (added, deleted) = counts.GetValueOrDefault(c.Path);
                return new FileChange(c.Path, c.Kind, c.OldPath, added, deleted);
            })
            .ToList();
    }

    private static int? ParseCount(string value) =>
        value == "-" ? null : int.Parse(value, CultureInfo.InvariantCulture);
}

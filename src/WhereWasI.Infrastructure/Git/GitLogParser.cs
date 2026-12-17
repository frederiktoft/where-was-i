using System.Buffers;
using System.Globalization;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>Parses <c>git log -z --format=<see cref="Format"/></c>, optionally with <c>--raw --numstat</c>.</summary>
/// <remarks>
/// Each commit record starts with 0x1E and has <see cref="FieldCount"/> header fields separated by 0x1F. With
/// <c>-z</c> the header is terminated by NUL and followed by the NUL-separated raw and numstat entries, if requested.
/// Stateless and thread-safe.
/// </remarks>
internal static class GitLogParser
{
    /// <summary>ASCII record separator (0x1E) that <see cref="Format"/> emits at the start of every commit.</summary>
    private const char RecordSeparator = '\x1e';

    /// <summary>ASCII unit separator (0x1F) between the header fields of a commit.</summary>
    private const char FieldSeparator = '\x1f';

    /// <summary>Number of header fields produced by <see cref="Format"/>.</summary>
    private const int FieldCount = 7;

    /// <summary>The lowercase hex digits git uses for object names; used to recognise the start of a record.</summary>
    private static readonly SearchValues<char> HexDigits = SearchValues.Create("0123456789abcdef");

    /// <summary>
    /// The <c>--format</c> value to pass to <c>git log</c>: a record separator, then SHA, author name, author e-mail,
    /// author date, committer date (both strict ISO 8601), the <c>--source</c> ref and the subject.
    /// </summary>
    /// <remarks>
    /// The subject is last so that separators inside it cannot shift the other fields. <c>%S</c> is only filled when
    /// <c>--source</c> is passed.
    /// </remarks>
    public const string Format = "%x1e%H%x1f%an%x1f%ae%x1f%aI%x1f%cI%x1f%S%x1f%s";

    /// <summary>Parses the complete output of a <c>git log -z</c> call that used <see cref="Format"/>.</summary>
    /// <param name="output">The raw standard output of git.</param>
    /// <returns>
    /// The commits in the order git printed them. <see cref="Commit.Files"/> is empty unless the output contains
    /// <c>--raw</c> entries.
    /// </returns>
    /// <exception cref="FormatException">A record does not have the expected fields.</exception>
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
    /// <param name="output">The raw standard output of git.</param>
    /// <returns>One string per commit, without its leading record separator.</returns>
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

    /// <summary>
    /// Determines whether <paramref name="part"/> starts with a full SHA-1 (40) or SHA-256 (64) object name followed
    /// by the field separator, that is, whether it is the start of a genuine commit record.
    /// </summary>
    private static bool StartsWithSha(string part)
    {
        var end = part.IndexOf(FieldSeparator, StringComparison.Ordinal);
        return end is 40 or 64 && part.AsSpan(0, end).ContainsAnyExcept(HexDigits) is false;
    }

    /// <summary>
    /// Parses a strict ISO 8601 date as git prints it (<c>%aI</c>, <c>%cI</c>, <c>iso-strict</c>), keeping its UTC
    /// offset. Shared by the other git parsers.
    /// </summary>
    /// <exception cref="FormatException"><paramref name="value"/> is not a valid date.</exception>
    internal static DateTimeOffset ParseDate(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.None);

    /// <summary>
    /// Converts the <c>%S</c> (<c>--source</c>) ref of a commit into a branch name: a <c>refs/heads/</c> prefix is
    /// stripped, any other ref is returned as printed.
    /// </summary>
    /// <returns>The branch name, or null when there is no source or the commit was only reached through HEAD.</returns>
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
    /// <param name="body">The part of a commit record after the header's NUL terminator.</param>
    /// <returns>
    /// One change per raw entry, in output order, with the line counts of the numstat entry for the same path; counts
    /// are null for binary files or when there is no numstat entry.
    /// </returns>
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
                    // Rename or copy: the old and new paths follow as separate tokens; key the counts by the new path.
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

    /// <summary>Parses a numstat line count; <c>-</c>, which git prints for binary files, yields null.</summary>
    private static int? ParseCount(string value) =>
        value == "-" ? null : int.Parse(value, CultureInfo.InvariantCulture);
}

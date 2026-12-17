using System.Globalization;
using System.Text.RegularExpressions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>Parses <c>git for-each-ref --format=<see cref="Format"/></c> and <c>git remote</c>.</summary>
internal static partial class GitRefParser
{
    public const string Format =
        "%(refname:lstrip=2)%1f%(upstream:short)%1f%(upstream:track)%1f%(committerdate:iso-strict)%1f%(authoremail:trim)%00";

    public static IReadOnlyList<BranchStatus> ParseBranches(string output)
    {
        var branches = new List<BranchStatus>();
        foreach (var record in output.Split('\0'))
        {
            var line = record.Trim('\n', '\r');
            if (line.Length == 0)
            {
                continue;
            }

            var fields = line.Split('\x1f');
            if (fields.Length != 5)
            {
                throw new FormatException($"Unexpected git for-each-ref record: '{line}'.");
            }

            var track = fields[2];
            branches.Add(new BranchStatus(
                Name: fields[0],
                Upstream: fields[1].Length == 0 ? null : fields[1],
                Ahead: ReadCount(AheadPattern(), track),
                Behind: ReadCount(BehindPattern(), track),
                UpstreamGone: track == "[gone]",
                LastCommitDate: fields[3].Length == 0 ? null : GitLogParser.ParseDate(fields[3]),
                LastCommitAuthorEmail: fields[4].Length == 0 ? null : fields[4]));
        }

        return branches;
    }

    public static IReadOnlyList<string> ParseRemotes(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static int ReadCount(Regex pattern, string track)
    {
        var match = pattern.Match(track);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
    }

    [GeneratedRegex(@"ahead (\d+)")]
    private static partial Regex AheadPattern();

    [GeneratedRegex(@"behind (\d+)")]
    private static partial Regex BehindPattern();
}

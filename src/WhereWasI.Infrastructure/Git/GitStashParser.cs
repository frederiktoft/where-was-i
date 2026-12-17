using System.Globalization;
using System.Text.RegularExpressions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>Parses <c>git stash list -z --format=<see cref="Format"/></c>.</summary>
internal static partial class GitStashParser
{
    public const string Format = "%gd%x1f%cI%x1f%gs";

    public static IReadOnlyList<Stash> Parse(string output)
    {
        var stashes = new List<Stash>();
        foreach (var record in output.Split('\0'))
        {
            var line = record.TrimStart('\n');
            if (line.Length == 0)
            {
                continue;
            }

            var fields = line.Split('\x1f', 3);
            var index = IndexPattern().Match(fields.Length == 3 ? fields[0] : string.Empty);
            if (!index.Success)
            {
                throw new FormatException($"Unexpected git stash list record: '{line}'.");
            }

            var message = fields[2];
            var branch = BranchPattern().Match(message);
            stashes.Add(new Stash(
                Index: int.Parse(index.Groups[1].Value, CultureInfo.InvariantCulture),
                Message: message,
                Date: GitLogParser.ParseDate(fields[1]),
                Branch: branch.Success && branch.Groups[1].Value != "(no branch)" ? branch.Groups[1].Value : null));
        }

        return stashes;
    }

    [GeneratedRegex(@"^stash@\{(\d+)\}$")]
    private static partial Regex IndexPattern();

    [GeneratedRegex("^(?:WIP on|On) ([^:]+):")]
    private static partial Regex BranchPattern();
}

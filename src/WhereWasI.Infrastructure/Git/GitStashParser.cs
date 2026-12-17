using System.Globalization;
using System.Text.RegularExpressions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>Parses <c>git stash list -z --format=<see cref="Format"/></c>.</summary>
/// <remarks>Stateless and thread-safe.</remarks>
internal static partial class GitStashParser
{
    /// <summary>
    /// The <c>--format</c> value for <c>git stash list</c>: the reflog selector (<c>stash@{n}</c>), the stash's
    /// committer date (strict ISO 8601) and the reflog subject (the stash message), separated by 0x1F.
    /// </summary>
    public const string Format = "%gd%x1f%cI%x1f%gs";

    /// <summary>Parses the output of <c>git stash list -z</c> run with <see cref="Format"/>.</summary>
    /// <param name="output">The raw standard output of git.</param>
    /// <returns>
    /// The stashes in output order (newest first). <see cref="Stash.Branch"/> is null for a stash made on a detached
    /// HEAD or whose message names no branch.
    /// </returns>
    /// <exception cref="FormatException">A record lacks the expected fields or a valid <c>stash@{n}</c> selector.</exception>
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

    /// <summary>Matches a reflog selector such as <c>stash@{2}</c> and captures the index.</summary>
    [GeneratedRegex(@"^stash@\{(\d+)\}$")]
    private static partial Regex IndexPattern();

    /// <summary>
    /// Captures the branch from a stash message: <c>WIP on &lt;branch&gt;:</c> (default message) or
    /// <c>On &lt;branch&gt;:</c> (message given with <c>git stash push -m</c>).
    /// </summary>
    [GeneratedRegex("^(?:WIP on|On) ([^:]+):")]
    private static partial Regex BranchPattern();
}

using System.Globalization;
using System.Text.RegularExpressions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>Parses <c>git for-each-ref --format=<see cref="Format"/></c> and <c>git remote</c>.</summary>
/// <remarks>Stateless and thread-safe.</remarks>
internal static partial class GitRefParser
{
    /// <summary>
    /// The <c>--format</c> value for <c>git for-each-ref refs/heads</c>: branch name, upstream, tracking state, last
    /// commit date (strict ISO 8601) and author e-mail, separated by 0x1F, each record terminated by NUL.
    /// </summary>
    /// <remarks>
    /// <c>refname:lstrip=2</c> is used instead of <c>refname:short</c> because <c>:short</c> disambiguates, printing
    /// e.g. <c>heads/main</c> when a tag named <c>main</c> also exists; stripping <c>refs/heads/</c> always yields the
    /// plain branch name, slashes included (<c>feature/x</c>). git still prints a newline after each record.
    /// </remarks>
    public const string Format =
        "%(refname:lstrip=2)%1f%(upstream:short)%1f%(upstream:track)%1f%(committerdate:iso-strict)%1f%(authoremail:trim)%00";

    /// <summary>Parses the output of <c>git for-each-ref</c> run with <see cref="Format"/>.</summary>
    /// <param name="output">The raw standard output of git.</param>
    /// <returns>
    /// One status per branch, in output order. <see cref="BranchStatus.Upstream"/> is null for a branch without an
    /// upstream; ahead/behind are 0 when in sync, without upstream, or when the upstream is gone.
    /// </returns>
    /// <exception cref="FormatException">A record does not have five fields, or its date is invalid.</exception>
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

    /// <summary>Parses the output of <c>git remote</c>: one remote name per line.</summary>
    /// <param name="output">The raw standard output of git.</param>
    /// <returns>The remote names; empty when the repository has no remotes.</returns>
    public static IReadOnlyList<string> ParseRemotes(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// Reads the number captured by <paramref name="pattern"/> from an <c>%(upstream:track)</c> value such as
    /// <c>[ahead 2, behind 1]</c>.
    /// </summary>
    /// <returns>The count, or 0 when the value does not mention it.</returns>
    private static int ReadCount(Regex pattern, string track)
    {
        var match = pattern.Match(track);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
    }

    /// <summary>Captures the number of commits the branch is ahead of its upstream.</summary>
    [GeneratedRegex(@"ahead (\d+)")]
    private static partial Regex AheadPattern();

    /// <summary>Captures the number of commits the branch is behind its upstream.</summary>
    [GeneratedRegex(@"behind (\d+)")]
    private static partial Regex BehindPattern();
}

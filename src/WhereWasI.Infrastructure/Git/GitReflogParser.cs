using System.Text.RegularExpressions;
using WhereWasI.Domain;

namespace WhereWasI.Infrastructure.Git;

/// <summary>
/// Parses <c>git log --walk-reflogs --date=iso-strict -z --format=<see cref="Format"/></c> and keeps the entries
/// that record a user action worth showing (see <see cref="Classify"/>).
/// </summary>
/// <remarks>Stateless and thread-safe.</remarks>
internal static partial class GitReflogParser
{
    /// <summary>
    /// The <c>--format</c> value for <c>git log --walk-reflogs</c>: the full commit hash, the reflog selector and the
    /// reflog subject (the message git wrote), separated by 0x1F.
    /// </summary>
    /// <remarks>
    /// There is no placeholder for the reflog entry's own time; with <c>--date=iso-strict</c> the selector carries it
    /// as <c>HEAD@{2026-12-17T10:17:42+01:00}</c>, offset included. The commit dates (<c>%aI</c>, <c>%cI</c>) would be
    /// wrong for a checkout or reset, which point at an older commit.
    /// </remarks>
    public const string Format = "%H%x1f%gd%x1f%gs";

    /// <summary>Parses the output of <c>git log --walk-reflogs -z</c> run with <see cref="Format"/>.</summary>
    /// <param name="output">The raw standard output of git.</param>
    /// <returns>The recognised entries in output order (newest first); every other entry is left out.</returns>
    /// <exception cref="FormatException">A record lacks the expected fields or a dated reflog selector.</exception>
    public static IReadOnlyList<ReflogEntry> Parse(string output)
    {
        var entries = new List<ReflogEntry>();
        foreach (var record in output.Split('\0'))
        {
            var line = record.TrimStart('\n');
            if (line.Length == 0)
            {
                continue;
            }

            var fields = line.Split('\x1f', 3);
            var date = SelectorPattern().Match(fields.Length == 3 ? fields[1] : string.Empty);
            if (!date.Success)
            {
                throw new FormatException($"Unexpected git reflog record: '{line}'.");
            }

            var message = fields[2];
            if (Classify(message) is { } action)
            {
                entries.Add(new ReflogEntry(fields[0], GitLogParser.ParseDate(date.Groups[1].Value), action, message));
            }
        }

        return entries;
    }

    /// <summary>Maps a reflog message to the action it records.</summary>
    /// <param name="message">The reflog subject, e.g. <c>checkout: moving from main to feature/x</c>.</param>
    /// <returns>The action, or null for entries that are left out.</returns>
    /// <remarks>
    /// <para>
    /// Left out: plain commits (<c>commit:</c>, <c>commit (initial):</c>; they are on the timeline as commits), clones,
    /// branch creation, reverts, a checkout of the branch already checked out, and <c>reset: moving to HEAD</c>, which
    /// does not move the branch and is written by every <c>git stash</c> and <c>git merge --abort</c>.
    /// </para>
    /// <para>
    /// A rebase writes one entry per step (<c>start</c>, <c>pick</c>, <c>squash</c>, <c>abort</c>, ...); only
    /// <c>(finish)</c> is kept, so a rebase counts once and an aborted one not at all. <c>git pull --rebase</c> writes
    /// the same steps prefixed with its command line (<c>pull --rebase (finish): ...</c>) and becomes one
    /// <see cref="ReflogAction.Pull"/>. Older git wrote <c>rebase -i (finish)</c> for interactive rebases.
    /// </para>
    /// <para>
    /// <c>commit (merge):</c> and <c>commit (cherry-pick):</c> are the commits that finish a merge or cherry-pick
    /// after conflicts were resolved.
    /// </para>
    /// </remarks>
    internal static ReflogAction? Classify(string message)
    {
        var step = StepPattern().Match(message);
        if (step.Success)
        {
            if (step.Groups["step"].Value != "finish")
            {
                return null;
            }

            return step.Groups["command"].Value == "pull" ? ReflogAction.Pull : ReflogAction.Rebase;
        }

        var checkout = CheckoutPattern().Match(message);
        if (checkout.Success)
        {
            return checkout.Groups["from"].Value == checkout.Groups["to"].Value ? null : ReflogAction.Checkout;
        }

        if (message.StartsWith("reset: ", StringComparison.Ordinal))
        {
            return message == "reset: moving to HEAD" ? null : ReflogAction.Reset;
        }

        if (message.StartsWith("commit (amend): ", StringComparison.Ordinal))
        {
            return ReflogAction.Amend;
        }

        if (MergePattern().IsMatch(message) || message.StartsWith("commit (merge): ", StringComparison.Ordinal))
        {
            return ReflogAction.Merge;
        }

        if (PullPattern().IsMatch(message))
        {
            return ReflogAction.Pull;
        }

        if (message.StartsWith("cherry-pick: ", StringComparison.Ordinal)
            || message.StartsWith("commit (cherry-pick): ", StringComparison.Ordinal))
        {
            return ReflogAction.CherryPick;
        }

        return null;
    }

    /// <summary>Captures the date from a reflog selector printed with <c>--date=iso-strict</c>, e.g. <c>HEAD@{2026-12-17T10:17:42+01:00}</c>.</summary>
    [GeneratedRegex(@"@\{([^}]+)\}$")]
    private static partial Regex SelectorPattern();

    /// <summary>
    /// Matches a rebase step written by <c>git rebase</c> (<c>rebase (pick): ...</c>, <c>rebase -i (finish): ...</c>) or
    /// <c>git pull --rebase</c> (<c>pull -q --rebase (start): ...</c>) and captures the command and the step.
    /// </summary>
    [GeneratedRegex(@"^(?<command>rebase|pull)\b[^:(]*\((?<step>[^)]+)\)")]
    private static partial Regex StepPattern();

    /// <summary>Matches <c>checkout: moving from A to B</c> (also written by <c>git switch</c>) and captures both ends.</summary>
    [GeneratedRegex(@"^checkout: moving from (?<from>\S+) to (?<to>\S+)$")]
    private static partial Regex CheckoutPattern();

    /// <summary>Matches <c>merge &lt;what&gt;: &lt;how&gt;</c>, e.g. <c>merge feature: Fast-forward</c>.</summary>
    [GeneratedRegex(@"^merge [^:]+: ")]
    private static partial Regex MergePattern();

    /// <summary>Matches <c>pull: ...</c> or <c>pull &lt;options&gt;: ...</c>, e.g. <c>pull --no-rebase: Merge made by the 'ort' strategy.</c></summary>
    [GeneratedRegex(@"^pull(?: [^:]*)?: ")]
    private static partial Regex PullPattern();
}

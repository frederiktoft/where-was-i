using System.Text.RegularExpressions;
using WhereWasI.Domain;

namespace WhereWasI.Application.Timelines;

/// <summary>
/// How <see cref="ReflogDescriber"/> formats the parts of a description, so each front end can use the same wording
/// with its own markup.
/// </summary>
/// <param name="Ref">Formats a branch or other ref name, e.g. as a Markdown code span.</param>
/// <param name="Sha">Formats a short commit hash.</param>
/// <param name="Text">Formats free text taken from git's message (a commit subject or the whole message), e.g. escaping it.</param>
/// <param name="ShaAfterRef">
/// Whether to add the hash after a named target ("Rebased feature/x (a1b2c3d)"); front ends that show the hash
/// elsewhere turn this off.
/// </param>
public sealed record ReflogFormat(Func<string, string> Ref, Func<string, string> Sha, Func<string, string> Text, bool ShaAfterRef = true)
{
    /// <summary>Plain text: names and hashes as they are, free text on a single line.</summary>
    public static ReflogFormat PlainText { get; } = new(name => name, sha => sha, ReflogDescriber.SingleLine);
}

/// <summary>
/// Describes reflog entries in plain words, e.g. "Switched to feature/x", "Rebased feature/x (a1b2c3d)" or
/// "Amended a1b2c3d: Fix login". The timeline views, the command line and the Markdown export all use it, so they
/// say the same thing.
/// </summary>
/// <remarks>
/// Messages are parsed leniently: git's wording varies between commands and versions (<c>git switch</c> and
/// <c>git checkout</c> both write <c>checkout: moving from a to b</c>; <c>rebase -i (finish): refs/heads/x onto
/// 1a2b3c4</c> versus <c>rebase (finish): returning to refs/heads/x</c>). When a message does not match, the text
/// falls back to the action and the commit HEAD moved to.
/// </remarks>
public static partial class ReflogDescriber
{
    /// <summary>Describes a reflog entry in a few words.</summary>
    /// <param name="entry">The reflog entry.</param>
    /// <param name="format">How to format names, hashes and free text; <see cref="ReflogFormat.PlainText"/> for plain text.</param>
    /// <returns>The description, without time or symbol.</returns>
    public static string Describe(ReflogEntry entry, ReflogFormat format)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(format);

        var sha = format.Sha(entry.ShortSha);
        string Named(string verb, string name) =>
            format.ShaAfterRef ? $"{verb} {format.Ref(name)} ({sha})" : $"{verb} {format.Ref(name)}";

        switch (entry.Action)
        {
            case ReflogAction.Checkout:
                var checkout = CheckoutRegex().Match(entry.Message);
                if (!checkout.Success)
                {
                    return $"Switched to {sha}";
                }

                var target = checkout.Groups["to"].Value;
                return HashRegex().IsMatch(target) ? $"Checked out {sha} (detached HEAD)" : $"Switched to {format.Ref(target)}";

            case ReflogAction.Reset:
                var reset = ResetRegex().Match(entry.Message);
                return reset.Success && !HashRegex().IsMatch(reset.Groups["to"].Value)
                    ? Named("Reset to", reset.Groups["to"].Value)
                    : $"Reset to {sha}";

            case ReflogAction.Rebase:
                var branch = BranchRefRegex().Match(entry.Message);
                return branch.Success ? Named("Rebased", branch.Groups["branch"].Value) : $"Rebased, now at {sha}";

            case ReflogAction.Amend:
                return WithSubject($"Amended {sha}", AmendRegex().Match(entry.Message), format);

            case ReflogAction.Merge:
                var merge = MergeRegex().Match(entry.Message);
                return merge.Success
                    ? Named("Merged", merge.Groups["branch"].Value)
                    : WithSubject($"Merged {sha}", MergeCommitRegex().Match(entry.Message), format);

            case ReflogAction.Pull:
                return $"Pulled, now at {sha}";

            case ReflogAction.CherryPick:
                return WithSubject($"Cherry-picked {sha}", CherryPickRegex().Match(entry.Message), format);

            default:
                return format.ShaAfterRef ? $"{format.Text(entry.Message)} ({sha})" : format.Text(entry.Message);
        }
    }

    /// <summary>
    /// The branch a reflog entry moves to or merges and the commit subject it quotes, as far as its message says:
    /// the target of a checkout, reset or rebase, the merged branch, and the subject of an amend, cherry-pick or
    /// merge commit. A branch switched away from is not returned, nor are commit hashes.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The branch and subject; either is null when the message names none.</returns>
    public static (string? Branch, string? Subject) Mentions(ReflogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        static string? Group(Match match, string name) =>
            match.Success && match.Groups[name].Value.Trim() is { Length: > 0 } value && !HashRegex().IsMatch(value) ? value : null;

        return entry.Action switch
        {
            ReflogAction.Checkout => (Group(CheckoutRegex().Match(entry.Message), "to"), null),
            ReflogAction.Reset => (Group(ResetRegex().Match(entry.Message), "to"), null),
            ReflogAction.Rebase => (Group(BranchRefRegex().Match(entry.Message), "branch"), null),
            ReflogAction.Amend => (null, Group(AmendRegex().Match(entry.Message), "subject")),
            ReflogAction.CherryPick => (null, Group(CherryPickRegex().Match(entry.Message), "subject")),
            ReflogAction.Merge => (Group(MergeRegex().Match(entry.Message), "branch"), Group(MergeCommitRegex().Match(entry.Message), "subject")),
            _ => (null, null),
        };
    }

    /// <summary>Replaces line breaks with spaces, so a message always fits on one line.</summary>
    /// <param name="text">The raw text.</param>
    /// <returns>The text on one line.</returns>
    public static string SingleLine(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.ReplaceLineEndings(" ");
    }

    /// <summary>Appends ": subject" to <paramref name="text"/> when <paramref name="match"/> captured a non-blank subject.</summary>
    /// <param name="text">The start of the description, e.g. "Amended a1b2c3d", already formatted.</param>
    /// <param name="match">A match with a <c>subject</c> group, possibly unsuccessful.</param>
    /// <param name="format">Formats the subject.</param>
    /// <returns>The description, with the subject when there is one.</returns>
    private static string WithSubject(string text, Match match, ReflogFormat format)
    {
        var subject = match.Success ? match.Groups["subject"].Value.Trim() : string.Empty;
        return subject.Length == 0 ? text : $"{text}: {format.Text(subject)}";
    }

    /// <summary>Matches <c>checkout: moving from a to b</c>, capturing the target in <c>to</c>.</summary>
    [GeneratedRegex(@"^checkout: moving from \S+ to (?<to>\S+)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex CheckoutRegex();

    /// <summary>Matches <c>reset: moving to HEAD~1</c>, capturing the target in <c>to</c>.</summary>
    [GeneratedRegex(@"^reset: moving to (?<to>\S+)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex ResetRegex();

    /// <summary>Finds the rebased branch in a rebase message, e.g. <c>refs/heads/feature/x</c>, capturing <c>branch</c>.</summary>
    [GeneratedRegex(@"refs/heads/(?<branch>\S+)", RegexOptions.CultureInvariant)]
    private static partial Regex BranchRefRegex();

    /// <summary>Matches <c>commit (amend): subject</c>, capturing <c>subject</c>.</summary>
    [GeneratedRegex(@"^commit \(amend\): (?<subject>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex AmendRegex();

    /// <summary>Matches <c>merge feature/x: Fast-forward</c> (from <c>git merge</c>), capturing <c>branch</c>.</summary>
    [GeneratedRegex(@"^merge (?<branch>\S+):", RegexOptions.CultureInvariant)]
    private static partial Regex MergeRegex();

    /// <summary>Matches <c>commit (merge): subject</c> (a merge commit after resolving conflicts), capturing <c>subject</c>.</summary>
    [GeneratedRegex(@"^commit \(merge\): (?<subject>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex MergeCommitRegex();

    /// <summary>Matches <c>cherry-pick: subject</c>, capturing <c>subject</c>.</summary>
    [GeneratedRegex(@"^cherry-pick: (?<subject>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex CherryPickRegex();

    /// <summary>Matches an abbreviated or full commit hash, to tell a detached checkout or reset from a named ref.</summary>
    [GeneratedRegex(@"^[0-9a-fA-F]{7,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex HashRegex();
}

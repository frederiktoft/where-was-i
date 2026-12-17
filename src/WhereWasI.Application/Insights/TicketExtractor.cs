using System.Text.RegularExpressions;

namespace WhereWasI.Application.Insights;

/// <summary>
/// Finds ticket IDs such as <c>ABC-123</c> in branch names and commit, stash and reflog messages. Create one with
/// <see cref="Create"/> from <see cref="Abstractions.AppSettings.TicketPattern"/>, or use <see cref="Default"/>.
/// </summary>
/// <remarks>
/// <para>
/// Branch names are matched case-insensitively, because they are often written in lower case
/// (<c>feature/abc-123-login</c>). Messages are matched case-sensitively, because lower-case words followed by a
/// number are common in prose (<c>covid-19</c>, <c>top-10</c>) while ticket IDs in messages are normally written in
/// upper case. A custom pattern follows the same rule: it is used as written for messages, and with
/// <see cref="RegexOptions.IgnoreCase"/> for branch names; start it with <c>(?i)</c> to ignore case in messages too.
/// </para>
/// <para>
/// IDs are normalized to upper case, so <c>abc-123</c> in a branch and <c>ABC-123</c> in a commit subject are the
/// same ticket. A custom pattern's whole match is the ID.
/// </para>
/// <para>
/// The default pattern skips IDs whose prefix is in <see cref="NonTicketPrefixes"/> (<c>UTF-8</c>, <c>SHA-256</c>,
/// <c>ISO-8601</c>, <c>release-2</c> and the like). A custom pattern is used without that list, since it is under
/// the user's control.
/// </para>
/// <para>Immutable and thread-safe.</para>
/// </remarks>
public sealed partial class TicketExtractor
{
    /// <summary>
    /// The built-in pattern: a prefix of 2 to 10 letters and digits starting with a letter, a hyphen and a number,
    /// not directly preceded or followed by a letter or digit (so <c>_</c>, <c>/</c> and <c>-</c> separate IDs).
    /// </summary>
    public const string DefaultPattern = @"(?<![A-Za-z0-9])[A-Z][A-Z0-9]{1,9}-[0-9]+(?![A-Za-z0-9])";

    /// <summary>
    /// Prefixes that the default pattern does not treat as tickets: standards, encodings, algorithms and versions
    /// (<c>UTF-8</c>, <c>SHA-256</c>, <c>ISO-8601</c>, <c>RFC-7231</c>, <c>CVE-2024</c>), and words that are often
    /// followed by a number in branch names (<c>release-2</c>, <c>hotfix-1</c>, <c>phase-4</c>). Upper case.
    /// </summary>
    public static readonly IReadOnlySet<string> NonTicketPrefixes = new HashSet<string>(StringComparer.Ordinal)
    {
        // Standards, encodings, algorithms, protocols and time zones.
        "UTF", "UCS", "ISO", "IEC", "IEEE", "RFC", "CVE", "ECMA", "PEP", "SHA", "MD", "AES", "RSA", "CRC", "HTTP",
        "TLS", "SSL", "UTC", "GMT", "CP", "WIN", "COVID",

        // Words followed by a number in branch names.
        "RELEASE", "HOTFIX", "FIX", "BUGFIX", "VERSION", "RC", "ALPHA", "BETA", "PHASE", "PART", "STEP", "TEST",
        "TEMP", "TMP", "WIP", "BACKUP", "SPIKE", "TRY", "ATTEMPT",
    };

    /// <summary>The pattern applied to messages: case-sensitive unless the pattern itself says otherwise.</summary>
    private readonly Regex _messagePattern;

    /// <summary>The same pattern with <see cref="RegexOptions.IgnoreCase"/>, applied to branch names.</summary>
    private readonly Regex _branchPattern;

    /// <summary>Whether matches whose prefix is in <see cref="NonTicketPrefixes"/> are dropped; only for the default pattern.</summary>
    private readonly bool _skipNonTicketPrefixes;

    /// <summary>Creates an extractor from already-built patterns; use <see cref="Create"/> or <see cref="Default"/>.</summary>
    /// <param name="messagePattern">The pattern for messages.</param>
    /// <param name="branchPattern">The case-insensitive pattern for branch names.</param>
    /// <param name="skipNonTicketPrefixes">Whether to apply <see cref="NonTicketPrefixes"/>.</param>
    private TicketExtractor(Regex messagePattern, Regex branchPattern, bool skipNonTicketPrefixes)
    {
        _messagePattern = messagePattern;
        _branchPattern = branchPattern;
        _skipNonTicketPrefixes = skipNonTicketPrefixes;
    }

    /// <summary>An extractor with <see cref="DefaultPattern"/> and <see cref="NonTicketPrefixes"/>.</summary>
    public static TicketExtractor Default { get; } = new(DefaultMessageRegex(), DefaultBranchRegex(), skipNonTicketPrefixes: true);

    /// <summary>Creates an extractor for a custom pattern, or the default one when no pattern is given.</summary>
    /// <param name="customPattern">
    /// A .NET regular expression whose whole match is a ticket ID, normally <see cref="Abstractions.AppSettings.TicketPattern"/>;
    /// null or blank for <see cref="Default"/>.
    /// </param>
    /// <returns>The extractor.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="customPattern"/> is not a valid regular expression; the message says so and why, for front
    /// ends to show as is (no parameter name is set, so .NET does not append one to the message).
    /// </exception>
    public static TicketExtractor Create(string? customPattern)
    {
        if (string.IsNullOrWhiteSpace(customPattern))
        {
            return Default;
        }

        try
        {
            return new TicketExtractor(
                new Regex(customPattern, RegexOptions.CultureInvariant),
                new Regex(customPattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase),
                skipNonTicketPrefixes: false);
        }
        catch (ArgumentException ex)
        {
            throw new ArgumentException($"The ticket pattern '{customPattern}' is not a valid regular expression: {ex.Message}", ex);
        }
    }

    /// <summary>Finds the ticket IDs in a branch name, ignoring case.</summary>
    /// <param name="branch">A branch name such as <c>feature/abc-123-login</c>; null finds nothing.</param>
    /// <returns>Distinct upper-case IDs in order of appearance; empty when there are none.</returns>
    public IReadOnlyList<string> FindInBranch(string? branch) => Find(_branchPattern, branch);

    /// <summary>Finds the ticket IDs in a commit subject or a stash or reflog message, respecting case.</summary>
    /// <param name="message">The message; null finds nothing.</param>
    /// <returns>Distinct upper-case IDs in order of appearance; empty when there are none.</returns>
    public IReadOnlyList<string> FindInMessage(string? message) => Find(_messagePattern, message);

    /// <summary>Runs a pattern over a text and normalizes the matches.</summary>
    /// <param name="pattern">The pattern to apply.</param>
    /// <param name="text">The text to search; null finds nothing.</param>
    /// <returns>Distinct upper-case IDs in order of appearance, without empty matches and skipped prefixes.</returns>
    private List<string> Find(Regex pattern, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        return pattern.Matches(text)
            .Select(m => m.Value.ToUpperInvariant())
            .Where(id => id.Length > 0 && !(_skipNonTicketPrefixes && NonTicketPrefixes.Contains(id[..id.IndexOf('-', StringComparison.Ordinal)])))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary><see cref="DefaultPattern"/> for messages: upper-case prefixes only.</summary>
    [GeneratedRegex(DefaultPattern, RegexOptions.CultureInvariant)]
    private static partial Regex DefaultMessageRegex();

    /// <summary><see cref="DefaultPattern"/> for branch names: any case.</summary>
    [GeneratedRegex(DefaultPattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DefaultBranchRegex();
}

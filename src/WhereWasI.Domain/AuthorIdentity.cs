namespace WhereWasI.Domain;

/// <summary>
/// The set of e-mail addresses that count as "me". Used to keep only the user's own commits on the timeline and
/// to decide which branch tips count as the user's activity.
/// </summary>
/// <remarks>
/// Built from <c>user.email</c> in the global and per-repository git config plus any additional addresses from the
/// settings. Comparison is case-insensitive and ignores surrounding whitespace.
/// </remarks>
public sealed class AuthorIdentity
{
    /// <summary>Trimmed addresses with a case-insensitive comparer, so lookups ignore case.</summary>
    private readonly HashSet<string> _emails;

    /// <summary>Creates an identity from the given addresses; blank entries are ignored and duplicates collapsed.</summary>
    /// <param name="emails">E-mail addresses, in any case and possibly with surrounding whitespace.</param>
    public AuthorIdentity(IEnumerable<string> emails)
    {
        _emails = new HashSet<string>(
            emails.Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim()),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The distinct, trimmed addresses that count as "me"; may be empty when nothing is configured.</summary>
    public IReadOnlyCollection<string> Emails => _emails;

    /// <summary>Whether <paramref name="email"/> is one of the user's addresses.</summary>
    /// <param name="email">An author e-mail as reported by git.</param>
    /// <returns><see langword="true"/> when the address matches, ignoring case and surrounding whitespace.</returns>
    public bool Matches(string email) => _emails.Contains(email.Trim());
}

namespace WhereWasI.Domain;

/// <summary>The set of e-mail addresses that count as "me".</summary>
public sealed class AuthorIdentity
{
    private readonly HashSet<string> _emails;

    public AuthorIdentity(IEnumerable<string> emails)
    {
        _emails = new HashSet<string>(
            emails.Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim()),
            StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyCollection<string> Emails => _emails;

    public bool Matches(string email) => _emails.Contains(email.Trim());
}

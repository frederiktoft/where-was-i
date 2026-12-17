namespace WhereWasI.Domain;

/// <summary>Inclusive start, exclusive end.</summary>
public sealed record DateRange
{
    public DateRange(DateTimeOffset from, DateTimeOffset to)
    {
        if (to < from)
        {
            throw new ArgumentException("End must not be before start.", nameof(to));
        }

        From = from;
        To = to;
    }

    public DateTimeOffset From { get; }

    public DateTimeOffset To { get; }

    public bool Contains(DateTimeOffset timestamp) => timestamp >= From && timestamp < To;
}

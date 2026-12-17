namespace WhereWasI.Domain;

/// <summary>
/// A period of time to scan and show: inclusive start, exclusive end.
/// </summary>
/// <remarks>
/// Front ends use whole local days, and a range that includes today ends at the start of tomorrow rather than at
/// "now". File modification times can be slightly later than a "now" taken before the scan, and they would
/// otherwise fall outside the range.
/// </remarks>
public sealed record DateRange
{
    /// <summary>Creates a range from <paramref name="from"/> (inclusive) to <paramref name="to"/> (exclusive).</summary>
    /// <param name="from">First instant inside the range.</param>
    /// <param name="to">First instant after the range; may equal <paramref name="from"/> for an empty range.</param>
    /// <exception cref="ArgumentException"><paramref name="to"/> is before <paramref name="from"/>.</exception>
    public DateRange(DateTimeOffset from, DateTimeOffset to)
    {
        if (to < from)
        {
            throw new ArgumentException("End must not be before start.", nameof(to));
        }

        From = from;
        To = to;
    }

    /// <summary>First instant inside the range (inclusive).</summary>
    public DateTimeOffset From { get; }

    /// <summary>First instant after the range (exclusive).</summary>
    public DateTimeOffset To { get; }

    /// <summary>Whether <paramref name="timestamp"/> falls inside the range, that is <c>From &lt;= timestamp &lt; To</c>.</summary>
    /// <param name="timestamp">The instant to test; compared as an absolute point in time, whatever its offset.</param>
    /// <returns><see langword="true"/> when the timestamp is inside the range.</returns>
    public bool Contains(DateTimeOffset timestamp) => timestamp >= From && timestamp < To;
}

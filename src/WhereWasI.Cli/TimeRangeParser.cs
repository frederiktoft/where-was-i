using System.Globalization;

namespace WhereWasI.Cli;

/// <summary>
/// Parses <c>--since</c>/<c>--until</c> values and computes the default range boundaries.
/// Durations (<c>12h</c>, <c>7d</c>, <c>2w</c>) count back from now; calendar values
/// (<c>today</c>, <c>yesterday</c>, <c>yyyy-MM-dd</c>) are whole local days.
/// </summary>
/// <remarks>
/// The resulting range is half-open, matching <see cref="WhereWasI.Domain.DateRange"/>: <c>From</c> is
/// inclusive and <c>To</c> is exclusive. That is why a day given to <c>--until</c> resolves to the start of
/// the following day, and why an open-ended range ends at the start of tomorrow rather than at "now".
/// </remarks>
internal static class TimeRangeParser
{
    /// <summary>Example values, used in option descriptions and validation error messages.</summary>
    public const string Help = "e.g. 12h, 7d, 2w, today, yesterday or 2026-12-01";

    /// <summary>
    /// Parses a <c>--since</c> value into the inclusive start of the range: a duration means that long
    /// before <paramref name="now"/>; a day means the start (local midnight) of that day.
    /// </summary>
    /// <param name="value">Duration (<c>12h</c>, <c>7d</c>, <c>2w</c>), <c>today</c>, <c>yesterday</c> or <c>yyyy-MM-dd</c>; case-insensitive, surrounding whitespace ignored.</param>
    /// <param name="now">The current time; durations count back from it and <c>today</c> is its local day.</param>
    /// <param name="timeZone">Time zone that defines local days.</param>
    /// <param name="since">The parsed start, or <see langword="default"/> when parsing fails.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> was recognised.</returns>
    public static bool TryParseSince(string value, DateTimeOffset now, TimeZoneInfo timeZone, out DateTimeOffset since)
    {
        if (TryParseDay(value, now, timeZone, out var day))
        {
            since = StartOfDay(day, timeZone);
            return true;
        }

        return TryParseDurationAgo(value, now, out since);
    }

    /// <summary>
    /// Parses an <c>--until</c> value into the exclusive end of the range: a duration means that long
    /// before <paramref name="now"/>; a day is included, so the result is the start of the following day.
    /// </summary>
    /// <param name="value">Same formats as <see cref="TryParseSince"/>.</param>
    /// <param name="now">The current time; durations count back from it and <c>today</c> is its local day.</param>
    /// <param name="timeZone">Time zone that defines local days.</param>
    /// <param name="until">The parsed end, or <see langword="default"/> when parsing fails.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> was recognised.</returns>
    public static bool TryParseUntil(string value, DateTimeOffset now, TimeZoneInfo timeZone, out DateTimeOffset until)
    {
        if (TryParseDay(value, now, timeZone, out var day))
        {
            until = StartOfDay(day.AddDays(1), timeZone);
            return true;
        }

        return TryParseDurationAgo(value, now, out until);
    }

    /// <summary>
    /// Start of the last <paramref name="days"/> whole local days, today included (same as the desktop app).
    /// Used as the default <c>--since</c>.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <param name="timeZone">Time zone that defines local days.</param>
    /// <param name="days">Number of days; values below 1 are treated as 1 (today only).</param>
    public static DateTimeOffset StartOfRecentDays(DateTimeOffset now, TimeZoneInfo timeZone, int days) =>
        StartOfDay(Today(now, timeZone).AddDays(1 - Math.Max(1, days)), timeZone);

    /// <summary>
    /// Start (local midnight) of the day after <paramref name="now"/>: the exclusive end of an open-ended
    /// range, so the whole of today is included.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <param name="timeZone">Time zone that defines local days.</param>
    public static DateTimeOffset StartOfTomorrow(DateTimeOffset now, TimeZoneInfo timeZone) =>
        StartOfDay(Today(now, timeZone).AddDays(1), timeZone);

    /// <summary>Recognises the calendar forms <c>today</c>, <c>yesterday</c> and <c>yyyy-MM-dd</c>.</summary>
    /// <param name="value">The raw option value.</param>
    /// <param name="now">The current time, used to resolve <c>today</c> and <c>yesterday</c>.</param>
    /// <param name="timeZone">Time zone that defines local days.</param>
    /// <param name="day">The local day, when recognised.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is a calendar value.</returns>
    private static bool TryParseDay(string value, DateTimeOffset now, TimeZoneInfo timeZone, out DateOnly day)
    {
        var text = value.Trim();
        if (text.Equals("today", StringComparison.OrdinalIgnoreCase))
        {
            day = Today(now, timeZone);
            return true;
        }

        if (text.Equals("yesterday", StringComparison.OrdinalIgnoreCase))
        {
            day = Today(now, timeZone).AddDays(-1);
            return true;
        }

        return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
    }

    /// <summary>
    /// Recognises a duration: a positive integer (1 to 100,000) followed by <c>h</c> (hours),
    /// <c>d</c> (days) or <c>w</c> (weeks), and returns that long before <paramref name="now"/>.
    /// </summary>
    /// <param name="value">The raw option value, e.g. <c>12h</c>.</param>
    /// <param name="now">The time to count back from.</param>
    /// <param name="result">The resulting point in time, or <see langword="default"/> when not a duration.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is a valid duration.</returns>
    private static bool TryParseDurationAgo(string value, DateTimeOffset now, out DateTimeOffset result)
    {
        result = default;
        var text = value.Trim();
        if (text.Length < 2
            || !int.TryParse(text.AsSpan(0, text.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            || amount is < 1 or > 100_000)
        {
            return false;
        }

        double? hours = char.ToLowerInvariant(text[^1]) switch
        {
            'h' => amount,
            'd' => amount * 24.0,
            'w' => amount * 24.0 * 7,
            _ => null,
        };

        if (hours is null)
        {
            return false;
        }

        result = now.AddHours(-hours.Value);
        return true;
    }

    /// <summary>The local calendar day of <paramref name="now"/> in <paramref name="timeZone"/>.</summary>
    private static DateOnly Today(DateTimeOffset now, TimeZoneInfo timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime);

    /// <summary>Local midnight at the start of <paramref name="day"/>, with the UTC offset in effect at that moment.</summary>
    private static DateTimeOffset StartOfDay(DateOnly day, TimeZoneInfo timeZone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, timeZone.GetUtcOffset(local));
    }
}

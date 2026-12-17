using System.Globalization;

namespace WhereWasI.Cli;

/// <summary>
/// Parses --since/--until values: durations (12h, 7d, 2w) count back from now;
/// calendar values (today, yesterday, yyyy-MM-dd) are local days.
/// </summary>
internal static class TimeRangeParser
{
    public const string Help = "e.g. 12h, 7d, 2w, today, yesterday or 2026-12-01";

    /// <summary>Durations mean that long ago; days mean the start of that day.</summary>
    public static bool TryParseSince(string value, DateTimeOffset now, TimeZoneInfo timeZone, out DateTimeOffset since)
    {
        if (TryParseDay(value, now, timeZone, out var day))
        {
            since = StartOfDay(day, timeZone);
            return true;
        }

        return TryParseDurationAgo(value, now, out since);
    }

    /// <summary>Durations mean that long ago; days are inclusive, so the result is the start of the following day.</summary>
    public static bool TryParseUntil(string value, DateTimeOffset now, TimeZoneInfo timeZone, out DateTimeOffset until)
    {
        if (TryParseDay(value, now, timeZone, out var day))
        {
            until = StartOfDay(day.AddDays(1), timeZone);
            return true;
        }

        return TryParseDurationAgo(value, now, out until);
    }

    /// <summary>Start of the last <paramref name="days"/> whole local days, today included (same as the desktop app).</summary>
    public static DateTimeOffset StartOfRecentDays(DateTimeOffset now, TimeZoneInfo timeZone, int days) =>
        StartOfDay(Today(now, timeZone).AddDays(1 - Math.Max(1, days)), timeZone);

    public static DateTimeOffset StartOfTomorrow(DateTimeOffset now, TimeZoneInfo timeZone) =>
        StartOfDay(Today(now, timeZone).AddDays(1), timeZone);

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

    private static DateOnly Today(DateTimeOffset now, TimeZoneInfo timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime);

    private static DateTimeOffset StartOfDay(DateOnly day, TimeZoneInfo timeZone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, timeZone.GetUtcOffset(local));
    }
}

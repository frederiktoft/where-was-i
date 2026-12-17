namespace WhereWasI.Presentation.Common;

/// <summary>
/// Calendar-day helpers based on a <see cref="TimeProvider"/>, so date ranges and "Today" headers
/// follow the injected clock and time zone (and are testable).
/// </summary>
internal static class LocalTime
{
    /// <summary>Gets the current date in the time provider's local time zone.</summary>
    public static DateOnly Today(TimeProvider timeProvider) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeProvider.LocalTimeZone).DateTime);

    /// <summary>Gets local midnight of <paramref name="date"/> in <paramref name="timeZone"/>, with that moment's UTC offset.</summary>
    public static DateTimeOffset StartOfDay(DateOnly date, TimeZoneInfo timeZone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, timeZone.GetUtcOffset(local));
    }
}

using System.Globalization;
using WhereWasI.Domain;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation;

public enum RangePreset
{
    Today,
    Yesterday,
    RecentDays,
    Last30Days,
    Custom,
}

public sealed record RangePresetOption(RangePreset Preset, string Label);

public static class RangePresets
{
    /// <summary>"Last 30 days" is left out when the default range is already 30 days.</summary>
    public static IReadOnlyList<RangePresetOption> Options(int defaultDays) =>
    [
        new(RangePreset.Today, "Today"),
        new(RangePreset.Yesterday, "Yesterday"),
        new(RangePreset.RecentDays, string.Create(CultureInfo.InvariantCulture, $"Last {defaultDays} days")),
        .. defaultDays == 30 ? Array.Empty<RangePresetOption>() : [new(RangePreset.Last30Days, "Last 30 days")],
        new(RangePreset.Custom, "Custom"),
    ];

    /// <summary>
    /// Whole local days. Ranges that include today end at the start of tomorrow, so changes made
    /// while (or just after) scanning are still inside the range.
    /// </summary>
    public static DateRange Compute(
        RangePreset preset,
        DateOnly today,
        int defaultDays,
        DateOnly customFrom,
        DateOnly customTo,
        TimeZoneInfo timeZone)
    {
        var (first, last) = preset switch
        {
            RangePreset.Today => (today, today),
            RangePreset.Yesterday => (today.AddDays(-1), today.AddDays(-1)),
            RangePreset.RecentDays => (today.AddDays(1 - Math.Max(1, defaultDays)), today),
            RangePreset.Last30Days => (today.AddDays(-29), today),
            RangePreset.Custom => customFrom <= customTo ? (customFrom, customTo) : (customTo, customFrom),
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, null),
        };

        return new DateRange(LocalTime.StartOfDay(first, timeZone), LocalTime.StartOfDay(last.AddDays(1), timeZone));
    }
}

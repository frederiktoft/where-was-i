using System.Globalization;
using WhereWasI.Domain;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation;

/// <summary>The date ranges the user can pick in the toolbar.</summary>
public enum RangePreset
{
    /// <summary>The current local day.</summary>
    Today,

    /// <summary>The previous local day.</summary>
    Yesterday,

    /// <summary>The last <see cref="WhereWasI.Application.Abstractions.AppSettings.DefaultDays"/> days, including today.</summary>
    RecentDays,

    /// <summary>The last 30 days, including today.</summary>
    Last30Days,

    /// <summary>The user's own from/to dates, both inclusive.</summary>
    Custom,
}

/// <summary>An entry of the range drop-down.</summary>
/// <param name="Preset">The value bound to the selection.</param>
/// <param name="Label">The text shown in the drop-down.</param>
public sealed record RangePresetOption(RangePreset Preset, string Label);

/// <summary>Builds the range drop-down entries and turns a preset into a concrete <see cref="DateRange"/>.</summary>
public static class RangePresets
{
    /// <summary>
    /// The drop-down entries for the given default range. "Last 30 days" is left out when the default
    /// range is already 30 days.
    /// </summary>
    /// <param name="defaultDays">The configured default number of days, used in the "Last N days" label.</param>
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
    /// <param name="preset">The selected preset.</param>
    /// <param name="today">The current local date.</param>
    /// <param name="defaultDays">Length of <see cref="RangePreset.RecentDays"/>; values below 1 are treated as 1.</param>
    /// <param name="customFrom">First day of a custom range (only used for <see cref="RangePreset.Custom"/>).</param>
    /// <param name="customTo">Last day of a custom range, inclusive; swapped with <paramref name="customFrom"/> when reversed.</param>
    /// <param name="timeZone">Time zone whose midnights bound the range.</param>
    /// <returns>A range from local midnight of the first day to local midnight after the last day (exclusive end).</returns>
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

using WhereWasI.Domain;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation.Tests;

/// <summary>Tests of <see cref="RangePresets"/> (range computation and drop-down entries) and <see cref="RelativeTime"/>.</summary>
public sealed class RangePresetsTests
{
    /// <summary>The fixed "today" all ranges are computed from.</summary>
    private static readonly DateOnly Today = new(2026, 12, 17);

    /// <summary>
    /// Days are in December 2026 with a default of 7 days; a non-positive <paramref name="fromDay"/> marks
    /// the Last30Days case, whose start (18 November) falls in the previous month.
    /// </summary>
    [Theory]
    [InlineData(RangePreset.Today, 17, 18)]
    [InlineData(RangePreset.Yesterday, 16, 17)]
    [InlineData(RangePreset.RecentDays, 11, 18)]
    [InlineData(RangePreset.Last30Days, -12, 18)]
    public void Presets_cover_whole_local_days_and_end_at_the_start_of_tomorrow(RangePreset preset, int fromDay, int toDay)
    {
        var range = RangePresets.Compute(preset, Today, 7, Today, Today, TestData.Zone);

        var expectedFrom = fromDay > 0 ? TestData.Local(fromDay, 0) : new DateTimeOffset(2026, 11, 18, 0, 0, 0, TimeSpan.FromHours(1));
        Assert.Equal(new DateRange(expectedFrom, TestData.Local(toDay, 0)), range);
    }

    [Fact]
    public void Custom_range_includes_the_whole_end_day_and_accepts_reversed_dates()
    {
        var range = RangePresets.Compute(RangePreset.Custom, Today, 7, new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 5), TestData.Zone);

        Assert.Equal(new DateRange(TestData.Local(5, 0), TestData.Local(11, 0)), range);
    }

    [Fact]
    public void Recent_days_label_follows_the_default_days_setting()
    {
        Assert.Contains(RangePresets.Options(14), o => o.Preset == RangePreset.RecentDays && o.Label == "Last 14 days");
    }

    [Fact]
    public void Last_30_days_is_not_listed_twice_when_it_is_the_default()
    {
        Assert.Single(RangePresets.Options(30), o => o.Label == "Last 30 days");
        Assert.Contains(RangePresets.Options(7), o => o.Preset == RangePreset.Last30Days);
    }

    [Theory]
    [InlineData(30, "just now")]
    [InlineData(5 * 60, "5m ago")]
    [InlineData(3 * 3600, "3h ago")]
    [InlineData(2 * 86400 + 60, "2d ago")]
    public void Relative_time_is_compact(int secondsAgo, string expected)
    {
        var now = TestData.Local(17, 12);

        Assert.Equal(expected, RelativeTime.Format(now.AddSeconds(-secondsAgo), now));
    }
}

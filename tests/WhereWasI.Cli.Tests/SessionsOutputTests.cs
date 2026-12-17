using WhereWasI.Application.Insights;
using WhereWasI.Application.Scanning;
using WhereWasI.Cli.Output;
using static WhereWasI.Cli.Tests.TestData;

namespace WhereWasI.Cli.Tests;

/// <summary>Tests for the <c>sessions</c> output: <see cref="SessionsJson"/> and <see cref="SessionsTextRenderer"/>.</summary>
public sealed class SessionsOutputTests
{
    /// <summary>The usual 30-minute session gap.</summary>
    private static readonly TimeSpan Gap = TimeSpan.FromMinutes(30);

    /// <summary>
    /// One day with two sessions: 09:00–09:20 UTC in <c>a</c> and <c>b</c> (35 minutes with the lead-in), and
    /// 13:00–13:00:30 in <c>a</c> only (15.5 minutes, to check rounding).
    /// </summary>
    private static readonly ScanResult TwoSessions = Scan(
        Snapshot(Repo("a"), commits: [Commit("c1", Nine), Commit("c2", Nine.AddMinutes(20)), Commit("c3", Nine.AddHours(4)), Commit("c4", Nine.AddHours(4).AddSeconds(30))]),
        Snapshot(Repo("b"), commits: [Commit("c5", Nine.AddMinutes(10))]));

    /// <summary>The estimate of <see cref="TwoSessions"/> with the default lead-in.</summary>
    private static IReadOnlyList<WorkDay> Estimate() => WorkSessionEstimator.Estimate(TimelineOf(TwoSessions), TwoSessions.Identity, Gap);

    [Fact]
    public void Json_has_rounded_minutes_local_times_and_explains_the_estimate()
    {
        var document = SessionsJson.Map(Estimate(), Week, TwoSessions, Gap, WorkSessionEstimator.DefaultLeadIn, "x", PlusOne);

        Assert.Equal(new EstimateMethodDto(30, 15, SessionsJson.MethodDescription), document.Method);
        Assert.StartsWith("Estimates, not measurements", document.Method.Description, StringComparison.Ordinal);
        Assert.Equal("x", document.Repository);
        Assert.Equal(51, document.EstimatedMinutes);
        Assert.Equal(new RangeDto(Week.From, Week.To), document.Range);

        var day = Assert.Single(document.Days);
        Assert.Equal(new DateOnly(2026, 12, 16), day.Date);
        Assert.Equal("Wednesday", day.DayOfWeek);
        Assert.Equal(51, day.EstimatedMinutes);

        Assert.Equal(2, day.Sessions.Count);
        var first = day.Sessions[0];
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.FromHours(1)), first.Start);
        Assert.Equal(TimeSpan.FromHours(1), first.Start.Offset);
        Assert.Equal(Nine.AddMinutes(20), first.End);
        Assert.Equal(35, first.EstimatedMinutes);
        Assert.Equal(3, first.EventCount);
        Assert.Equal(["a", "b"], first.Repositories);
        Assert.Equal(16, day.Sessions[1].EstimatedMinutes);

        Assert.Equal(
            [new RepositoryTimeDto("a", @"C:\src\a", 51, 2, 4), new RepositoryTimeDto("b", @"C:\src\b", 15, 1, 1)],
            day.Repositories);
    }

    [Fact]
    public void Text_shows_day_total_sessions_and_repositories_marked_as_estimates()
    {
        var output = Render(console =>
            SessionsTextRenderer.Render(console, Estimate(), Week, TwoSessions, Gap, WorkSessionEstimator.DefaultLeadIn, PlusOne));

        Assert.Contains("estimated time: pauses up to 30 min continue a session, +15 min before each session", output, StringComparison.Ordinal);
        Assert.Contains("Wednesday 16 Dec 2026  ~51m", output, StringComparison.Ordinal);
        Assert.Contains("10:00–10:20  ~35m      a, b", output, StringComparison.Ordinal);
        Assert.Contains("14:00–14:00  ~16m      a", output, StringComparison.Ordinal);
        Assert.Contains("a  ~51m      2 sessions", output, StringComparison.Ordinal);
        Assert.Contains("b  ~15m      1 session", output, StringComparison.Ordinal);
        Assert.Contains("Total ~51m over 1 day (estimated)", output, StringComparison.Ordinal);
        Assert.Contains("not measurements", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Text_says_so_when_there_is_nothing_to_estimate()
    {
        var output = Render(console => SessionsTextRenderer.Render(console, [], Week, Scan(), Gap, WorkSessionEstimator.DefaultLeadIn, PlusOne));

        Assert.Contains("No activity of yours to estimate in this period.", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Total", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "~0m")]
    [InlineData(45, "~45m")]
    [InlineData(65, "~1h 05m")]
    [InlineData(600, "~10h 00m")]
    public void Durations_are_whole_minutes_with_an_estimate_mark(int minutes, string expected)
    {
        Assert.Equal(expected, SessionsTextRenderer.Duration(TimeSpan.FromMinutes(minutes)));
    }
}

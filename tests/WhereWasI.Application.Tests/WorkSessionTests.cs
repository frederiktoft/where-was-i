using WhereWasI.Application.Insights;
using WhereWasI.Domain;
using static WhereWasI.Application.Tests.TestData;

namespace WhereWasI.Application.Tests;

/// <summary>
/// Tests for <see cref="WorkSessionEstimator"/>: the session gap limit, the lead-in, which events count, several
/// repositories and several days.
/// </summary>
public sealed class WorkSessionTests
{
    /// <summary>09:00 UTC on the day before the scan; events in these tests are placed relative to it.</summary>
    private static readonly DateTimeOffset Nine = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The usual 30-minute session gap.</summary>
    private static readonly TimeSpan Gap = TimeSpan.FromMinutes(30);

    /// <summary>The identity of <see cref="TestData.Me"/>.</summary>
    private static readonly AuthorIdentity Mine = new([Me]);

    [Fact]
    public void Events_exactly_the_gap_apart_form_one_session_with_the_lead_in()
    {
        var a = Repo("a");
        var timeline = TimelineOf(CommitAt(a, Nine), CommitAt(a, Nine.AddMinutes(30)));

        var day = Assert.Single(WorkSessionEstimator.Estimate(timeline, Mine, Gap));

        var session = Assert.Single(day.Sessions);
        Assert.Equal(Nine, session.Start);
        Assert.Equal(Nine.AddMinutes(30), session.End);
        Assert.Equal(TimeSpan.FromMinutes(45), session.EstimatedDuration);
        Assert.Equal(2, session.EventCount);
        Assert.Equal(TimeSpan.FromMinutes(45), day.EstimatedDuration);
    }

    [Fact]
    public void Events_just_over_the_gap_apart_start_a_new_session()
    {
        var a = Repo("a");
        var timeline = TimelineOf(CommitAt(a, Nine), CommitAt(a, Nine.AddMinutes(30).AddSeconds(1)));

        var day = Assert.Single(WorkSessionEstimator.Estimate(timeline, Mine, Gap));

        Assert.Equal([Nine, Nine.AddMinutes(30).AddSeconds(1)], day.Sessions.Select(s => s.Start));
        Assert.All(day.Sessions, s => Assert.Equal(WorkSessionEstimator.DefaultLeadIn, s.EstimatedDuration));
        Assert.Equal(TimeSpan.FromMinutes(30), day.EstimatedDuration);
        Assert.Equal(2, Assert.Single(day.Repositories).SessionCount);
    }

    [Fact]
    public void Lead_in_can_be_changed_or_turned_off()
    {
        var a = Repo("a");
        var timeline = TimelineOf(CommitAt(a, Nine), CommitAt(a, Nine.AddMinutes(20)));

        Assert.Equal(TimeSpan.FromMinutes(25), WorkSessionEstimator.Estimate(timeline, Mine, Gap, TimeSpan.FromMinutes(5)).Single().EstimatedDuration);
        Assert.Equal(TimeSpan.FromMinutes(20), WorkSessionEstimator.Estimate(timeline, Mine, Gap, TimeSpan.Zero).Single().EstimatedDuration);
    }

    [Fact]
    public void Commits_by_other_authors_do_not_count()
    {
        var a = Repo("a");
        var timeline = TimelineOf(
            CommitAt(a, Nine),
            CommitAt(a, Nine.AddMinutes(20), Colleague),
            CommitAt(a, Nine.AddDays(-1), Colleague));

        var day = Assert.Single(WorkSessionEstimator.Estimate(timeline, Mine, Gap));

        Assert.Equal(new DateOnly(2026, 12, 16), day.Date);
        var session = Assert.Single(day.Sessions);
        Assert.Equal(1, session.EventCount);
        Assert.Equal(WorkSessionEstimator.DefaultLeadIn, session.EstimatedDuration);
    }

    [Fact]
    public void Approximate_changes_are_skipped_while_exact_changes_stashes_and_reflog_entries_count()
    {
        var a = Repo("a");
        var timeline = TimelineOf(
            new WorkingChangeEvent(a, Entry("gone.txt", WorkingTreeArea.Unstaged, null, FileChangeKind.Deleted), Nine.AddHours(-2), TimestampIsApproximate: true),
            new WorkingChangeEvent(a, Entry("a.txt", WorkingTreeArea.Unstaged, Nine), Nine, TimestampIsApproximate: false),
            new StashEvent(a, new Stash(0, "WIP on main: x", Nine.AddMinutes(10), "main")),
            new ReflogEvent(a, new ReflogEntry("abc", Nine.AddMinutes(20), ReflogAction.Checkout, "checkout: moving from main to dev")));

        var session = Assert.Single(Assert.Single(WorkSessionEstimator.Estimate(timeline, Mine, Gap)).Sessions);

        Assert.Equal(3, session.EventCount);
        Assert.Equal(Nine, session.Start);
        Assert.Equal(TimeSpan.FromMinutes(35), session.EstimatedDuration);
    }

    [Fact]
    public void Interleaved_repositories_share_a_session_but_get_their_own_time()
    {
        var a = Repo("a");
        var b = Repo("b");
        var timeline = TimelineOf(CommitAt(a, Nine), CommitAt(b, Nine.AddMinutes(10)), CommitAt(a, Nine.AddMinutes(20)));

        var day = Assert.Single(WorkSessionEstimator.Estimate(timeline, Mine, Gap));

        var session = Assert.Single(day.Sessions);
        Assert.Equal(["a", "b"], session.Repositories.Select(r => r.Name));
        Assert.Equal(3, session.EventCount);
        Assert.Equal(TimeSpan.FromMinutes(35), day.EstimatedDuration);

        Assert.Equal(["a", "b"], day.Repositories.Select(r => r.Repository.Name));
        Assert.Equal([TimeSpan.FromMinutes(35), TimeSpan.FromMinutes(15)], day.Repositories.Select(r => r.EstimatedDuration));
        Assert.Equal([2, 1], day.Repositories.Select(r => r.EventCount));
        Assert.True(day.Repositories.Sum(r => r.EstimatedDuration.Ticks) > day.EstimatedDuration.Ticks);
    }

    [Fact]
    public void Repository_time_is_computed_from_its_own_events_alone()
    {
        var a = Repo("a");
        var b = Repo("b");
        // b's events bridge a's 50-minute pause in the day's sessions, but not in a's own.
        var timeline = TimelineOf(
            CommitAt(a, Nine),
            CommitAt(b, Nine.AddMinutes(25)),
            CommitAt(a, Nine.AddMinutes(50)));

        var day = Assert.Single(WorkSessionEstimator.Estimate(timeline, Mine, Gap));

        Assert.Single(day.Sessions);
        var timeA = day.Repositories.Single(r => r.Repository == a);
        Assert.Equal(2, timeA.SessionCount);
        Assert.Equal(TimeSpan.FromMinutes(30), timeA.EstimatedDuration);
    }

    [Fact]
    public void Days_follow_the_timeline_and_sessions_are_earliest_first()
    {
        var a = Repo("a");
        var b = Repo("b");
        var timeline = TimelineOf(
            CommitAt(a, Nine.AddDays(-1)),
            CommitAt(a, Nine),
            CommitAt(b, Nine.AddHours(5)));

        var days = WorkSessionEstimator.Estimate(timeline, Mine, Gap);

        Assert.Equal([new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 15)], days.Select(d => d.Date));
        Assert.Equal([Nine, Nine.AddHours(5)], days[0].Sessions.Select(s => s.Start));
        Assert.Equal(["b"], days[0].Sessions[1].Repositories.Select(r => r.Name));
        Assert.Equal(TimeSpan.FromMinutes(30), days[0].EstimatedDuration);
    }

    [Fact]
    public void Empty_timeline_gives_no_days()
    {
        Assert.Empty(WorkSessionEstimator.Estimate(TimelineOf(), Mine, Gap));
    }

    [Fact]
    public void Negative_gap_or_lead_in_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WorkSessionEstimator.Estimate(TimelineOf(), Mine, TimeSpan.FromMinutes(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => WorkSessionEstimator.Estimate(TimelineOf(), Mine, Gap, TimeSpan.FromMinutes(-1)));
    }

    /// <summary>A commit event in <paramref name="repo"/> authored at <paramref name="at"/>.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="at">The author date.</param>
    /// <param name="email">The author's e-mail; the user's by default.</param>
    /// <param name="subject">The commit subject.</param>
    /// <param name="branch">The branch the commit was reached from.</param>
    /// <returns>The event.</returns>
    internal static CommitEvent CommitAt(RepositoryInfo repo, DateTimeOffset at, string email = Me, string subject = "Change", string? branch = "main") =>
        new(repo, Commit(Guid.NewGuid().ToString("N"), at, email, subject, branch), IsPushed: false);

    /// <summary>
    /// A timeline of exactly <paramref name="events"/>, grouped by UTC day the way <see cref="Timelines.TimelineBuilder"/>
    /// groups them, without depending on which events the builder emits.
    /// </summary>
    /// <param name="events">The events, in any order.</param>
    /// <returns>Days newest first, repositories by latest event, events newest first.</returns>
    internal static Timeline TimelineOf(params ActivityEvent[] events) =>
        new(
            Week,
            events
                .GroupBy(e => DateOnly.FromDateTime(e.Timestamp.UtcDateTime))
                .OrderByDescending(day => day.Key)
                .Select(day => new TimelineDay(
                    day.Key,
                    day.GroupBy(e => e.Repository)
                        .Select(repo => new RepositoryActivity(repo.Key, repo.OrderByDescending(e => e.Timestamp).ToList()))
                        .OrderByDescending(repo => repo.Events[0].Timestamp)
                        .ToList()))
                .ToList());
}

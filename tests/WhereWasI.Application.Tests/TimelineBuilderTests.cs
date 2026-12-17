using WhereWasI.Application.Timelines;
using WhereWasI.Domain;
using static WhereWasI.Application.Tests.TestData;

namespace WhereWasI.Application.Tests;

/// <summary>Tests for <see cref="TimelineBuilder"/>: grouping and ordering, time zones, filters, range limits and pushed/approximate flags.</summary>
public sealed class TimelineBuilderTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    [Fact]
    public void Groups_by_day_newest_first_then_by_repository_by_latest_event()
    {
        var a = Repo("a");
        var b = Repo("b");
        var scan = Scan(
            Snapshot(a, commits: [Commit("1", ScannedAt.AddDays(-1)), Commit("2", ScannedAt.AddHours(-2))]),
            Snapshot(b, commits: [Commit("3", ScannedAt.AddHours(-1))]));

        var timeline = TimelineBuilder.Build(scan, new TimelineQuery(), Utc);

        Assert.Equal([new DateOnly(2026, 12, 17), new DateOnly(2026, 12, 16)], timeline.Days.Select(d => d.Date));
        Assert.Equal(["b", "a"], timeline.Days[0].Repositories.Select(r => r.Repository.Name));
        Assert.Equal("1", Assert.IsType<CommitEvent>(Assert.Single(timeline.Days[1].Repositories.Single().Events)).Commit.Sha);
    }

    [Fact]
    public void Uses_the_given_time_zone_for_day_boundaries()
    {
        var scan = Scan(Snapshot(Repo("a"), commits: [Commit("1", new DateTimeOffset(2026, 12, 16, 23, 30, 0, TimeSpan.Zero))]));
        var plusTwo = TimeZoneInfo.CreateCustomTimeZone("plus2", TimeSpan.FromHours(2), "plus2", "plus2");

        var timeline = TimelineBuilder.Build(scan, new TimelineQuery(), plusTwo);

        Assert.Equal(new DateOnly(2026, 12, 17), Assert.Single(timeline.Days).Date);
    }

    [Fact]
    public void Only_mine_excludes_other_authors_unless_disabled()
    {
        var scan = Scan(Snapshot(Repo("a"), commits: [Commit("1", ScannedAt.AddHours(-1)), Commit("2", ScannedAt.AddHours(-2), Colleague)]));

        Assert.Equal(1, CountEvents(TimelineBuilder.Build(scan, new TimelineQuery(OnlyMine: true), Utc)));
        Assert.Equal(2, CountEvents(TimelineBuilder.Build(scan, new TimelineQuery(OnlyMine: false), Utc)));
    }

    [Fact]
    public void Excludes_events_outside_the_range()
    {
        var scan = Scan(Snapshot(
            Repo("a"),
            commits: [Commit("old", ScannedAt.AddDays(-30))],
            entries: [Entry("old.txt", WorkingTreeArea.Unstaged, ScannedAt.AddDays(-30)), Entry("new.txt", WorkingTreeArea.Unstaged, ScannedAt.AddMinutes(-5))]));

        var timeline = TimelineBuilder.Build(scan, new TimelineQuery(), Utc);

        var only = Assert.IsType<WorkingChangeEvent>(Assert.Single(timeline.Days.Single().Repositories.Single().Events));
        Assert.Equal("new.txt", only.Entry.Path);
    }

    [Fact]
    public void Marks_commits_pushed_only_when_remotes_exist_and_commit_is_not_unpushed()
    {
        var pushed = Commit("p", ScannedAt.AddHours(-3));
        var notPushed = Commit("u", ScannedAt.AddHours(-2));
        var withRemote = Snapshot(Repo("a"), commits: [pushed, notPushed], unpushed: [notPushed]);
        var withoutRemote = Snapshot(Repo("b"), commits: [Commit("x", ScannedAt.AddHours(-1))], remotes: []);

        var events = TimelineBuilder.Build(Scan(withRemote, withoutRemote), new TimelineQuery(), Utc)
            .Days.SelectMany(d => d.Repositories).SelectMany(r => r.Events).Cast<CommitEvent>()
            .ToDictionary(e => e.Commit.Sha, e => e.IsPushed);

        Assert.True(events["p"]);
        Assert.False(events["u"]);
        Assert.False(events["x"]);
    }

    [Fact]
    public void Unknown_file_time_falls_back_to_scan_time_and_is_flagged()
    {
        var scan = Scan(Snapshot(Repo("a"), entries: [Entry("gone.txt", WorkingTreeArea.Unstaged, null, FileChangeKind.Deleted)]));

        var change = Assert.IsType<WorkingChangeEvent>(TimelineBuilder.Build(scan, new TimelineQuery(), Utc).Days.Single().Repositories.Single().Events.Single());

        Assert.Equal(ScannedAt, change.Timestamp);
        Assert.True(change.TimestampIsApproximate);
    }

    [Fact]
    public void Deleted_files_are_flagged_approximate()
    {
        var scan = Scan(Snapshot(Repo("a"), entries: [Entry("gone.txt", WorkingTreeArea.Staged, ScannedAt.AddDays(-2), FileChangeKind.Deleted)]));

        var change = Assert.IsType<WorkingChangeEvent>(TimelineBuilder.Build(scan, new TimelineQuery(), Utc).Days.Single().Repositories.Single().Events.Single());

        Assert.Equal(ScannedAt.AddDays(-2), change.Timestamp);
        Assert.True(change.TimestampIsApproximate);
    }

    [Fact]
    public void Filters_by_kind_repository_and_search_text()
    {
        var scan = Scan(
            Snapshot(
                Repo("tools/alpha"),
                commits: [Commit("aaa111", ScannedAt.AddHours(-1), subject: "Fix login bug")],
                entries: [Entry("README.md", WorkingTreeArea.Untracked, ScannedAt.AddHours(-2), FileChangeKind.Untracked)],
                stashes: [new Stash(0, "WIP on main: experiment", ScannedAt.AddHours(-3), "main")]),
            Snapshot(Repo("beta"), commits: [Commit("bbb222", ScannedAt.AddHours(-1), subject: "Login page")]));

        Assert.Equal(1, CountEvents(TimelineBuilder.Build(scan, new TimelineQuery(Kinds: new HashSet<ActivityKind> { ActivityKind.Stash }), Utc)));
        Assert.Equal(3, CountEvents(TimelineBuilder.Build(scan, new TimelineQuery(RepositoryFilter: "ALPHA"), Utc)));
        Assert.Equal(2, CountEvents(TimelineBuilder.Build(scan, new TimelineQuery(SearchText: "login"), Utc)));
        Assert.Equal(1, CountEvents(TimelineBuilder.Build(scan, new TimelineQuery(SearchText: "bbb2"), Utc)));
        Assert.Equal(1, CountEvents(TimelineBuilder.Build(scan, new TimelineQuery(SearchText: "readme"), Utc)));
        Assert.Equal(1, CountEvents(TimelineBuilder.Build(scan, new TimelineQuery(SearchText: "experiment"), Utc)));
    }

    /// <summary>Total number of events across all days and repositories.</summary>
    private static int CountEvents(Timeline timeline) =>
        timeline.Days.SelectMany(d => d.Repositories).Sum(r => r.Events.Count);
}

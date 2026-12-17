using Spectre.Console;
using WhereWasI.Application.Timelines;
using WhereWasI.Cli.Commands;
using WhereWasI.Cli.Output;
using WhereWasI.Domain;
using static WhereWasI.Cli.Tests.TestData;

namespace WhereWasI.Cli.Tests;

/// <summary>
/// Tests for the <c>timeline</c> output: reflog events in <see cref="TimelineJson"/> and
/// <see cref="TimelineTextRenderer"/>, the <c>reflog</c> kind and the echoed filters.
/// </summary>
public sealed class TimelineOutputTests
{
    [Fact]
    public void Json_maps_reflog_events_with_local_time_and_camel_case_action()
    {
        var scan = Scan(Snapshot(Repo("a"), reflog: [Reflog("1234567890abcdef", Nine, ReflogAction.CherryPick, "cherry-pick: Port fix")]));
        var query = new TimelineQuery();

        var document = TimelineJson.Map(TimelineOf(scan, query), scan, query, null, PlusOne);

        var reflog = Assert.IsType<ReflogEventDto>(Assert.Single(Assert.Single(Assert.Single(document.Days).Repositories).Events));
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.FromHours(1)), reflog.Timestamp);
        Assert.Equal(TimeSpan.FromHours(1), reflog.Timestamp.Offset);
        Assert.Equal(ReflogAction.CherryPick, reflog.Action);
        Assert.Equal("1234567890abcdef", reflog.Sha);
        Assert.Equal("1234567", reflog.ShortSha);
        Assert.Equal("cherry-pick: Port fix", reflog.Message);

        var json = JsonOutput.Serialize(document);
        Assert.Contains("\"type\": \"reflog\"", json, StringComparison.Ordinal);
        Assert.Contains("\"action\": \"cherryPick\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Reflog_kind_filters_and_is_echoed_with_the_ticket()
    {
        var scan = Scan(Snapshot(Repo("a"), commits: [Commit("c1", Nine)], reflog: [Reflog("r1", Nine.AddMinutes(5))]));
        var query = new TimelineQuery(Kinds: new HashSet<ActivityKind> { TimelineCommand.KindNames["REFLOG"] });

        var document = TimelineJson.Map(TimelineOf(scan, query), scan, query, "ABC-1", TimeZoneInfo.Utc);

        Assert.IsType<ReflogEventDto>(Assert.Single(Assert.Single(Assert.Single(document.Days).Repositories).Events));
        Assert.NotNull(document.Filters);
        Assert.Equal(["reflog"], document.Filters.Kinds);
        Assert.Equal("ABC-1", document.Filters.Ticket);
    }

    [Fact]
    public void Json_omits_filters_when_none_are_used()
    {
        var scan = Scan(Snapshot(Repo("a"), commits: [Commit("c1", Nine)]));
        var query = new TimelineQuery();

        Assert.Null(TimelineJson.Map(TimelineOf(scan, query), scan, query, null, TimeZoneInfo.Utc).Filters);
    }

    [Theory]
    [InlineData(ReflogAction.Checkout, "checkout: moving from main to feature/x", "Switched to feature/x")]
    [InlineData(ReflogAction.Checkout, "checkout: moving from main to 1a2b3c4d", "Checked out 1234567 (detached HEAD)")]
    [InlineData(ReflogAction.Checkout, "something unexpected", "Switched to 1234567")]
    [InlineData(ReflogAction.Reset, "reset: moving to HEAD~1", "Reset to HEAD~1 (1234567)")]
    [InlineData(ReflogAction.Reset, "reset: moving to 1a2b3c4d", "Reset to 1234567")]
    [InlineData(ReflogAction.Rebase, "rebase (finish): returning to refs/heads/feature/x", "Rebased feature/x (1234567)")]
    [InlineData(ReflogAction.Rebase, "rebase (finish)", "Rebased, now at 1234567")]
    [InlineData(ReflogAction.Amend, "commit (amend): Fix [login]", "Amended 1234567: Fix [login]")]
    [InlineData(ReflogAction.Merge, "merge feature/x: Fast-forward", "Merged feature/x (1234567)")]
    [InlineData(ReflogAction.Merge, "commit (merge): Merge branch 'x'", "Merged 1234567: Merge branch 'x'")]
    [InlineData(ReflogAction.Pull, "pull: Fast-forward", "Pulled, now at 1234567")]
    [InlineData(ReflogAction.CherryPick, "cherry-pick: Port fix", "Cherry-picked 1234567: Port fix")]
    public void Reflog_entries_are_described_like_the_markdown_export(ReflogAction action, string message, string expected)
    {
        var markup = TimelineTextRenderer.DescribeReflog(Reflog("1234567890", Nine, action, message));

        Assert.Equal(expected, Markup.Remove(markup));
    }

    [Fact]
    public void Text_shows_reflog_events_in_plain_words()
    {
        var scan = Scan(Snapshot(Repo("a"), reflog: [Reflog("1234567890", Nine, ReflogAction.Checkout, "checkout: moving from main to feature/[x]")]));
        var query = new TimelineQuery();
        var timeline = TimelineOf(scan, query);

        var output = Render(console => TimelineTextRenderer.Render(console, timeline, scan, query, PlusOne));

        Assert.Contains("10:00 ↪ Switched to feature/[x]", output, StringComparison.Ordinal);
        Assert.DoesNotContain("ReflogEvent", output, StringComparison.Ordinal);
    }
}

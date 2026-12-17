using WhereWasI.Application.Insights;
using WhereWasI.Domain;
using static WhereWasI.Application.Tests.TestData;
using static WhereWasI.Application.Tests.WorkSessionTests;

namespace WhereWasI.Application.Tests;

/// <summary>
/// Tests for <see cref="TicketExtractor"/> (default and custom patterns, case rules, false positives) and
/// <see cref="TicketGrouper"/> (where IDs are looked for, grouping and ordering).
/// </summary>
public sealed class TicketTests
{
    /// <summary>09:00 UTC on the day before the scan; events in these tests are placed relative to it.</summary>
    private static readonly DateTimeOffset Nine = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("ABC-123: fix login", new[] { "ABC-123" })]
    [InlineData("Fix ABC-1 and XY2-22, see ABC-1", new[] { "ABC-1", "XY2-22" })]
    [InlineData("[PROJ-42] (WEB-7)", new[] { "PROJ-42", "WEB-7" })]
    [InlineData("Merge ABCDEFGHIJ-5", new[] { "ABCDEFGHIJ-5" })]
    public void Default_pattern_finds_upper_case_ids_in_messages(string message, string[] expected)
    {
        Assert.Equal(expected, TicketExtractor.Default.FindInMessage(message));
    }

    [Theory]
    [InlineData("fix abc-123 login")]
    [InlineData("Abc-123")]
    [InlineData("A-1 is too short")]
    [InlineData("ABCDEFGHIJK-1 is too long")]
    [InlineData("ABC-123a")]
    [InlineData("1ABC-2")]
    [InlineData("ABC-")]
    [InlineData("")]
    [InlineData(null)]
    public void Default_pattern_ignores_non_ids_and_lower_case_in_messages(string? message)
    {
        Assert.Empty(TicketExtractor.Default.FindInMessage(message));
    }

    [Theory]
    [InlineData("Convert files to UTF-8")]
    [InlineData("Hash with SHA-256 instead of MD-5")]
    [InlineData("Dates in ISO-8601, see RFC-3339")]
    [InlineData("Patch CVE-2024-12345")]
    [InlineData("Switch to TLS-1 and HTTP-2")]
    public void Default_pattern_skips_well_known_non_ticket_prefixes(string message)
    {
        Assert.Empty(TicketExtractor.Default.FindInMessage(message));
    }

    [Theory]
    [InlineData("feature/abc-123-login", new[] { "ABC-123" })]
    [InlineData("feature/ABC-123_login", new[] { "ABC-123" })]
    [InlineData("Bugfix/Web-7/web-8", new[] { "WEB-7", "WEB-8" })]
    [InlineData("release/release-2", new string[0])]
    [InlineData("hotfix-1", new string[0])]
    [InlineData("phase-4", new string[0])]
    [InlineData("feature/login-2fa", new string[0])]
    [InlineData("feature/node-18.2-upgrade", new string[0])]
    [InlineData("feature/abc-12.", new[] { "ABC-12" })]
    [InlineData("dependabot/nuget/Newtonsoft.Json-13", new string[0])]
    [InlineData("renovate/node-18.x", new string[0])]
    [InlineData(null, new string[0])]
    public void Branches_are_matched_ignoring_case_and_normalized_to_upper_case(string? branch, string[] expected)
    {
        Assert.Equal(expected, TicketExtractor.Default.FindInBranch(branch));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_custom_pattern_gives_the_default_extractor(string? pattern)
    {
        Assert.Same(TicketExtractor.Default, TicketExtractor.Create(pattern));
    }

    [Fact]
    public void Custom_pattern_uses_the_whole_match_and_no_stoplist()
    {
        var hashes = TicketExtractor.Create(@"#\d+");
        Assert.Equal(["#42", "#7"], hashes.FindInMessage("Fixes #42 and #7"));

        var keys = TicketExtractor.Create(@"[A-Z]+-\d+");
        Assert.Equal(["UTF-8"], keys.FindInMessage("Convert to UTF-8"));
        Assert.Empty(keys.FindInMessage("convert to utf-8"));
        Assert.Equal(["ABC-1"], keys.FindInBranch("feature/abc-1"));
    }

    [Fact]
    public void Custom_pattern_is_used_on_bot_branches()
    {
        Assert.Equal(["NODE-18"], TicketExtractor.Create(@"[A-Z]+-\d+").FindInBranch("renovate/node-18.x"));
    }

    [Fact]
    public void Custom_pattern_that_times_out_finds_nothing_instead_of_hanging()
    {
        var catastrophic = TicketExtractor.Create("(a+)+$");

        Assert.Empty(catastrophic.FindInMessage(new string('a', 40) + "!"));
    }

    [Fact]
    public void Custom_pattern_can_ignore_case_in_messages_too()
    {
        Assert.Equal(["ABC-1"], TicketExtractor.Create(@"(?i)\bABC-\d+").FindInMessage("fix abc-1"));
    }

    [Fact]
    public void Invalid_custom_pattern_gives_a_clear_argument_exception()
    {
        var ex = Assert.Throws<ArgumentException>(() => TicketExtractor.Create("[ABC-"));

        Assert.DoesNotContain("(Parameter", ex.Message, StringComparison.Ordinal);
        Assert.Contains("The ticket pattern '[ABC-' is not a valid regular expression", ex.Message, StringComparison.Ordinal);
        Assert.NotNull(ex.InnerException);
    }

    [Fact]
    public void Groups_commits_by_subject_and_branch_and_counts_events_without_ticket()
    {
        var a = Repo("a");
        var timeline = TimelineOf(
            CommitAt(a, Nine, subject: "ABC-1: start"),
            CommitAt(a, Nine.AddMinutes(10), subject: "More work", branch: "feature/abc-1-login"),
            CommitAt(a, Nine.AddMinutes(20), subject: "ABC-2 and ABC-1", branch: "feature/abc-1-login"),
            CommitAt(a, Nine.AddMinutes(30), subject: "Unrelated"));

        var report = TicketGrouper.Group(timeline, Scan(Snapshot(a)), TicketExtractor.Default);

        // Both were last active in the same commit, so the tie is broken by ID.
        Assert.Equal(["ABC-1", "ABC-2"], report.Tickets.Select(t => t.Id));
        var abc1 = report.Tickets[0];
        Assert.Equal(3, abc1.Events.Count);
        Assert.Equal(Nine, abc1.FirstActivity);
        Assert.Equal(Nine.AddMinutes(20), abc1.LastActivity);
        Assert.Equal(Nine.AddMinutes(20), abc1.Events[0].Timestamp);
        Assert.Same(report.Tickets[1].Events.Single(), abc1.Events[0]);
        Assert.Equal(1, report.EventsWithoutTicket);
    }

    [Fact]
    public void Finds_ids_in_stashes_reflog_entries_and_the_current_branch_of_uncommitted_changes()
    {
        var a = Repo("a");
        var b = Repo("b");
        var detached = Repo("detached");
        var timeline = TimelineOf(
            new StashEvent(a, new Stash(0, "On main: WEB-1 experiment", Nine, "main")),
            new StashEvent(a, new Stash(1, "WIP", Nine.AddMinutes(1), "feature/web-2")),
            new ReflogEvent(a, new ReflogEntry("abc", Nine.AddMinutes(2), ReflogAction.Checkout, "checkout: moving from main to feature/web-3-x")),
            new WorkingChangeEvent(b, Entry("a.txt", WorkingTreeArea.Unstaged, Nine.AddMinutes(3)), Nine.AddMinutes(3), TimestampIsApproximate: false),
            new WorkingChangeEvent(detached, Entry("b.txt", WorkingTreeArea.Unstaged, Nine.AddMinutes(4)), Nine.AddMinutes(4), TimestampIsApproximate: false));
        var scan = Scan(Snapshot(a), Snapshot(b, currentBranch: "feature/web-4-y"), Snapshot(detached, currentBranch: null));

        var report = TicketGrouper.Group(timeline, scan, TicketExtractor.Default);

        Assert.Equal(["WEB-4", "WEB-3", "WEB-2", "WEB-1"], report.Tickets.Select(t => t.Id));
        Assert.All(report.Tickets, t => Assert.Single(t.Events));
        Assert.Equal(["b"], report.Tickets[0].Repositories.Select(r => r.Name));
        Assert.Equal(1, report.EventsWithoutTicket);
    }

    [Fact]
    public void Reflog_entries_count_for_the_branch_moved_to_and_the_quoted_subject_only()
    {
        var a = Repo("a");
        ReflogEvent At(int minute, ReflogAction action, string message) =>
            new(a, new ReflogEntry("abc", Nine.AddMinutes(minute), action, message));
        var timeline = TimelineOf(
            At(0, ReflogAction.Checkout, "checkout: moving from feature/abc-1 to main"),
            At(1, ReflogAction.Amend, "commit (amend): bump top-10 list"),
            At(2, ReflogAction.CherryPick, "cherry-pick: ABC-2 fix"),
            At(3, ReflogAction.Merge, "merge feature/abc-3: Fast-forward"),
            At(4, ReflogAction.Rebase, "rebase (finish): returning to refs/heads/feature/abc-4"));

        var report = TicketGrouper.Group(timeline, Scan(Snapshot(a)), TicketExtractor.Default);

        Assert.Equal(["ABC-4", "ABC-3", "ABC-2"], report.Tickets.Select(t => t.Id));
        Assert.Equal(2, report.EventsWithoutTicket);
    }

    [Fact]
    public void Ticket_spanning_repositories_lists_them_most_recently_active_first()
    {
        var a = Repo("a");
        var b = Repo("b");
        var timeline = TimelineOf(
            CommitAt(a, Nine.AddDays(-1), subject: "API-9 backend"),
            CommitAt(b, Nine, subject: "API-9 frontend"),
            CommitAt(a, Nine.AddDays(-2), subject: "OLD-1"));

        var report = TicketGrouper.Group(timeline, Scan(Snapshot(a), Snapshot(b)), TicketExtractor.Default);

        Assert.Equal(["API-9", "OLD-1"], report.Tickets.Select(t => t.Id));
        Assert.Equal(["b", "a"], report.Tickets[0].Repositories.Select(r => r.Name));
        Assert.Equal(Nine.AddDays(-1), report.Tickets[0].FirstActivity);
        Assert.Equal(0, report.EventsWithoutTicket);
    }

    [Fact]
    public void Same_id_from_subject_and_branch_counts_the_event_once()
    {
        var a = Repo("a");
        var timeline = TimelineOf(CommitAt(a, Nine, subject: "ABC-1 fix", branch: "abc-1"));

        var ticket = Assert.Single(TicketGrouper.Group(timeline, Scan(Snapshot(a)), TicketExtractor.Default).Tickets);

        Assert.Single(ticket.Events);
    }
}

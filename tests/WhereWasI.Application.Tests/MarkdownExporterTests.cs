using WhereWasI.Application.Exports;
using WhereWasI.Application.Timelines;
using WhereWasI.Domain;
using static WhereWasI.Application.Tests.TestData;

namespace WhereWasI.Application.Tests;

/// <summary>
/// Tests for <see cref="MarkdownExporter"/>: structure and order, each event kind, author attribution, escaping,
/// the uncommitted-files cap, the empty timeline and time zones.
/// </summary>
public sealed class MarkdownExporterTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    private static readonly AuthorIdentity Mine = new([Me]);

    [Fact]
    public void Writes_days_and_repositories_in_timeline_order_with_events_newest_first()
    {
        var scan = Scan(
            Snapshot(Repo("a"), commits: [Commit("1111111aaa", ScannedAt.AddDays(-1), subject: "Old"), Commit("2222222bbb", ScannedAt.AddHours(-2), subject: "Second")]),
            Snapshot(Repo("b"), commits: [Commit("3333333ccc", ScannedAt.AddHours(-1), subject: "Third")], stashes: [new Stash(0, "WIP on main: 3333333 Third", ScannedAt.AddMinutes(-30), "main")]));
        var timeline = TimelineBuilder.Build(scan, new TimelineQuery(), Utc);

        var markdown = MarkdownExporter.Export(timeline, Mine, Utc);

        Assert.Equal(
            """
            ## Thursday 17 Dec 2026

            ### b

            - 11:30 Stashed: WIP on main: 3333333 Third
            - 11:00 Third (`3333333`)

            ### a

            - 10:00 Second (`2222222`)

            ## Wednesday 16 Dec 2026

            ### a

            - 12:00 Old (`1111111`)

            """.ReplaceLineEndings("\n"),
            markdown);
    }

    [Fact]
    public void Uses_only_newline_line_endings_and_ends_with_one_newline()
    {
        var markdown = Export(Commit("1234567", ScannedAt));

        Assert.DoesNotContain('\r', markdown);
        Assert.EndsWith(")\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Shows_the_branch_unless_it_is_main_or_master()
    {
        var markdown = Export(
            Commit("aaaaaaa", ScannedAt.AddHours(-1), subject: "On feature", branch: "feature/login"),
            Commit("bbbbbbb", ScannedAt.AddHours(-2), subject: "On main", branch: "main"),
            Commit("ccccccc", ScannedAt.AddHours(-3), subject: "On master", branch: "master"),
            Commit("ddddddd", ScannedAt.AddHours(-4), subject: "Detached", branch: null));

        Assert.Contains("- 11:00 On feature (`aaaaaaa` on `feature/login`)\n", markdown, StringComparison.Ordinal);
        Assert.Contains("- 10:00 On main (`bbbbbbb`)\n", markdown, StringComparison.Ordinal);
        Assert.Contains("- 09:00 On master (`ccccccc`)\n", markdown, StringComparison.Ordinal);
        Assert.Contains("- 08:00 Detached (`ddddddd`)\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Names_the_author_of_commits_by_someone_else()
    {
        var colleague = Commit("bbbbbbb", ScannedAt.AddHours(-2), Colleague, subject: "Theirs", branch: "feature/x") with { AuthorName = "Jane Doe" };

        var markdown = Export(Commit("aaaaaaa", ScannedAt.AddHours(-1), subject: "Mine"), colleague);

        Assert.Contains("- 11:00 Mine (`aaaaaaa`)\n", markdown, StringComparison.Ordinal);
        Assert.Contains("- 10:00 Theirs (`bbbbbbb` on `feature/x`, by Jane Doe)\n", markdown, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ReflogAction.Checkout, "checkout: moving from main to feature/x", "Switched to `feature/x`")]
    [InlineData(ReflogAction.Checkout, "checkout: moving from main to 1a2b3c4d5e", "Checked out `abcdef1` (detached HEAD)")]
    [InlineData(ReflogAction.Checkout, "something unexpected", "Switched to `abcdef1`")]
    [InlineData(ReflogAction.Reset, "reset: moving to HEAD~1", "Reset to `HEAD~1` (`abcdef1`)")]
    [InlineData(ReflogAction.Reset, "reset: moving to 1a2b3c4d5e6f", "Reset to `abcdef1`")]
    [InlineData(ReflogAction.Rebase, "rebase (finish): returning to refs/heads/feature/x", "Rebased `feature/x` (`abcdef1`)")]
    [InlineData(ReflogAction.Rebase, "rebase -i (finish): refs/heads/feature/x onto 1a2b3c4", "Rebased `feature/x` (`abcdef1`)")]
    [InlineData(ReflogAction.Rebase, "rebase (finish)", "Rebased, now at `abcdef1`")]
    [InlineData(ReflogAction.Amend, "commit (amend): Fix login", "Amended `abcdef1`: Fix login")]
    [InlineData(ReflogAction.Amend, "commit (amend): ", "Amended `abcdef1`")]
    [InlineData(ReflogAction.Merge, "merge feature/x: Fast-forward", "Merged `feature/x` (`abcdef1`)")]
    [InlineData(ReflogAction.Merge, "commit (merge): Merge branch 'feature/x'", "Merged `abcdef1`: Merge branch 'feature/x'")]
    [InlineData(ReflogAction.Pull, "pull: Fast-forward", "Pulled, now at `abcdef1`")]
    [InlineData(ReflogAction.CherryPick, "cherry-pick: Port fix", "Cherry-picked `abcdef1`: Port fix")]
    public void Describes_reflog_entries_in_plain_words(ReflogAction action, string message, string expected)
    {
        var entry = new ReflogEntry("abcdef1234567890", ScannedAt.AddHours(-1), action, message);

        var markdown = MarkdownExporter.Export(TimelineOf(new ReflogEvent(Repo("a"), entry)), Mine, Utc);

        Assert.Contains($"- 11:00 {expected}\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Summarizes_uncommitted_changes_once_per_repository_and_day_after_the_other_events()
    {
        var repo = Repo("a");
        var timeline = TimelineOf(
            Change(repo, "src/new.cs", ScannedAt.AddMinutes(-5)),
            new CommitEvent(repo, Commit("aaaaaaa", ScannedAt.AddMinutes(-10), subject: "Work"), IsPushed: true),
            Change(repo, "src/both.cs", ScannedAt.AddMinutes(-20), WorkingTreeArea.Staged),
            Change(repo, "src/both.cs", ScannedAt.AddMinutes(-30), WorkingTreeArea.Unstaged));

        var markdown = MarkdownExporter.Export(timeline, Mine, Utc);

        Assert.EndsWith(
            "- 11:50 Work (`aaaaaaa`)\n- 2 uncommitted files: `src/new.cs`, `src/both.cs`\n",
            markdown,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Uses_singular_for_one_uncommitted_file()
    {
        var markdown = MarkdownExporter.Export(TimelineOf(Change(Repo("a"), "a.cs", ScannedAt)), Mine, Utc);

        Assert.Contains("- 1 uncommitted file: `a.cs`\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Lists_at_most_three_paths_newest_first_and_counts_the_rest()
    {
        var repo = Repo("a");
        var timeline = TimelineOf(Enumerable.Range(1, 5).Select(i => Change(repo, $"f{i}.cs", ScannedAt.AddMinutes(-i))).ToArray());

        var markdown = MarkdownExporter.Export(timeline, Mine, Utc);

        Assert.Equal(3, MarkdownExporter.MaxListedPaths);
        Assert.Contains("- 5 uncommitted files: `f1.cs`, `f2.cs`, `f3.cs` and 2 more\n", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("f4.cs", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Escapes_markdown_in_subjects_stash_messages_authors_and_repository_names()
    {
        var repo = Repo("my_repo#1");
        var commit = Commit("aaaaaaa", ScannedAt.AddHours(-1), Colleague, subject: "Use *bold* [link](x) <b> a|b ~x~ `code` \\ & #1") with { AuthorName = "_Jane_" };
        var timeline = TimelineOf(
            new CommitEvent(repo, commit, IsPushed: true),
            new StashEvent(repo, new Stash(0, "On main: try **this**", ScannedAt.AddHours(-2), "main")));

        var markdown = MarkdownExporter.Export(timeline, Mine, Utc);

        Assert.Contains("### my\\_repo\\#1\n", markdown, StringComparison.Ordinal);
        Assert.Contains(
            "- 11:00 Use \\*bold\\* \\[link\\](x) \\<b\\> a\\|b \\~x\\~ \\`code\\` \\\\ \\& \\#1 (`aaaaaaa`, by \\_Jane\\_)\n",
            markdown,
            StringComparison.Ordinal);
        Assert.Contains("- 10:00 Stashed: On main: try \\*\\*this\\*\\*\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_paths_and_branches_as_code_spans_that_survive_backticks_and_line_breaks()
    {
        var repo = Repo("a");
        var timeline = TimelineOf(
            new CommitEvent(repo, Commit("aaaaaaa", ScannedAt.AddHours(-1), subject: "Line one\nline two", branch: "odd`branch"), IsPushed: true),
            Change(repo, "`weird`.cs", ScannedAt.AddHours(-2)));

        var markdown = MarkdownExporter.Export(timeline, Mine, Utc);

        Assert.Contains("- 11:00 Line one line two (`aaaaaaa` on ``odd`branch``)\n", markdown, StringComparison.Ordinal);
        Assert.Contains("- 1 uncommitted file: `` `weird`.cs ``\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_timeline_says_there_was_no_activity()
    {
        var markdown = MarkdownExporter.Export(new Timeline(Week, []), Mine, Utc);

        Assert.Equal("_No activity in this period._\n", markdown);
    }

    [Fact]
    public void Converts_times_to_the_given_time_zone()
    {
        var plusTwo = TimeZoneInfo.CreateCustomTimeZone("plus2", TimeSpan.FromHours(2), "plus2", "plus2");
        var scan = Scan(Snapshot(Repo("a"), commits: [Commit("aaaaaaa", new DateTimeOffset(2026, 12, 16, 23, 30, 0, TimeSpan.Zero))]));
        var timeline = TimelineBuilder.Build(scan, new TimelineQuery(), plusTwo);

        var markdown = MarkdownExporter.Export(timeline, Mine, plusTwo);

        Assert.StartsWith("## Thursday 17 Dec 2026\n", markdown, StringComparison.Ordinal);
        Assert.Contains("- 01:30 Change (`aaaaaaa`)\n", markdown, StringComparison.Ordinal);
    }

    /// <summary>Exports a one-day, one-repository timeline (repository <c>a</c>) with the given commits, all pushed.</summary>
    private static string Export(params Commit[] commits) =>
        MarkdownExporter.Export(TimelineOf(commits.Select(c => (ActivityEvent)new CommitEvent(Repo("a"), c, IsPushed: true)).ToArray()), Mine, Utc);

    /// <summary>
    /// A timeline over <see cref="Week"/> with all <paramref name="events"/> on 17 Dec 2026, grouped by repository
    /// in order of first appearance, keeping the given event order (pass events newest first).
    /// </summary>
    private static Timeline TimelineOf(params ActivityEvent[] events) =>
        new(Week, [new TimelineDay(new DateOnly(2026, 12, 17), events.GroupBy(e => e.Repository).Select(g => new RepositoryActivity(g.Key, g.ToList())).ToList())]);

    /// <summary>An uncommitted modification of <paramref name="path"/> in <paramref name="repo"/>, placed at <paramref name="modified"/>.</summary>
    private static WorkingChangeEvent Change(RepositoryInfo repo, string path, DateTimeOffset modified, WorkingTreeArea area = WorkingTreeArea.Unstaged) =>
        new(repo, Entry(path, area, modified), modified, TimestampIsApproximate: false);
}

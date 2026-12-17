using WhereWasI.Domain;
using WhereWasI.Infrastructure.Git;

namespace WhereWasI.Infrastructure.Tests;

/// <summary>
/// Shared setup for integration tests that run the git readers against real repositories built with
/// <see cref="TestRepo"/>. xunit creates an instance per test, so each test gets its own <see cref="Temp"/> folder.
/// </summary>
/// <remarks>Integration tests are split into classes so xunit runs them in parallel.</remarks>
public abstract class GitIntegrationTestBase : IDisposable
{
    /// <summary>A first day of activity (UTC+1), inside the ranges the tests query.</summary>
    protected static readonly DateTimeOffset Day1 = new(2026, 1, 10, 10, 0, 0, TimeSpan.FromHours(1));
    /// <summary>The day after <see cref="Day1"/> (UTC), inside the ranges the tests query.</summary>
    protected static readonly DateTimeOffset Day2 = new(2026, 1, 11, 10, 0, 0, TimeSpan.Zero);
    /// <summary>Two weeks later, outside the ranges the tests query.</summary>
    protected static readonly DateTimeOffset Later = new(2026, 1, 25, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Folder holding this test's repositories; deleted on dispose.</summary>
    internal TempDirectory Temp { get; } = new();

    /// <summary>The history reader under test.</summary>
    internal GitHistoryReader History { get; } = new();

    /// <summary>The working tree reader under test.</summary>
    internal GitWorkingTreeReader WorkingTree { get; } = new();

    /// <summary>The branch reader under test.</summary>
    internal GitBranchReader Branches { get; } = new();

    /// <summary>The reflog reader under test.</summary>
    internal GitReflogReader Reflog { get; } = new();

    /// <summary>Deletes the test's repositories.</summary>
    public void Dispose()
    {
        Temp.Dispose();
        GC.SuppressFinalize(this);
    }
}

/// <summary>Integration tests for <see cref="GitHistoryReader"/>: commits, author-date filtering and stashes.</summary>
public sealed class GitHistoryIntegrationTests : GitIntegrationTestBase
{
    [Fact]
    public async Task Commits_include_kinds_line_counts_and_renames_filtered_by_author_date()
    {
        var repo = TestRepo.Init(Temp.Combine("repo"));
        repo.Write("a.txt", "1\n2\n3\n4\n5\n6\n");
        repo.WriteBytes("bin.dat", [0, 1, 2]);
        repo.Write("del.txt", "x\n");
        repo.CommitAll("first", Day1);

        repo.Git("mv", "a.txt", "b.txt");
        repo.Write("b.txt", "1\n2\n3\n4\n5\n6\n7\n");
        repo.WriteBytes("bin.dat", [0, 3, 4]);
        repo.Delete("del.txt");
        repo.Write("n.txt", "new\n");
        var secondSha = repo.CommitAll("second | \"odd\" æøå", Day2);

        repo.CommitAll("authored before range, committed in range", Day1.AddDays(-5), Day2);
        repo.CommitAll("rebased: authored in range, committed later", Day2.AddHours(2), Later);
        repo.CommitAll("outside range", Later);

        var range = new DateRange(new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 1, 12, 0, 0, 0, TimeSpan.Zero));
        var commits = await History.GetCommitsAsync(repo.Info, range, CancellationToken.None);

        Assert.Equal(
            ["rebased: authored in range, committed later", "second | \"odd\" æøå", "first"],
            commits.Select(c => c.Subject));
        var second = commits[1];
        Assert.Equal(secondSha, second.Sha);
        Assert.Equal("Test Author", second.AuthorName);
        Assert.Equal("author@example.com", second.AuthorEmail);
        Assert.Equal(Day2, second.AuthorDate);
        Assert.Equal("main", second.Branch);
        Assert.Equal(
            [
                new FileChange("b.txt", FileChangeKind.Renamed, "a.txt", 1, 0),
                new FileChange("bin.dat", FileChangeKind.Modified, null, null, null),
                new FileChange("del.txt", FileChangeKind.Deleted, null, 0, 1),
                new FileChange("n.txt", FileChangeKind.Added, null, 1, 0),
            ],
            second.Files.OrderBy(f => f.Path, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Stashes_are_listed_newest_first_with_branch()
    {
        var repo = TestRepo.Init(Temp.Combine("repo"));
        repo.Write("a.txt", "a\n");
        repo.CommitAll("init");
        repo.Write("a.txt", "changed\n");
        repo.Git("stash", "-q");
        repo.Git("checkout", "-q", "-b", "feat");
        repo.Write("a.txt", "changed again\n");
        repo.Git("stash", "push", "-q", "-m", "custom message");

        var stashes = await History.GetStashesAsync(repo.Info, CancellationToken.None);

        Assert.Equal(2, stashes.Count);
        Assert.Equal(new Stash(0, "On feat: custom message", TestRepo.DefaultDate, "feat"), stashes[0]);
        Assert.Equal(1, stashes[1].Index);
        Assert.Equal("main", stashes[1].Branch);
        Assert.StartsWith("WIP on main:", stashes[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Repository_without_commits_is_not_an_error()
    {
        var repo = TestRepo.Init(Temp.Combine("repo"));
        repo.Write("draft.txt", "x\n");
        var range = new DateRange(TestRepo.DefaultDate.AddYears(-1), TestRepo.DefaultDate.AddYears(1));

        Assert.Empty(await History.GetCommitsAsync(repo.Info, range, CancellationToken.None));
        Assert.Empty(await History.GetUnpushedCommitsAsync(repo.Info, CancellationToken.None));
        Assert.Empty(await History.GetStashesAsync(repo.Info, CancellationToken.None));
        Assert.Empty(await Reflog.GetReflogAsync(repo.Info, range, CancellationToken.None));
        var refs = await Branches.GetRefsAsync(repo.Info, CancellationToken.None);
        Assert.Empty(refs.Branches);
        Assert.Empty(refs.Remotes);
        var status = await WorkingTree.GetStatusAsync(repo.Info, CancellationToken.None);
        Assert.Null(status.HeadSha);
        Assert.Null(status.CurrentBranch);
        Assert.Equal("draft.txt", Assert.Single(status.Entries).Path);
    }
}

/// <summary>
/// Integration tests for <see cref="GitReflogReader"/>: which actions are kept, reflog times rather than commit dates,
/// and range filtering.
/// </summary>
public sealed class GitReflogIntegrationTests : GitIntegrationTestBase
{
    /// <summary>A range covering <see cref="GitIntegrationTestBase.Day1"/> and <see cref="GitIntegrationTestBase.Day2"/> but not <see cref="GitIntegrationTestBase.Later"/>.</summary>
    private static readonly DateRange Days = new(new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 1, 12, 0, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Checkout_reset_and_amend_are_listed_newest_first_with_reflog_time()
    {
        var repo = TestRepo.Init(Temp.Combine("repo"));
        repo.CommitAll("one", Day1.AddDays(-5));
        var two = repo.CommitAll("two", Day1.AddDays(-5));
        repo.GitAt(Day1, "checkout", "-q", "-b", "feature");
        repo.GitAt(Day1.AddHours(1), "checkout", "-q", "feature");
        repo.GitAt(Day1.AddHours(2), "reset", "-q", "--hard", "HEAD~1");
        repo.GitAt(Day2, "commit", "-q", "--amend", "--allow-empty", "-m", "one amended");
        var amended = repo.Git("rev-parse", "HEAD").Trim();

        var entries = await Reflog.GetReflogAsync(repo.Info, new DateRange(Day1.AddDays(-10), Later), CancellationToken.None);

        Assert.Equal(
            [
                new ReflogEntry(amended, Day2, ReflogAction.Amend, "commit (amend): one amended"),
                new ReflogEntry(repo.Git("rev-parse", "HEAD@{1}").Trim(), Day1.AddHours(2), ReflogAction.Reset, "reset: moving to HEAD~1"),
                new ReflogEntry(two, Day1, ReflogAction.Checkout, "checkout: moving from main to feature"),
            ],
            entries);
    }

    [Fact]
    public async Task A_rebase_is_one_entry_and_plain_commits_are_left_out()
    {
        var repo = TestRepo.Init(Temp.Combine("repo"));
        repo.CommitAll("base", Day1);
        repo.GitAt(Day1, "checkout", "-q", "-b", "feature");
        repo.Write("f1.txt", "1\n");
        repo.CommitAll("feature one", Day1);
        repo.Write("f2.txt", "2\n");
        repo.CommitAll("feature two", Day1);
        repo.GitAt(Day1, "checkout", "-q", "main");
        repo.Write("m.txt", "m\n");
        repo.CommitAll("main work", Day1);
        repo.GitAt(Day1, "checkout", "-q", "feature");
        repo.GitAt(Day2, "rebase", "-q", "main");

        var entries = await Reflog.GetReflogAsync(repo.Info, Days, CancellationToken.None);

        Assert.Equal(
            [ReflogAction.Rebase, ReflogAction.Checkout, ReflogAction.Checkout, ReflogAction.Checkout],
            entries.Select(e => e.Action));
        var rebase = entries[0];
        Assert.Equal(Day2, rebase.Timestamp);
        Assert.Equal("rebase (finish): returning to refs/heads/feature", rebase.Message);
        Assert.Equal(repo.Git("rev-parse", "HEAD").Trim(), rebase.Sha);
    }

    [Fact]
    public async Task Entries_outside_the_range_are_left_out()
    {
        var repo = TestRepo.Init(Temp.Combine("repo"));
        repo.CommitAll("one", Day1);
        repo.GitAt(Day1.AddDays(-5), "checkout", "-q", "-b", "before");
        repo.GitAt(Day2, "checkout", "-q", "-b", "inside");
        repo.GitAt(Later, "checkout", "-q", "-b", "after");

        var entries = await Reflog.GetReflogAsync(repo.Info, Days, CancellationToken.None);

        Assert.Equal("checkout: moving from before to inside", Assert.Single(entries).Message);
    }
}

/// <summary>
/// Integration tests for unpushed commits and upstream tracking, using a local bare repository as the remote.
/// </summary>
public sealed class GitRemoteIntegrationTests : GitIntegrationTestBase
{
    [Fact]
    public async Task Unpushed_commits_ahead_behind_and_gone_upstream()
    {
        var remote = TestRepo.Init(Temp.Combine("remote.git"), "--bare");
        var repo = TestRepo.Init(Temp.Combine("repo"));
        repo.CommitAll("pushed", Day1);
        repo.Git("remote", "add", "origin", remote.Path);
        repo.Git("push", "-q", "-u", "origin", "main");
        repo.Git("branch", "feat");
        repo.Git("push", "-q", "-u", "origin", "feat");
        repo.Git("branch", "local-only");

        // A second clone pushes to main (so repo is behind) and deletes feat (so its upstream is gone after fetch).
        var other = TestRepo.Open(Temp.Combine("other"));
        TestRepo.Open(Temp.Path).Git("clone", "-q", remote.Path, other.Path);
        other.CommitAll("from elsewhere", Day1.AddHours(1));
        other.Git("push", "-q", "origin", "main");
        other.Git("push", "-q", "origin", "--delete", "feat");

        repo.CommitAll("local 1", Day2);
        repo.CommitAll("local 2", Day2.AddHours(1));
        repo.Git("fetch", "-q", "--prune");

        var unpushed = await History.GetUnpushedCommitsAsync(repo.Info, CancellationToken.None);
        var refs = await Branches.GetRefsAsync(repo.Info, CancellationToken.None);

        Assert.Equal(["local 2", "local 1"], unpushed.Select(c => c.Subject));
        Assert.All(unpushed, c => Assert.Equal("main", c.Branch));
        Assert.Equal(["origin"], refs.Remotes);
        var main = refs.Branches.Single(b => b.Name == "main");
        Assert.Equal(("origin/main", 2, 1, false), (main.Upstream, main.Ahead, main.Behind, main.UpstreamGone));
        Assert.Equal(Day2.AddHours(1), main.LastCommitDate);
        Assert.Equal("author@example.com", main.LastCommitAuthorEmail);
        var feat = refs.Branches.Single(b => b.Name == "feat");
        Assert.Equal(("origin/feat", true), (feat.Upstream, feat.UpstreamGone));
        var localOnly = refs.Branches.Single(b => b.Name == "local-only");
        Assert.Null(localOnly.Upstream);
    }
}

/// <summary>
/// Integration tests for <see cref="GitWorkingTreeReader"/> and <see cref="GitRunner"/> error, exit code and
/// cancellation handling.
/// </summary>
public sealed class GitWorkingTreeIntegrationTests : GitIntegrationTestBase
{
    [Fact]
    public async Task Status_reports_staged_unstaged_untracked_renamed_and_deleted_files()
    {
        var repo = TestRepo.Init(Temp.Combine("repo"));
        repo.Write("a.txt", "a\n");
        repo.Write("b.txt", "b\n");
        repo.Write("c.txt", "c\n");
        var head = repo.CommitAll("init");

        repo.Write("a.txt", "a2\n");
        repo.Git("add", "a.txt");
        repo.Write("a.txt", "a3\n");
        repo.Git("mv", "b.txt", "b2.txt");
        repo.Delete("c.txt");
        repo.Write("new/u.txt", "u\n");

        var status = await WorkingTree.GetStatusAsync(repo.Info, CancellationToken.None);

        Assert.Equal("main", status.CurrentBranch);
        Assert.Equal(head, status.HeadSha);
        Assert.Equal(
            [
                ("a.txt", WorkingTreeArea.Staged, FileChangeKind.Modified, (string?)null),
                ("a.txt", WorkingTreeArea.Unstaged, FileChangeKind.Modified, null),
                ("b2.txt", WorkingTreeArea.Staged, FileChangeKind.Renamed, "b.txt"),
                ("c.txt", WorkingTreeArea.Unstaged, FileChangeKind.Deleted, null),
                ("new/u.txt", WorkingTreeArea.Untracked, FileChangeKind.Untracked, null),
            ],
            status.Entries.Select(e => (e.Path, e.Area, e.Kind, e.OldPath)).OrderBy(e => e.Path, StringComparer.Ordinal).ThenBy(e => e.Area));
        Assert.NotNull(status.Entries.First(e => e.Path == "a.txt").LastModified);
        // The deleted c.txt is dated by its nearest surviving folder: the repository root.
        Assert.Equal(
            new DateTimeOffset(Directory.GetLastWriteTimeUtc(repo.Path)),
            status.Entries.Single(e => e.Path == "c.txt").LastModified);
        Assert.False(File.Exists(Path.Combine(repo.Path, ".git", "index.lock")));
    }

    [Fact]
    public async Task Detached_head_has_no_current_branch()
    {
        var repo = TestRepo.Init(Temp.Combine("repo"));
        repo.CommitAll("one");
        repo.Git("checkout", "-q", "--detach");

        var status = await WorkingTree.GetStatusAsync(repo.Info, CancellationToken.None);

        Assert.Null(status.CurrentBranch);
        Assert.NotNull(status.HeadSha);
    }

    [Fact]
    public async Task Deleted_file_is_dated_by_its_folder_when_the_repository_path_ends_with_a_separator()
    {
        var repo = TestRepo.Init(Temp.Combine("repo"));
        repo.Write("c.txt", "c\n");
        repo.CommitAll("init");
        repo.Delete("c.txt");
        var withSeparator = new RepositoryInfo(repo.Info.Name, repo.Path + Path.DirectorySeparatorChar);

        var status = await WorkingTree.GetStatusAsync(withSeparator, CancellationToken.None);

        Assert.Equal(new DateTimeOffset(Directory.GetLastWriteTimeUtc(repo.Path)), Assert.Single(status.Entries).LastModified);
    }

    [Fact]
    public async Task Failing_command_throws_with_exit_code_and_stderr()
    {
        var notARepo = Temp.CreateFolder("plain");

        var ex = await Assert.ThrowsAsync<GitCommandException>(
            () => GitRunner.RunAsync(notARepo, ["status"], CancellationToken.None));

        Assert.NotEqual(0, ex.ExitCode);
        Assert.Contains("not a git repository", ex.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Accepted_exit_code_is_returned()
    {
        var repo = TestRepo.Init(Temp.Combine("repo"));

        var result = await GitRunner.RunAsync(repo.Path, ["config", "--local", "--get", "no.such-key"], CancellationToken.None, 1);

        Assert.Equal(1, result.ExitCode);
    }

    [Fact]
    public async Task Cancellation_is_honoured()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => GitRunner.RunAsync(Temp.Path, ["--version"], cts.Token));
    }
}

/// <summary>Groups tests that change the test process's environment, which xunit then runs alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessEnvironmentTests
{
    /// <summary>The collection name used in <see cref="CollectionAttribute"/>.</summary>
    public const string Name = "Process environment";
}

/// <summary>
/// Integration tests for <see cref="GitIdentityReader"/>. It reads the global git config through
/// <see cref="GitRunner"/>, so each test points <c>GIT_CONFIG_GLOBAL</c> at a file of its own instead of the
/// developer's real config.
/// </summary>
[Collection(ProcessEnvironmentTests.Name)]
public sealed class GitIdentityIntegrationTests : GitIntegrationTestBase
{
    [Fact]
    public async Task Configured_emails_are_distinct_and_case_insensitive()
    {
        var globalConfig = Temp.Combine("global.gitconfig");
        File.WriteAllText(globalConfig, "[user]\n\temail = global@example.com\n");
        var one = TestRepo.Init(Temp.Combine("one"));
        one.Git("config", "user.email", "Me@Example.com");
        var two = TestRepo.Init(Temp.Combine("two"));
        two.Git("config", "user.email", "me@example.com");

        var previous = Environment.GetEnvironmentVariable("GIT_CONFIG_GLOBAL");
        Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", globalConfig);
        IReadOnlyList<string> emails;
        try
        {
            emails = await new GitIdentityReader().GetConfiguredEmailsAsync([one.Info, two.Info], CancellationToken.None);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", previous);
        }

        Assert.Equal(2, emails.Count);
        Assert.Contains("global@example.com", emails);
        Assert.Single(emails, e => e.Equals("me@example.com", StringComparison.OrdinalIgnoreCase));
    }
}

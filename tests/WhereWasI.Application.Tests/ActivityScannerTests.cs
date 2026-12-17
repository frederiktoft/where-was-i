using Microsoft.Extensions.Time.Testing;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;
using static WhereWasI.Application.Tests.TestData;

namespace WhereWasI.Application.Tests;

/// <summary>
/// Tests for <see cref="ActivityScanner"/>: ordering, per-repository error isolation, when unpushed commits are
/// read, reflog reading, identity merging and progress reporting. Git is replaced by <see cref="FakeGit"/>.
/// </summary>
public sealed class ActivityScannerTests
{
    private readonly FakeGit _git = new();

    [Fact]
    public async Task Scans_every_discovered_repository_and_orders_by_name()
    {
        _git.Repositories = [Repo("zeta"), Repo("alpha")];

        var result = await CreateScanner().ScanAsync(Request(), null, CancellationToken.None);

        Assert.Equal(["alpha", "zeta"], result.Snapshots.Select(s => s.Repository.Name));
        Assert.All(result.Snapshots, s => Assert.Null(s.Error));
        Assert.Equal(ScannedAt, result.ScannedAt);
    }

    [Fact]
    public async Task A_failing_repository_does_not_stop_the_scan()
    {
        _git.Repositories = [Repo("good"), Repo("bad")];
        _git.FailingRepository = "bad";

        var result = await CreateScanner().ScanAsync(Request(), null, CancellationToken.None);

        Assert.Equal("git exploded", result.Snapshots.Single(s => s.Repository.Name == "bad").Error);
        Assert.Null(result.Snapshots.Single(s => s.Repository.Name == "good").Error);
    }

    [Fact]
    public async Task A_failing_reflog_leaves_the_rest_of_the_snapshot_intact()
    {
        _git.Repositories = [Repo("odd-reflog")];
        _git.ReflogFails = true;

        var snapshot = (await CreateScanner().ScanAsync(Request(), null, CancellationToken.None)).Snapshots.Single();

        Assert.Null(snapshot.Error);
        Assert.Empty(snapshot.Reflog);
        Assert.Single(snapshot.Commits);
    }

    [Fact]
    public async Task Skips_unpushed_lookup_when_repository_has_no_remotes()
    {
        _git.Repositories = [Repo("local")];
        _git.Remotes = [];

        var result = await CreateScanner().ScanAsync(Request(), null, CancellationToken.None);

        Assert.Equal(0, _git.UnpushedCalls);
        Assert.Empty(result.Snapshots.Single().UnpushedCommits);
    }

    [Fact]
    public async Task Fills_reflog_for_repositories_with_and_without_remotes()
    {
        _git.Repositories = [Repo("local")];
        _git.Remotes = [];

        var local = (await CreateScanner().ScanAsync(Request(), null, CancellationToken.None)).Snapshots.Single();

        _git.Remotes = ["origin"];
        var withRemote = (await CreateScanner().ScanAsync(Request(), null, CancellationToken.None)).Snapshots.Single();

        Assert.Equal(_git.ReflogEntries, local.Reflog);
        Assert.Equal(_git.ReflogEntries, withRemote.Reflog);
        Assert.Equal(Week, _git.LastReflogRange);
    }

    [Fact]
    public async Task Identity_combines_configured_and_additional_emails()
    {
        _git.Repositories = [Repo("a")];
        _git.Emails = ["Me@Example.com"];

        var result = await CreateScanner().ScanAsync(Request() with { AdditionalEmails = ["other@example.com"] }, null, CancellationToken.None);

        Assert.True(result.Identity.Matches("me@example.com"));
        Assert.True(result.Identity.Matches("other@example.com"));
    }

    [Fact]
    public async Task Reports_progress_for_each_repository()
    {
        _git.Repositories = [Repo("a"), Repo("b"), Repo("c")];
        var reports = new List<ScanProgress>();

        await CreateScanner().ScanAsync(Request(), new SynchronousProgress(reports), CancellationToken.None);

        Assert.Equal(new ScanProgress(0, 3, null), reports[0]);
        Assert.Equal([1, 2, 3], reports.Skip(1).Select(r => r.Completed).Order());
    }

    /// <summary>Creates a scanner whose ports are all served by <see cref="_git"/> and whose clock reads <see cref="ScannedAt"/>.</summary>
    private ActivityScanner CreateScanner() =>
        new(_git, _git, _git, _git, _git, _git, new FakeTimeProvider(ScannedAt));

    /// <summary>A request for one root folder and the test week, scanning two repositories at a time.</summary>
    private static ScanRequest Request() =>
        new([@"C:\src"], Week, [], new DiscoveryOptions(3, []), MaxParallelism: 2);

    /// <summary>Collects progress reports as they are made (thread-safe), unlike <see cref="Progress{T}"/> which posts them later.</summary>
    private sealed class SynchronousProgress(List<ScanProgress> reports) : IProgress<ScanProgress>
    {
        public void Report(ScanProgress value)
        {
            lock (reports)
            {
                reports.Add(value);
            }
        }
    }

    /// <summary>
    /// One fake serving every git port. Configure repositories, remotes, e-mails, reflog entries and a repository
    /// whose status read fails; it counts unpushed-commit lookups and records the range of the last reflog read.
    /// </summary>
    private sealed class FakeGit : IRepositoryDiscovery, IWorkingTreeReader, IBranchReader, IGitHistoryReader, IReflogReader, IGitIdentityReader
    {
        private int _unpushedCalls;

        public IReadOnlyList<RepositoryInfo> Repositories { get; set; } = [];

        public IReadOnlyList<string> Remotes { get; set; } = ["origin"];

        public IReadOnlyList<string> Emails { get; set; } = [Me];

        public string? FailingRepository { get; set; }

        public IReadOnlyList<ReflogEntry> ReflogEntries { get; set; } = [Reflog("abc", ScannedAt.AddHours(-2))];

        public DateRange? LastReflogRange { get; private set; }

        public bool ReflogFails { get; set; }

        public int UnpushedCalls => _unpushedCalls;

        public Task<IReadOnlyList<RepositoryInfo>> DiscoverAsync(IReadOnlyList<string> rootFolders, DiscoveryOptions options, CancellationToken cancellationToken) =>
            Task.FromResult(Repositories);

        public Task<WorkingTreeStatus> GetStatusAsync(RepositoryInfo repository, CancellationToken cancellationToken) =>
            repository.Name == FailingRepository
                ? throw new InvalidOperationException("git exploded")
                : Task.FromResult(new WorkingTreeStatus("main", "abc", []));

        public Task<RepositoryRefs> GetRefsAsync(RepositoryInfo repository, CancellationToken cancellationToken) =>
            Task.FromResult(new RepositoryRefs([], Remotes));

        public Task<IReadOnlyList<Commit>> GetCommitsAsync(RepositoryInfo repository, DateRange range, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Commit>>([Commit("1", ScannedAt.AddHours(-1))]);

        public Task<IReadOnlyList<Commit>> GetUnpushedCommitsAsync(RepositoryInfo repository, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _unpushedCalls);
            return Task.FromResult<IReadOnlyList<Commit>>([]);
        }

        public Task<IReadOnlyList<Stash>> GetStashesAsync(RepositoryInfo repository, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Stash>>([]);

        public Task<IReadOnlyList<ReflogEntry>> GetReflogAsync(RepositoryInfo repository, DateRange range, CancellationToken cancellationToken)
        {
            LastReflogRange = range;
            return ReflogFails ? throw new FormatException("Unexpected git reflog record") : Task.FromResult(ReflogEntries);
        }

        public Task<IReadOnlyList<string>> GetConfiguredEmailsAsync(IReadOnlyList<RepositoryInfo> repositories, CancellationToken cancellationToken) =>
            Task.FromResult(Emails);
    }
}

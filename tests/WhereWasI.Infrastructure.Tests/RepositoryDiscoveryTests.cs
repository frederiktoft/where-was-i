using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;
using WhereWasI.Infrastructure.FileSystem;

namespace WhereWasI.Infrastructure.Tests;

/// <summary>
/// Tests for <see cref="RepositoryDiscovery"/> against a fake folder tree (empty <c>.git</c> folders and a <c>.git</c>
/// file) in a per-test temporary folder; no real git repositories are needed.
/// </summary>
public sealed class RepositoryDiscoveryTests : IDisposable
{
    /// <summary>Excluded folder names; matched case-insensitively, so <c>NODE_MODULES</c> is skipped too.</summary>
    private static readonly string[] Excluded = ["node_modules", "bin"];

    /// <summary>Folder holding the fake tree; deleted on dispose.</summary>
    private readonly TempDirectory _temp = new();
    /// <summary>The discovery under test.</summary>
    private readonly RepositoryDiscovery _discovery = new();

    /// <summary>
    /// Builds the tree under <c>root</c>: repositories at depth 1 and 2, a repository nested inside another, one inside
    /// an excluded folder, a linked worktree (<c>.git</c> file), one at depth 4 and a folder without any repository.
    /// </summary>
    public RepositoryDiscoveryTests()
    {
        _temp.CreateFolder("root", "repoA", ".git");
        _temp.CreateFolder("root", "group", "repoB", ".git");
        _temp.CreateFolder("root", "group", "repoB", "nested", ".git");
        _temp.CreateFolder("root", "NODE_MODULES", "pkg", ".git");
        _temp.CreateFolder("root", "worktree");
        File.WriteAllText(_temp.Combine("root", "worktree", ".git"), "gitdir: ../repoA/.git/worktrees/worktree\n");
        _temp.CreateFolder("root", "deep", "l1", "l2", "repoD", ".git");
        _temp.CreateFolder("root", "empty", "folder");
    }

    /// <summary>Deletes the fake tree.</summary>
    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task Finds_repositories_within_depth_without_descending_into_them()
    {
        var repositories = await DiscoverAsync([_temp.Combine("root")], maxDepth: 3);

        Assert.Equal(
            [
                new RepositoryInfo("group/repoB", _temp.Combine("root", "group", "repoB")),
                new RepositoryInfo("repoA", _temp.Combine("root", "repoA")),
                new RepositoryInfo("worktree", _temp.Combine("root", "worktree")),
            ],
            repositories);
    }

    [Fact]
    public async Task Depth_counts_from_the_root()
    {
        var repositories = await DiscoverAsync([_temp.Combine("root")], maxDepth: 4);

        Assert.Contains(new RepositoryInfo("deep/l1/l2/repoD", _temp.Combine("root", "deep", "l1", "l2", "repoD")), repositories);
    }

    [Fact]
    public async Task Root_can_itself_be_a_repository()
    {
        var repositories = await DiscoverAsync([_temp.Combine("root", "repoA") + Path.DirectorySeparatorChar], maxDepth: 2);

        Assert.Equal([new RepositoryInfo("repoA", _temp.Combine("root", "repoA"))], repositories);
    }

    [Fact]
    public async Task Missing_roots_are_skipped_and_duplicates_removed()
    {
        var root = _temp.Combine("root");

        var repositories = await DiscoverAsync([_temp.Combine("missing"), root, root.ToUpperInvariant(), _temp.Combine("root", "group")], maxDepth: 1);

        Assert.Equal(["repoB", "repoA", "worktree"], repositories.Select(r => r.Name));
    }

    [Fact]
    public async Task Cancellation_is_honoured()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _discovery.DiscoverAsync([_temp.Path], new DiscoveryOptions(4, Excluded), cts.Token));
    }

    /// <summary>Runs discovery over <paramref name="roots"/> with <see cref="Excluded"/> and the given depth.</summary>
    private Task<IReadOnlyList<RepositoryInfo>> DiscoverAsync(IReadOnlyList<string> roots, int maxDepth) =>
        _discovery.DiscoverAsync(roots, new DiscoveryOptions(maxDepth, Excluded), CancellationToken.None);
}

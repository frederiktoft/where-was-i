using WhereWasI.Application.Overview;
using WhereWasI.Domain;
using static WhereWasI.Application.Tests.TestData;

namespace WhereWasI.Application.Tests;

/// <summary>Tests for <see cref="RepositoryOverviewBuilder"/>: counts, warnings per branch and repository, last activity and ordering.</summary>
public sealed class RepositoryOverviewBuilderTests
{
    private static readonly AuthorIdentity Identity = new([Me]);

    [Fact]
    public void Clean_pushed_repository_has_no_warnings()
    {
        var overview = RepositoryOverviewBuilder.Build(Snapshot(Repo("a")), Identity);

        Assert.Empty(overview.Warnings);
    }

    [Fact]
    public void Counts_working_tree_entries_by_area()
    {
        var snapshot = Snapshot(Repo("a"), entries:
        [
            Entry("a", WorkingTreeArea.Staged, null),
            Entry("a", WorkingTreeArea.Unstaged, null),
            Entry("b", WorkingTreeArea.Untracked, null),
            Entry("c", WorkingTreeArea.Untracked, null),
            Entry("d", WorkingTreeArea.Conflicted, null),
        ]);

        var overview = RepositoryOverviewBuilder.Build(snapshot, Identity);

        Assert.Equal((1, 1, 2, 1), (overview.StagedCount, overview.UnstagedCount, overview.UntrackedCount, overview.ConflictedCount));
        Assert.Contains(overview.Warnings, w => w.Message == "4 uncommitted changes");
        Assert.Contains(overview.Warnings, w => w.Message == "1 conflicted file");
    }

    [Fact]
    public void Flags_branch_problems_per_branch()
    {
        var snapshot = Snapshot(
            Repo("a"),
            branches:
            [
                new BranchStatus("main", "origin/main", 2, 0, false, null),
                new BranchStatus("local-only", null, 0, 0, false, null),
                new BranchStatus("squashed", "origin/squashed", 0, 0, true, null),
            ],
            unpushed:
            [
                Commit("1", ScannedAt, branch: "main"),
                Commit("2", ScannedAt, branch: "main"),
                Commit("3", ScannedAt, branch: "local-only"),
                Commit("4", ScannedAt, branch: "squashed"),
            ]);

        var warnings = RepositoryOverviewBuilder.Build(snapshot, Identity).Warnings;

        Assert.Equal(3, warnings.Count);
        Assert.Contains(warnings, w => w is { Kind: WarningKind.UnpushedCommits, Branch: "main", Message: "'main' has 2 unpushed commits" });
        Assert.Contains(warnings, w => w is { Kind: WarningKind.NoUpstream, Branch: "local-only", Message: "'local-only' has no upstream branch, 1 unpushed commit" });
        Assert.Contains(warnings, w => w is { Kind: WarningKind.UpstreamGone, Branch: "squashed" });
    }

    [Fact]
    public void Branches_without_upstream_whose_commits_are_all_on_a_remote_are_not_flagged()
    {
        var snapshot = Snapshot(Repo("a"), branches:
        [
            new BranchStatus("main", "origin/main", 0, 0, false, null),
            new BranchStatus("merged-worktree-branch", null, 0, 0, false, null),
            new BranchStatus("merged-pr", "origin/merged-pr", 0, 0, true, null),
        ]);

        Assert.Empty(RepositoryOverviewBuilder.Build(snapshot, Identity).Warnings);
    }

    [Fact]
    public void Unpushed_commits_not_attributed_to_a_flagged_branch_get_a_repository_warning()
    {
        var snapshot = Snapshot(Repo("a"), unpushed: [Commit("1", ScannedAt, branch: null)]);

        var warning = Assert.Single(RepositoryOverviewBuilder.Build(snapshot, Identity).Warnings);

        Assert.Equal("1 unpushed commit", warning.Message);
    }

    [Fact]
    public void Repository_without_remotes_gets_a_single_no_remote_warning()
    {
        var snapshot = Snapshot(Repo("a"), remotes: [], branches: [new BranchStatus("main", null, 0, 0, false, null), new BranchStatus("x", null, 0, 0, false, null)]);

        var overview = RepositoryOverviewBuilder.Build(snapshot, Identity);

        Assert.Equal(WarningKind.NoRemote, Assert.Single(overview.Warnings).Kind);
        Assert.Null(overview.UnpushedCount);
    }

    [Fact]
    public void Flags_detached_head_and_stashes()
    {
        var snapshot = Snapshot(Repo("a"), currentBranch: null, stashes: [new Stash(0, "m", ScannedAt, null), new Stash(1, "n", ScannedAt, null)]);

        var warnings = RepositoryOverviewBuilder.Build(snapshot, Identity).Warnings;

        Assert.Contains(warnings, w => w.Kind == WarningKind.DetachedHead);
        Assert.Contains(warnings, w => w is { Kind: WarningKind.Stashes, Message: "2 stashes" });
    }

    [Fact]
    public void Failed_scan_yields_only_scan_failed_warning()
    {
        var overview = RepositoryOverviewBuilder.Build(RepositorySnapshot.Failed(Repo("a"), ScannedAt, "boom"), Identity);

        var warning = Assert.Single(overview.Warnings);
        Assert.Equal(WarningKind.ScanFailed, warning.Kind);
        Assert.Equal("boom", overview.Error);
    }

    [Fact]
    public void Last_activity_ignores_other_authors_commits_but_includes_file_times()
    {
        var snapshot = Snapshot(
            Repo("a"),
            commits: [Commit("1", ScannedAt.AddHours(-5)), Commit("2", ScannedAt.AddHours(-1), Colleague)],
            entries: [Entry("f", WorkingTreeArea.Unstaged, ScannedAt.AddHours(-3))]);

        Assert.Equal(ScannedAt.AddHours(-3), RepositoryOverviewBuilder.Build(snapshot, Identity).LastActivity);
    }

    [Fact]
    public void Last_activity_counts_branch_tips_only_when_the_tip_is_mine()
    {
        var snapshot = Snapshot(Repo("a"), branches:
        [
            new BranchStatus("main", "origin/main", 0, 0, false, ScannedAt.AddMinutes(-10), Colleague),
            new BranchStatus("feature", "origin/feature", 0, 0, false, ScannedAt.AddDays(-3), Me),
        ]);

        Assert.Equal(ScannedAt.AddDays(-3), RepositoryOverviewBuilder.Build(snapshot, Identity).LastActivity);
    }

    [Fact]
    public void BuildAll_orders_by_last_activity_with_inactive_repositories_last()
    {
        var scan = Scan(
            Snapshot(Repo("idle"), branches: []),
            Snapshot(Repo("older"), commits: [Commit("1", ScannedAt.AddDays(-2))], branches: []),
            Snapshot(Repo("newer"), commits: [Commit("2", ScannedAt.AddHours(-1))], branches: []));

        Assert.Equal(["newer", "older", "idle"], RepositoryOverviewBuilder.BuildAll(scan).Select(o => o.Repository.Name));
    }
}

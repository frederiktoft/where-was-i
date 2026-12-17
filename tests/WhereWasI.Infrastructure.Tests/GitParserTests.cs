using WhereWasI.Domain;
using WhereWasI.Infrastructure.Git;

namespace WhereWasI.Infrastructure.Tests;

/// <summary>
/// Unit tests for <see cref="GitLogParser"/> on hand-written <c>git log -z</c> output, including renames, binary files
/// and separator characters inside subjects.
/// </summary>
public sealed class GitLogParserTests
{
    /// <summary>A well-formed SHA-1 for the first commit record.</summary>
    private const string Sha1 = "eda2379ca9098303ce090d3b374431202aa85803";
    /// <summary>A well-formed SHA-1 for the second commit record.</summary>
    private const string Sha2 = "84873aa7716fbea0e7779cd406ff7b6982fa5252";

    [Fact]
    public void Parses_commits_with_kinds_line_counts_renames_and_binary_files()
    {
        var output =
            $"\u001e{Sha1}\u001fJane Doe\u001fjane@example.com\u001f2026-12-17T09:08:46+01:00\u001f2026-12-17T10:00:00+01:00\u001fmain\u001fsecond\0" +
            "\n:100644 100644 0fdf397 f9d9a01 R085\0a.txt\0b.txt\0" +
            ":100644 100644 bdc955b 8835708 M\0bin.dat\0" +
            ":100644 000000 587be6b 0000000 D\0del.txt\0" +
            ":000000 100644 0000000 3e75765 A\0n.txt\0" +
            ":100644 100755 1111111 1111111 T\0run.sh\0" +
            "1\t0\t\0a.txt\0b.txt\0-\t-\tbin.dat\0" + "0\t1\tdel.txt\0" + "1\t0\tn.txt\0" + "0\t0\trun.sh\0" +
            $"\u001e{Sha2}\u001fJane Doe\u001fjane@example.com\u001f2026-12-17T09:08:45+01:00\u001f2026-12-17T09:08:45+01:00\u001frefs/heads/feature/x\u001ffirst\0" +
            "\n:000000 100644 0000000 0fdf397 A\0a.txt\0" + "6\t0\ta.txt\0";

        var commits = GitLogParser.Parse(output);

        Assert.Equal(2, commits.Count);
        var second = commits[0];
        Assert.Equal(Sha1, second.Sha);
        Assert.Equal("Jane Doe", second.AuthorName);
        Assert.Equal("jane@example.com", second.AuthorEmail);
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 9, 8, 46, TimeSpan.FromHours(1)), second.AuthorDate);
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.FromHours(1)), second.CommitDate);
        Assert.Equal("second", second.Subject);
        Assert.Equal("main", second.Branch);
        Assert.Equal(
            [
                new FileChange("b.txt", FileChangeKind.Renamed, "a.txt", 1, 0),
                new FileChange("bin.dat", FileChangeKind.Modified, null, null, null),
                new FileChange("del.txt", FileChangeKind.Deleted, null, 0, 1),
                new FileChange("n.txt", FileChangeKind.Added, null, 1, 0),
                new FileChange("run.sh", FileChangeKind.TypeChanged, null, 0, 0),
            ],
            second.Files);

        Assert.Equal("feature/x", commits[1].Branch);
        Assert.Equal([new FileChange("a.txt", FileChangeKind.Added, null, 6, 0)], commits[1].Files);
    }

    [Fact]
    public void Subject_may_contain_the_record_separator()
    {
        var output =
            $"\u001e{Sha1}\u001fA\u001fa@x\u001f2026-01-02T00:00:00Z\u001f2026-01-02T00:00:00Z\u001fmain\u001fbefore\u001eafter\0" +
            $"\u001e{Sha2}\u001fA\u001fa@x\u001f2026-01-01T00:00:00Z\u001f2026-01-01T00:00:00Z\u001fmain\u001fnext\0";

        var commits = GitLogParser.Parse(output);

        Assert.Equal(["before\u001eafter", "next"], commits.Select(c => c.Subject));
    }

    [Fact]
    public void Subject_may_contain_separator_characters_and_quotes()
    {
        var output = $"\u001e{Sha1}\u001fA\u001fa@x\u001f2026-01-01T00:00:00Z\u001f2026-01-01T00:00:00Z\u001fHEAD\u001fodd | \u001f \"quoted\" æøå\0";

        var commit = Assert.Single(GitLogParser.Parse(output));

        Assert.Equal("odd | \u001f \"quoted\" æøå", commit.Subject);
        Assert.Null(commit.Branch);
        Assert.Empty(commit.Files);
    }

    [Fact]
    public void Parses_commits_without_file_output()
    {
        var output =
            $"\u001e{Sha1}\u001fA\u001fa@x\u001f2026-01-02T00:00:00Z\u001f2026-01-02T00:00:00Z\u001fmain\u001ftwo\0" +
            $"\u001e{Sha2}\u001fA\u001fa@x\u001f2026-01-01T00:00:00Z\u001f2026-01-01T00:00:00Z\u001fmain\u001fone\0";

        var commits = GitLogParser.Parse(output);

        Assert.Equal(["two", "one"], commits.Select(c => c.Subject));
        Assert.All(commits, c => Assert.Empty(c.Files));
    }

    [Fact]
    public void Empty_output_yields_no_commits() => Assert.Empty(GitLogParser.Parse(string.Empty));
}

/// <summary>Unit tests for <see cref="GitStatusParser"/> on hand-written <c>git status --porcelain=v2 -z</c> output.</summary>
public sealed class GitStatusParserTests
{
    /// <summary>Modification time the fake lookup returns for files that exist.</summary>
    private static readonly DateTimeOffset FileTime = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Parses_all_entry_types()
    {
        var output =
            "# branch.oid b93a51ab0ab01551ca7cdec24e75efe9bf19d6b2\0" +
            "# branch.head feat\0" +
            "# branch.upstream origin/feat\0" +
            "# branch.ab +1 -0\0" +
            "1 .D N... 100644 100644 000000 8835708 8835708 gone.dat\0" +
            "2 R. N... 100644 100644 100644 f9d9a01 f9d9a01 R100 new name.txt\0old name.txt\0" +
            "1 MM N... 100644 100644 100644 3e75765 c1a7792 n.txt\0" +
            "u UU N... 100644 100644 100644 100644 aaaaaaa bbbbbbb ccccccc conflict.txt\0" +
            "? d/e/deep.txt\0" +
            "! ignored.log\0";

        var status = GitStatusParser.Parse(output, path => path == "gone.dat" ? null : FileTime);

        Assert.Equal("feat", status.CurrentBranch);
        Assert.Equal("b93a51ab0ab01551ca7cdec24e75efe9bf19d6b2", status.HeadSha);
        Assert.Equal(
            [
                new WorkingTreeEntry("gone.dat", WorkingTreeArea.Unstaged, FileChangeKind.Deleted, null, null),
                new WorkingTreeEntry("new name.txt", WorkingTreeArea.Staged, FileChangeKind.Renamed, "old name.txt", FileTime),
                new WorkingTreeEntry("n.txt", WorkingTreeArea.Staged, FileChangeKind.Modified, null, FileTime),
                new WorkingTreeEntry("n.txt", WorkingTreeArea.Unstaged, FileChangeKind.Modified, null, FileTime),
                new WorkingTreeEntry("conflict.txt", WorkingTreeArea.Conflicted, FileChangeKind.Unmerged, null, FileTime),
                new WorkingTreeEntry("d/e/deep.txt", WorkingTreeArea.Untracked, FileChangeKind.Untracked, null, FileTime),
            ],
            status.Entries);
    }

    [Fact]
    public void Rename_with_unstaged_modification_keeps_old_path_only_on_the_rename()
    {
        var output = "# branch.oid abc\0# branch.head main\0" +
            "2 RM N... 100644 100644 100644 f9d9a01 f9d9a01 R100 b.txt\0a.txt\0";

        var status = GitStatusParser.Parse(output, _ => null);

        Assert.Equal(
            [
                new WorkingTreeEntry("b.txt", WorkingTreeArea.Staged, FileChangeKind.Renamed, "a.txt", null),
                new WorkingTreeEntry("b.txt", WorkingTreeArea.Unstaged, FileChangeKind.Modified, null, null),
            ],
            status.Entries);
    }

    [Fact]
    public void Detached_head_has_no_branch()
    {
        var status = GitStatusParser.Parse("# branch.oid abc\0# branch.head (detached)\0", _ => null);

        Assert.Null(status.CurrentBranch);
        Assert.Equal("abc", status.HeadSha);
    }

    [Fact]
    public void Initial_repository_has_no_head_or_branch()
    {
        var status = GitStatusParser.Parse("# branch.oid (initial)\0# branch.head main\0? new.txt\0", _ => null);

        Assert.Null(status.CurrentBranch);
        Assert.Null(status.HeadSha);
        Assert.Single(status.Entries);
    }
}

/// <summary>Unit tests for <see cref="GitRefParser"/> on hand-written <c>for-each-ref</c> and <c>git remote</c> output.</summary>
public sealed class GitRefParserTests
{
    [Fact]
    public void Parses_track_states()
    {
        var output =
            "main\u001forigin/main\u001f[ahead 2, behind 1]\u001f2026-12-17T09:09:07+01:00\u001fme@example.com\0\n" +
            "ahead\u001forigin/ahead\u001f[ahead 1]\u001f2026-12-17T09:09:07+01:00\u001fme@example.com\0\n" +
            "behind\u001forigin/behind\u001f[behind 3]\u001f2026-12-17T09:09:07+01:00\u001fme@example.com\0\n" +
            "gone\u001forigin/gone\u001f[gone]\u001f2026-12-17T09:09:07+01:00\u001fme@example.com\0\n" +
            "local/only\u001f\u001f\u001f2026-12-17T09:09:07+01:00\u001fme@example.com\0\n";

        var branches = GitRefParser.ParseBranches(output);

        var date = new DateTimeOffset(2026, 12, 17, 9, 9, 7, TimeSpan.FromHours(1));
        Assert.Equal(
            [
                new BranchStatus("main", "origin/main", 2, 1, false, date, "me@example.com"),
                new BranchStatus("ahead", "origin/ahead", 1, 0, false, date, "me@example.com"),
                new BranchStatus("behind", "origin/behind", 0, 3, false, date, "me@example.com"),
                new BranchStatus("gone", "origin/gone", 0, 0, true, date, "me@example.com"),
                new BranchStatus("local/only", null, 0, 0, false, date, "me@example.com"),
            ],
            branches);
    }

    [Fact]
    public void Parses_remotes() =>
        Assert.Equal(["origin", "upstream"], GitRefParser.ParseRemotes("origin\nupstream\n"));

    [Fact]
    public void Empty_output_yields_nothing()
    {
        Assert.Empty(GitRefParser.ParseBranches(string.Empty));
        Assert.Empty(GitRefParser.ParseRemotes(string.Empty));
    }
}

/// <summary>Unit tests for <see cref="GitStashParser"/> on hand-written <c>git stash list -z</c> output.</summary>
public sealed class GitStashParserTests
{
    [Fact]
    public void Parses_index_date_message_and_branch()
    {
        var output =
            "stash@{0}\u001f2026-12-17T09:09:08+01:00\u001fOn feat: custom: msg\0" +
            "stash@{1}\u001f2026-12-17T09:09:07+01:00\u001fWIP on main: b93a51a empty\0" +
            "stash@{2}\u001f2026-12-17T09:09:06+01:00\u001fWIP on (no branch): b93a51a detached\0";

        var stashes = GitStashParser.Parse(output);

        Assert.Equal(
            [
                new Stash(0, "On feat: custom: msg", new DateTimeOffset(2026, 12, 17, 9, 9, 8, TimeSpan.FromHours(1)), "feat"),
                new Stash(1, "WIP on main: b93a51a empty", new DateTimeOffset(2026, 12, 17, 9, 9, 7, TimeSpan.FromHours(1)), "main"),
                new Stash(2, "WIP on (no branch): b93a51a detached", new DateTimeOffset(2026, 12, 17, 9, 9, 6, TimeSpan.FromHours(1)), null),
            ],
            stashes);
    }

    [Fact]
    public void Empty_output_yields_no_stashes() => Assert.Empty(GitStashParser.Parse(string.Empty));
}

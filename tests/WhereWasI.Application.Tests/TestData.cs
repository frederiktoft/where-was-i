using WhereWasI.Application.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Application.Tests;

/// <summary>
/// Builders for Application test data around a fixed scan time (2026-12-17 12:00 UTC): repositories, commits,
/// working tree entries, snapshots and scan results. Defaults describe a clean repository with an origin remote.
/// </summary>
internal static class TestData
{
    /// <summary>The user's e-mail; <see cref="Scan"/> uses it as the identity.</summary>
    public const string Me = "me@example.com";
    /// <summary>Another author's e-mail.</summary>
    public const string Colleague = "colleague@example.com";

    /// <summary>The scan time every snapshot and result uses.</summary>
    public static readonly DateTimeOffset ScannedAt = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    /// <summary>The scanned range: seven days before <see cref="ScannedAt"/> until one day after.</summary>
    public static readonly DateRange Week = new(ScannedAt.AddDays(-7), ScannedAt.AddDays(1));

    /// <summary>A repository named <paramref name="name"/> under <c>C:\src</c>.</summary>
    public static RepositoryInfo Repo(string name) => new(name, $@"C:\src\{name}");

    /// <summary>A commit touching one file (+3 -1), by the user unless <paramref name="email"/> says otherwise.</summary>
    public static Commit Commit(string sha, DateTimeOffset authorDate, string email = Me, string subject = "Change", string? branch = "main") =>
        new(sha, "Someone", email, authorDate, authorDate, subject, branch, [new FileChange("src/a.cs", FileChangeKind.Modified, null, 3, 1)]);

    /// <summary>An uncommitted change to <paramref name="path"/> in <paramref name="area"/>.</summary>
    public static WorkingTreeEntry Entry(string path, WorkingTreeArea area, DateTimeOffset? modified, FileChangeKind kind = FileChangeKind.Modified) =>
        new(path, area, kind, null, modified);

    /// <summary>
    /// A snapshot with everything optional: by default no commits or changes, branch <c>main</c> tracking
    /// <c>origin/main</c> with nothing ahead, and an <c>origin</c> remote.
    /// </summary>
    public static RepositorySnapshot Snapshot(
        RepositoryInfo repo,
        IReadOnlyList<Commit>? commits = null,
        IReadOnlyList<Commit>? unpushed = null,
        IReadOnlyList<WorkingTreeEntry>? entries = null,
        IReadOnlyList<BranchStatus>? branches = null,
        IReadOnlyList<string>? remotes = null,
        IReadOnlyList<Stash>? stashes = null,
        string? currentBranch = "main",
        string? headSha = "abc") =>
        new(
            repo,
            new WorkingTreeStatus(currentBranch, headSha, entries ?? []),
            new RepositoryRefs(branches ?? [new BranchStatus("main", "origin/main", 0, 0, false, null)], remotes ?? ["origin"]),
            commits ?? [],
            unpushed ?? [],
            stashes ?? [],
            ScannedAt);

    /// <summary>A scan result over <see cref="Week"/> with <see cref="Me"/> as the identity.</summary>
    public static ScanResult Scan(params RepositorySnapshot[] snapshots) =>
        new(snapshots, new AuthorIdentity([Me]), Week, ScannedAt);
}

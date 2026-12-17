using WhereWasI.Application.Scanning;
using WhereWasI.Domain;

namespace WhereWasI.Application.Tests;

internal static class TestData
{
    public const string Me = "me@example.com";
    public const string Colleague = "colleague@example.com";

    public static readonly DateTimeOffset ScannedAt = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    public static readonly DateRange Week = new(ScannedAt.AddDays(-7), ScannedAt.AddDays(1));

    public static RepositoryInfo Repo(string name) => new(name, $@"C:\src\{name}");

    public static Commit Commit(string sha, DateTimeOffset authorDate, string email = Me, string subject = "Change", string? branch = "main") =>
        new(sha, "Someone", email, authorDate, authorDate, subject, branch, [new FileChange("src/a.cs", FileChangeKind.Modified, null, 3, 1)]);

    public static WorkingTreeEntry Entry(string path, WorkingTreeArea area, DateTimeOffset? modified, FileChangeKind kind = FileChangeKind.Modified) =>
        new(path, area, kind, null, modified);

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

    public static ScanResult Scan(params RepositorySnapshot[] snapshots) =>
        new(snapshots, new AuthorIdentity([Me]), Week, ScannedAt);
}

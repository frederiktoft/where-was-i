using Microsoft.Extensions.Time.Testing;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation.Tests;

internal sealed class FakeScanner : IActivityScanner
{
    public List<ScanRequest> Requests { get; } = [];

    public Func<ScanRequest, ScanResult> Result { get; set; } = TestData.Scan;

    public Task<ScanResult> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(Result(request));
    }
}

internal sealed class FakeSettingsStore(AppSettings settings) : ISettingsStore
{
    public AppSettings Current { get; private set; } = settings;

    public int SaveCount { get; private set; }

    public Exception? LoadError { get; set; }

    public Task<AppSettings> LoadAsync(CancellationToken cancellationToken) =>
        LoadError is null ? Task.FromResult(Current) : Task.FromException<AppSettings>(LoadError);

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        Current = settings;
        SaveCount++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeFolderPicker(string? folder) : IFolderPicker
{
    public string? PickFolder() => folder;
}

internal static class TestData
{
    public const string MyEmail = "me@example.com";

    /// <summary>UTC+1 without daylight saving, so expected ranges do not depend on the machine.</summary>
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("Test+1", TimeSpan.FromHours(1), "Test+1", "Test+1");

    /// <summary>2026-12-17 15:30 local time.</summary>
    public static FakeTimeProvider Clock()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 17, 14, 30, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(Zone);
        return clock;
    }

    public static DateTimeOffset Local(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(1));

    public static readonly RepositoryInfo Alpha = new("alpha", @"C:\src\alpha");
    public static readonly RepositoryInfo Beta = new("beta", @"C:\src\beta");

    public static ScanResult Scan(ScanRequest request)
    {
        var scannedAt = Local(17, 15, 30);
        var alpha = new RepositorySnapshot(
            Alpha,
            new WorkingTreeStatus("main", "abc", [new WorkingTreeEntry("src/Program.cs", WorkingTreeArea.Unstaged, FileChangeKind.Modified, null, Local(17, 14))]),
            new RepositoryRefs([new BranchStatus("main", "origin/main", 0, 0, false, Local(17, 10))], ["origin"]),
            [
                Commit("a1", MyEmail, Local(17, 10), "Add timeline", [new FileChange("src/Timeline.cs", FileChangeKind.Added, null, 40, 0)]),
                Commit("a2", "someone@example.com", Local(16, 9), "Colleague's fix", []),
            ],
            [],
            [new Stash(0, "WIP on main: experiment", Local(16, 18), "main")],
            scannedAt);
        var beta = RepositorySnapshot.Failed(Beta, scannedAt, "not a git repository");
        return new ScanResult([alpha, beta], new AuthorIdentity([MyEmail]), request.Range, scannedAt);
    }

    private static Commit Commit(string sha, string email, DateTimeOffset date, string subject, IReadOnlyList<FileChange> files) =>
        new(sha, email.Split('@')[0], email, date, date, subject, "main", files);
}

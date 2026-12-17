using Microsoft.Extensions.Time.Testing;
using WhereWasI.Application.Abstractions;
using WhereWasI.Application.Scanning;
using WhereWasI.Domain;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation.Tests;

/// <summary>An <see cref="IActivityScanner"/> that records requests and returns a canned result synchronously.</summary>
internal sealed class FakeScanner : IActivityScanner
{
    /// <summary>Every request received, in order; used to assert whether and with which range a scan ran.</summary>
    public List<ScanRequest> Requests { get; } = [];

    /// <summary>Produces the result for a request; defaults to <see cref="TestData.Scan"/>. Throw from it to simulate a failing scan.</summary>
    public Func<ScanRequest, ScanResult> Result { get; set; } = TestData.Scan;

    /// <summary>When set, used instead of <see cref="Result"/>, so a test can hold a scan open and finish it later.</summary>
    public Func<ScanRequest, Task<ScanResult>>? AsyncResult { get; set; }

    /// <summary>Records the request and returns <see cref="AsyncResult"/> or <see cref="Result"/> without reporting progress.</summary>
    public Task<ScanResult> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return AsyncResult is { } asyncResult ? asyncResult(request) : Task.FromResult(Result(request));
    }
}

/// <summary>An in-memory <see cref="ISettingsStore"/> that can simulate a load failure.</summary>
/// <param name="settings">The settings returned by the first load.</param>
internal sealed class FakeSettingsStore(AppSettings settings) : ISettingsStore
{
    /// <summary>The stored settings: the initial ones, or the last saved.</summary>
    public AppSettings Current { get; private set; } = settings;

    /// <summary>How many times <see cref="SaveAsync"/> was called.</summary>
    public int SaveCount { get; private set; }

    /// <summary>When set, <see cref="LoadAsync"/> fails with this exception (e.g. a corrupt settings file).</summary>
    public Exception? LoadError { get; set; }

    /// <summary>Returns <see cref="Current"/>, or a faulted task when <see cref="LoadError"/> is set.</summary>
    public Task<AppSettings> LoadAsync(CancellationToken cancellationToken) =>
        LoadError is null ? Task.FromResult(Current) : Task.FromException<AppSettings>(LoadError);

    /// <summary>Stores the settings in <see cref="Current"/> and counts the call.</summary>
    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        Current = settings;
        SaveCount++;
        return Task.CompletedTask;
    }
}

/// <summary>An <see cref="IFolderPicker"/> that always "picks" the same folder.</summary>
/// <param name="folder">The folder to return; null simulates a cancelled dialog.</param>
internal sealed class FakeFolderPicker(string? folder) : IFolderPicker
{
    /// <summary>Returns the folder given to the constructor.</summary>
    public string? PickFolder() => folder;
}

/// <summary>
/// Shared fixtures: a fixed clock and time zone, and a scan with one healthy repository (commits by you
/// and a colleague, an unstaged change, a stash) and one failed repository.
/// </summary>
internal static class TestData
{
    /// <summary>The e-mail treated as "you" in <see cref="Scan"/>.</summary>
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

    /// <summary>A moment in December 2026 in <see cref="Zone"/> (UTC+1).</summary>
    public static DateTimeOffset Local(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(1));

    /// <summary>The healthy repository in <see cref="Scan"/>.</summary>
    public static readonly RepositoryInfo Alpha = new("alpha", @"C:\src\alpha");

    /// <summary>The repository whose scan fails in <see cref="Scan"/>.</summary>
    public static readonly RepositoryInfo Beta = new("beta", @"C:\src\beta");

    /// <summary>
    /// A scan for the requested range: "alpha" has your commit (17 Dec), a colleague's commit (16 Dec),
    /// an unstaged change (17 Dec) and a stash (16 Dec); "beta" failed with "not a git repository".
    /// </summary>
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

    /// <summary>A commit on "main" with the same author and commit date; the author name is the e-mail's local part.</summary>
    private static Commit Commit(string sha, string email, DateTimeOffset date, string subject, IReadOnlyList<FileChange> files) =>
        new(sha, email.Split('@')[0], email, date, date, subject, "main", files);
}

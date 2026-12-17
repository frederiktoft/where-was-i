using Spectre.Console;
using WhereWasI.Application.Scanning;
using WhereWasI.Application.Timelines;
using WhereWasI.Domain;

namespace WhereWasI.Cli.Tests;

/// <summary>
/// Builders for CLI test data around a fixed scan time (2026-12-17 12:00 UTC), plus a console that renders to a
/// string. Timelines are built with the real <see cref="TimelineBuilder"/>, as the commands do.
/// </summary>
internal static class TestData
{
    /// <summary>The user's e-mail; <see cref="Scan"/> uses it as the identity.</summary>
    public const string Me = "me@example.com";

    /// <summary>Another author's e-mail.</summary>
    public const string Colleague = "colleague@example.com";

    /// <summary>The scan time every snapshot and result uses.</summary>
    public static readonly DateTimeOffset ScannedAt = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    /// <summary>09:00 UTC on the day before the scan; events in tests are placed relative to it.</summary>
    public static readonly DateTimeOffset Nine = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The scanned range: seven days before <see cref="ScannedAt"/> until one day after.</summary>
    public static readonly DateRange Week = new(ScannedAt.AddDays(-7), ScannedAt.AddDays(1));

    /// <summary>A fixed UTC+1 zone without daylight saving, to check that output converts times to the given zone.</summary>
    public static readonly TimeZoneInfo PlusOne = TimeZoneInfo.CreateCustomTimeZone("Test+1", TimeSpan.FromHours(1), "Test+1", "Test+1");

    /// <summary>A repository named <paramref name="name"/> under <c>C:\src</c>.</summary>
    public static RepositoryInfo Repo(string name) => new(name, $@"C:\src\{name}");

    /// <summary>A commit touching one file (+3 -1), by the user unless <paramref name="email"/> says otherwise.</summary>
    public static Commit Commit(string sha, DateTimeOffset authorDate, string subject = "Change", string? branch = "main", string email = Me) =>
        new(sha, "Someone", email, authorDate, authorDate, subject, branch, [new FileChange("src/a.cs", FileChangeKind.Modified, null, 3, 1)]);

    /// <summary>A HEAD reflog entry; the message defaults to a branch switch.</summary>
    public static ReflogEntry Reflog(string sha, DateTimeOffset timestamp, ReflogAction action = ReflogAction.Checkout, string message = "checkout: moving from main to feature") =>
        new(sha, timestamp, action, message);

    /// <summary>
    /// A snapshot of a clean repository on <paramref name="currentBranch"/> tracking an <c>origin</c> remote, with
    /// the given commits (all pushed), uncommitted changes and reflog entries.
    /// </summary>
    public static RepositorySnapshot Snapshot(
        RepositoryInfo repo,
        IReadOnlyList<Commit>? commits = null,
        IReadOnlyList<WorkingTreeEntry>? entries = null,
        IReadOnlyList<ReflogEntry>? reflog = null,
        string? currentBranch = "main") =>
        new(
            repo,
            new WorkingTreeStatus(currentBranch, "abc", entries ?? []),
            new RepositoryRefs([new BranchStatus("main", "origin/main", 0, 0, false, null)], ["origin"]),
            commits ?? [],
            [],
            [],
            ScannedAt)
        {
            Reflog = reflog ?? [],
        };

    /// <summary>A scan result over <see cref="Week"/> with <see cref="Me"/> as the identity.</summary>
    public static ScanResult Scan(params RepositorySnapshot[] snapshots) => new(snapshots, new AuthorIdentity([Me]), Week, ScannedAt);

    /// <summary>Builds the timeline of <paramref name="scan"/> in UTC with <paramref name="query"/> (default: only mine, no filters).</summary>
    public static Timeline TimelineOf(ScanResult scan, TimelineQuery? query = null) =>
        TimelineBuilder.Build(scan, query ?? new TimelineQuery(), TimeZoneInfo.Utc);

    /// <summary>
    /// Runs <paramref name="render"/> against a console without colors or ANSI codes, 1000 columns wide like
    /// redirected output, and returns what it wrote.
    /// </summary>
    /// <remarks>
    /// Spectre.Console's default enrichers detect CI environments and turn ANSI codes back on (on GitHub Actions,
    /// for example), so they are disabled to get the same plain output everywhere.
    /// </remarks>
    public static string Render(Action<IAnsiConsole> render)
    {
        using var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(writer),
            Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false },
        });
        console.Profile.Width = 1000;
        render(console);
        return writer.ToString();
    }
}

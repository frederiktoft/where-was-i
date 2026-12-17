using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Application.Scanning;

/// <summary>What to scan: the root folders, the period, who counts as "me", and how to search and parallelize.</summary>
/// <param name="RootFolders">Folders to search for repositories.</param>
/// <param name="Range">Period to read commits for; uncommitted changes and stashes are always read.</param>
/// <param name="AdditionalEmails">E-mails that count as the user's, besides <c>user.email</c> from git config.</param>
/// <param name="Discovery">How deep to search and which folder names to skip.</param>
/// <param name="MaxParallelism">How many repositories to scan at once; values below 1 are treated as 1.</param>
public sealed record ScanRequest(
    IReadOnlyList<string> RootFolders,
    DateRange Range,
    IReadOnlyList<string> AdditionalEmails,
    DiscoveryOptions Discovery,
    int MaxParallelism)
{
    /// <summary>Builds a request from the saved settings, which is how both front ends start a scan.</summary>
    /// <param name="settings">The settings to take folders, e-mails, discovery options and parallelism from.</param>
    /// <param name="range">The period to scan.</param>
    /// <returns>The request.</returns>
    public static ScanRequest FromSettings(AppSettings settings, DateRange range) =>
        new(
            settings.RootFolders,
            range,
            settings.AdditionalEmails,
            new DiscoveryOptions(settings.DiscoveryMaxDepth, settings.ExcludedFolderNames),
            settings.MaxParallelism);
}

/// <summary>
/// The outcome of a scan. Pass it to <see cref="Timelines.TimelineBuilder"/> and
/// <see cref="Overview.RepositoryOverviewBuilder"/>; both work from it without touching git again.
/// </summary>
/// <param name="Snapshots">One snapshot per repository found, ordered by repository name; failed repositories included.</param>
/// <param name="Identity">The e-mails that count as the user's.</param>
/// <param name="Range">The period that was scanned.</param>
/// <param name="ScannedAt">When the scan started.</param>
public sealed record ScanResult(
    IReadOnlyList<RepositorySnapshot> Snapshots,
    AuthorIdentity Identity,
    DateRange Range,
    DateTimeOffset ScannedAt);

/// <summary>Progress of a running scan, reported once after discovery and once per finished repository.</summary>
/// <param name="Completed">Repositories finished so far.</param>
/// <param name="Total">Repositories found.</param>
/// <param name="Repository">The repository just finished, or null for the first report after discovery.</param>
public sealed record ScanProgress(int Completed, int Total, string? Repository);

/// <summary>
/// The main use case: discovers repositories and collects a snapshot of each. Failures in one repository do not
/// stop the scan.
/// </summary>
public interface IActivityScanner
{
    /// <summary>Scans every repository below the requested root folders.</summary>
    /// <param name="request">What to scan.</param>
    /// <param name="progress">Receives progress reports, possibly from worker threads; null for none.</param>
    /// <param name="cancellationToken">Stops the scan; running git processes are killed.</param>
    /// <returns>The snapshots and the identity used.</returns>
    /// <exception cref="OperationCanceledException">The scan was cancelled.</exception>
    Task<ScanResult> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken cancellationToken);
}

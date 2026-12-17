using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Application.Scanning;

public sealed record ScanRequest(
    IReadOnlyList<string> RootFolders,
    DateRange Range,
    IReadOnlyList<string> AdditionalEmails,
    DiscoveryOptions Discovery,
    int MaxParallelism)
{
    public static ScanRequest FromSettings(AppSettings settings, DateRange range) =>
        new(
            settings.RootFolders,
            range,
            settings.AdditionalEmails,
            new DiscoveryOptions(settings.DiscoveryMaxDepth, settings.ExcludedFolderNames),
            settings.MaxParallelism);
}

/// <summary>Snapshots are ordered by repository name.</summary>
public sealed record ScanResult(
    IReadOnlyList<RepositorySnapshot> Snapshots,
    AuthorIdentity Identity,
    DateRange Range,
    DateTimeOffset ScannedAt);

/// <param name="Repository">The repository just finished, or null before the first one completes.</param>
public sealed record ScanProgress(int Completed, int Total, string? Repository);

/// <summary>Discovers repositories and collects a snapshot of each. Failures in one repository do not stop the scan.</summary>
public interface IActivityScanner
{
    Task<ScanResult> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken cancellationToken);
}

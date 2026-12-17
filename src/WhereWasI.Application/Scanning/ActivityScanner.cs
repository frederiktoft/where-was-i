using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Application.Scanning;

/// <summary>
/// Default <see cref="IActivityScanner"/>: discovers repositories, resolves the user's identity, then reads each
/// repository through the git ports into a <see cref="RepositorySnapshot"/>.
/// </summary>
/// <remarks>
/// Repositories are scanned in parallel (bounded by <see cref="ScanRequest.MaxParallelism"/>); the git calls for
/// one repository run one after another. A failure in one repository becomes a failed snapshot instead of
/// stopping the scan. Cancellation is the only exception that propagates.
/// </remarks>
/// <param name="discovery">Finds the repositories below the root folders.</param>
/// <param name="workingTreeReader">Reads uncommitted changes.</param>
/// <param name="branchReader">Reads branches, tracking state and remotes.</param>
/// <param name="historyReader">Reads commits, unpushed commits and stashes.</param>
/// <param name="reflogReader">Reads branch switches, rebases and other HEAD reflog entries.</param>
/// <param name="identityReader">Reads the e-mails configured in git.</param>
/// <param name="timeProvider">Supplies the scan time.</param>
internal sealed class ActivityScanner(
    IRepositoryDiscovery discovery,
    IWorkingTreeReader workingTreeReader,
    IBranchReader branchReader,
    IGitHistoryReader historyReader,
    IReflogReader reflogReader,
    IGitIdentityReader identityReader,
    TimeProvider timeProvider) : IActivityScanner
{
    /// <inheritdoc />
    public async Task<ScanResult> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        var scannedAt = timeProvider.GetUtcNow();
        var repositories = await discovery.DiscoverAsync(request.RootFolders, request.Discovery, cancellationToken);
        progress?.Report(new ScanProgress(0, repositories.Count, null));

        var configuredEmails = await identityReader.GetConfiguredEmailsAsync(repositories, cancellationToken);
        var identity = new AuthorIdentity(configuredEmails.Concat(request.AdditionalEmails));

        var snapshots = new RepositorySnapshot[repositories.Count];
        var completed = 0;
        var progressLock = new Lock();
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, request.MaxParallelism),
            CancellationToken = cancellationToken,
        };

        // Snapshots are written by index so the result does not depend on completion order; progress is reported
        // under a lock so counts arrive in order.
        await Parallel.ForEachAsync(Enumerable.Range(0, repositories.Count), options, async (index, token) =>
        {
            var repository = repositories[index];
            snapshots[index] = await ScanRepositoryAsync(repository, request.Range, scannedAt, token);
            lock (progressLock)
            {
                completed++;
                progress?.Report(new ScanProgress(completed, repositories.Count, repository.Name));
            }
        });

        var ordered = snapshots.OrderBy(s => s.Repository.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return new ScanResult(ordered, identity, request.Range, scannedAt);
    }

    /// <summary>Reads one repository into a snapshot, turning any failure other than cancellation into a failed snapshot.</summary>
    /// <param name="repository">The repository to read.</param>
    /// <param name="range">The period to read commits and reflog entries for.</param>
    /// <param name="scannedAt">The scan time, stored on the snapshot.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>The snapshot, or a failed snapshot carrying the error message.</returns>
    /// <remarks>
    /// Unpushed commits are only read when the repository has remotes: without one, every commit would count. The
    /// reflog is optional: if it cannot be read, the snapshot has no reflog entries instead of failing as a whole.
    /// </remarks>
    private async Task<RepositorySnapshot> ScanRepositoryAsync(
        RepositoryInfo repository, DateRange range, DateTimeOffset scannedAt, CancellationToken cancellationToken)
    {
        try
        {
            var workingTree = await workingTreeReader.GetStatusAsync(repository, cancellationToken);
            var refs = await branchReader.GetRefsAsync(repository, cancellationToken);
            var commits = await historyReader.GetCommitsAsync(repository, range, cancellationToken);
            var unpushed = refs.Remotes.Count > 0
                ? await historyReader.GetUnpushedCommitsAsync(repository, cancellationToken)
                : [];
            var stashes = await historyReader.GetStashesAsync(repository, cancellationToken);
            var reflog = await ReadReflogAsync(repository, range, cancellationToken);

            return new RepositorySnapshot(repository, workingTree, refs, commits, unpushed, stashes, scannedAt) { Reflog = reflog };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return RepositorySnapshot.Failed(repository, scannedAt, ex.Message);
        }
    }

    /// <summary>Reads a repository's reflog for a period, or nothing when it cannot be read.</summary>
    /// <param name="repository">The repository.</param>
    /// <param name="range">The period.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>The entries; empty when reading or parsing the reflog fails.</returns>
    private async Task<IReadOnlyList<ReflogEntry>> ReadReflogAsync(RepositoryInfo repository, DateRange range, CancellationToken cancellationToken)
    {
        try
        {
            return await reflogReader.GetReflogAsync(repository, range, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return [];
        }
    }
}

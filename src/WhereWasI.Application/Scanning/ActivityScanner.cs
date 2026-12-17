using WhereWasI.Application.Abstractions;
using WhereWasI.Domain;

namespace WhereWasI.Application.Scanning;

internal sealed class ActivityScanner(
    IRepositoryDiscovery discovery,
    IWorkingTreeReader workingTreeReader,
    IBranchReader branchReader,
    IGitHistoryReader historyReader,
    IGitIdentityReader identityReader,
    TimeProvider timeProvider) : IActivityScanner
{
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

            return new RepositorySnapshot(repository, workingTree, refs, commits, unpushed, stashes, scannedAt);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return RepositorySnapshot.Failed(repository, scannedAt, ex.Message);
        }
    }
}

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WhereWasI.Application.Overview;
using WhereWasI.Application.Scanning;

namespace WhereWasI.Presentation.Overview;

/// <summary>
/// The repository list beside the timeline: per-repository state and work at risk (unpushed commits,
/// missing upstreams, stashes, scan failures). Refreshed by <see cref="MainViewModel"/> after each scan.
/// </summary>
/// <remarks>Unlike the timeline it has no filters: it always shows every scanned repository.</remarks>
public sealed partial class OverviewViewModel : ObservableObject
{
    /// <summary>Clock used to render each row's "last activity" relative to the moment the scan is applied.</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates an empty overview; rows appear after the first <see cref="SetScan"/>.</summary>
    /// <param name="timeProvider">Clock for the relative "last activity" texts.</param>
    public OverviewViewModel(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// One row per scanned repository, most recently active first (ordering comes from
    /// <see cref="RepositoryOverviewBuilder"/>). Replaced as a whole on each scan.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<RepositoryRowViewModel> Rows { get; private set; } = [];

    /// <summary>Header line under "Repositories", e.g. "12 repositories · 3 need attention".</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>Rebuilds <see cref="Rows"/> and <see cref="Summary"/> from a completed scan.</summary>
    /// <param name="scan">The scan to show; a repository "needs attention" when it has at least one warning.</param>
    public void SetScan(ScanResult scan)
    {
        var now = _timeProvider.GetUtcNow();
        Rows = RepositoryOverviewBuilder.BuildAll(scan).Select(o => RepositoryRowViewModel.From(o, now)).ToList();
        var attention = Rows.Count(r => r.HasWarnings);
        Summary = string.Create(
            CultureInfo.InvariantCulture,
            $"{Rows.Count} {(Rows.Count == 1 ? "repository" : "repositories")} · {attention} need attention");
    }
}

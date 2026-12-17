using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WhereWasI.Application.Overview;
using WhereWasI.Application.Scanning;

namespace WhereWasI.Presentation.Overview;

/// <summary>Per-repository state and work at risk.</summary>
public sealed partial class OverviewViewModel : ObservableObject
{
    private readonly TimeProvider _timeProvider;

    public OverviewViewModel(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    [ObservableProperty]
    public partial IReadOnlyList<RepositoryRowViewModel> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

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

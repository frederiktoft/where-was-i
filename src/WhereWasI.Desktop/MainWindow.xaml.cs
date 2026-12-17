using System.Windows;
using WhereWasI.Presentation;

namespace WhereWasI.Desktop;

/// <summary>
/// The main window: toolbar, repository list, timeline, empty state and settings page. All behavior
/// lives in <see cref="MainViewModel"/>; this code-behind only sets the data context.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Creates the window bound to <paramref name="viewModel"/>. Resolved from the host's service provider.</summary>
    /// <param name="viewModel">The root view model, used as the data context of the whole window.</param>
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}

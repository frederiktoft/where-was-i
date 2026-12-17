using System.Windows.Controls;

namespace WhereWasI.Desktop;

/// <summary>
/// The settings page, shown inside <see cref="MainWindow"/> in place of the activity view. Its data
/// context is a <see cref="Presentation.Settings.SettingsViewModel"/>; there is no code-behind logic.
/// </summary>
public partial class SettingsView : UserControl
{
    /// <summary>Creates the view. The data context is set by the parent through a binding.</summary>
    public SettingsView()
    {
        InitializeComponent();
    }
}

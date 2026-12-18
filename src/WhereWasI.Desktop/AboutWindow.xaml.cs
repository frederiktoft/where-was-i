using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;
using WhereWasI.Presentation.About;

namespace WhereWasI.Desktop;

/// <summary>The About box. Shown modally by <see cref="WpfAboutDialog"/>; the Close button and Esc close it.</summary>
public partial class AboutWindow : Window
{
    /// <summary>Creates the window bound to <paramref name="info"/>.</summary>
    /// <param name="info">What to show.</param>
    public AboutWindow(AboutInfo info)
    {
        InitializeComponent();
        DataContext = info;
    }

    /// <summary>Opens the repository link in the default browser.</summary>
    /// <param name="sender">The hyperlink.</param>
    /// <param name="e">The link to open.</param>
    /// <remarks>
    /// A failure to start the browser (no default browser, for example) is shown in a message box instead of
    /// crashing the app.
    /// </remarks>
    private void OnRequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            MessageBox.Show(this, $"Could not open {e.Uri.AbsoluteUri}: {ex.Message}", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

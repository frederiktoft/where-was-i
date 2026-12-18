using System.Reflection;
using WhereWasI.Presentation.About;

namespace WhereWasI.Desktop;

/// <summary>WPF implementation of <see cref="IAboutDialog"/>, showing <see cref="AboutWindow"/> over the main window.</summary>
internal sealed class WpfAboutDialog : IAboutDialog
{
    /// <summary>Shows the About box modally, centred on the main window. Must be called on the UI thread.</summary>
    /// <param name="info">What to show.</param>
    public void Show(AboutInfo info) =>
        new AboutWindow(info) { Owner = System.Windows.Application.Current.MainWindow }.ShowDialog();

    /// <summary>Reads the About information from this app's assembly attributes.</summary>
    /// <returns>Version and commit from the informational version, the build date, repository URL and license from
    /// <see cref="AssemblyMetadataAttribute"/>s set in the project file, and the copyright.</returns>
    public static AboutInfo ReadInfo()
    {
        var assembly = typeof(WpfAboutDialog).Assembly;
        string? Metadata(string key) =>
            assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value;

        return AboutInfo.FromMetadata(
            assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            Metadata("BuildDate"),
            assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright,
            Metadata("RepositoryUrl"),
            Metadata("License"));
    }
}

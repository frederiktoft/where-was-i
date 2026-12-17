using Microsoft.Win32;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Desktop;

/// <summary>WPF implementation of <see cref="IFolderPicker"/>, using the native Windows folder dialog.</summary>
internal sealed class WpfFolderPicker : IFolderPicker
{
    /// <summary>Shows a modal folder dialog owned by the main window. Must be called on the UI thread.</summary>
    /// <returns>The chosen folder, or null when the user cancelled.</returns>
    public string? PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Choose a folder that contains git repositories" };
        return dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FolderName : null;
    }
}

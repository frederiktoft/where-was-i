using Microsoft.Win32;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Desktop;

internal sealed class WpfFolderPicker : IFolderPicker
{
    public string? PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Choose a folder that contains git repositories" };
        return dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FolderName : null;
    }
}

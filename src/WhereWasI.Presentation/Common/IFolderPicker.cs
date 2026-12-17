namespace WhereWasI.Presentation.Common;

/// <summary>
/// Lets the user choose a folder. Implemented by each front end, so view models can ask for a folder
/// without referencing a UI framework's dialogs.
/// </summary>
public interface IFolderPicker
{
    /// <summary>Shows a folder dialog and blocks until the user closes it.</summary>
    /// <returns>The chosen folder, or null when the user cancelled.</returns>
    string? PickFolder();
}

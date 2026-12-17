namespace WhereWasI.Presentation.Common;

/// <summary>Lets the user choose a folder. Implemented by each front end.</summary>
public interface IFolderPicker
{
    /// <returns>The chosen folder, or null when the user cancelled.</returns>
    string? PickFolder();
}

namespace WhereWasI.Presentation.Launching;

/// <summary>
/// Opens a repository folder in another program: the editor, a terminal or the file manager.
/// Implemented by each front end, so view models can open folders without starting processes themselves.
/// </summary>
/// <remarks>
/// Implementations report every expected failure (program not found, folder missing, process could not
/// start) as a <see cref="FolderLaunchException"/> whose message can be shown to the user as is.
/// </remarks>
public interface IFolderLauncher
{
    /// <summary>Opens <paramref name="folder"/> in the editor.</summary>
    /// <param name="folder">Full path of the folder to open.</param>
    /// <param name="editorCommand">
    /// The configured editor program (<see cref="Application.Abstractions.AppSettings.EditorCommand"/>);
    /// null or blank uses Visual Studio Code when it is on the PATH.
    /// </param>
    /// <exception cref="FolderLaunchException">The editor was not found or could not be started.</exception>
    void OpenInEditor(string folder, string? editorCommand);

    /// <summary>Opens a terminal whose current folder is <paramref name="folder"/>.</summary>
    /// <param name="folder">Full path of the folder to start in.</param>
    /// <exception cref="FolderLaunchException">No terminal was found or it could not be started.</exception>
    void OpenInTerminal(string folder);

    /// <summary>Shows <paramref name="folder"/> in the file manager.</summary>
    /// <param name="folder">Full path of the folder to show.</param>
    /// <exception cref="FolderLaunchException">The file manager could not be started.</exception>
    void ShowInExplorer(string folder);
}

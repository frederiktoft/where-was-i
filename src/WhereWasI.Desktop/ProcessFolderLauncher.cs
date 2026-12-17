using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using WhereWasI.Presentation.Launching;

namespace WhereWasI.Desktop;

/// <summary>
/// Windows implementation of <see cref="IFolderLauncher"/>: lets <see cref="LaunchCommandResolver"/> decide
/// what to run and starts it as a separate process, without a shell.
/// </summary>
/// <remarks>
/// The started programs are not tracked: they keep running when this application closes. Every failure is
/// turned into a <see cref="FolderLaunchException"/>, which the main window shows in its error banner.
/// </remarks>
/// <param name="resolver">Turns "open this folder in X" into a program path and arguments.</param>
internal sealed class ProcessFolderLauncher(LaunchCommandResolver resolver) : IFolderLauncher
{
    /// <inheritdoc />
    public void OpenInEditor(string folder, string? editorCommand) => Start(folder, () => resolver.Editor(folder, editorCommand));

    /// <inheritdoc />
    public void OpenInTerminal(string folder) => Start(folder, () => resolver.Terminal(folder));

    /// <inheritdoc />
    public void ShowInExplorer(string folder) => Start(folder, () => resolver.Explorer(folder));

    /// <summary>Checks that the folder still exists, resolves the command and starts it.</summary>
    /// <param name="folder">The folder being opened.</param>
    /// <param name="resolve">Produces the command; may throw <see cref="FolderLaunchException"/> itself.</param>
    /// <exception cref="FolderLaunchException">The folder is gone, nothing suitable was found, or the process could not start.</exception>
    private static void Start(string folder, Func<LaunchCommand> resolve)
    {
        if (!Directory.Exists(folder))
        {
            throw new FolderLaunchException($"The folder '{folder}' no longer exists.");
        }

        var command = resolve();
        var startInfo = new ProcessStartInfo(command.FileName, command.Arguments)
        {
            UseShellExecute = false,
            WorkingDirectory = command.WorkingDirectory,
        };

        try
        {
            using var process = Process.Start(startInfo);
        }
        catch (Win32Exception ex)
        {
            throw new FolderLaunchException($"Could not start '{command.FileName}': {ex.Message}", ex);
        }
    }
}

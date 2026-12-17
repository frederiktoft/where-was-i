namespace WhereWasI.Presentation.Launching;

/// <summary>
/// A fully resolved program start, produced by <see cref="LaunchCommandResolver"/> and run by a front end's
/// <see cref="IFolderLauncher"/> without a shell (e.g. <c>Process.Start</c> with <c>UseShellExecute = false</c>).
/// </summary>
/// <param name="FileName">Full path of the program to start (never a bare name that still needs a PATH search).</param>
/// <param name="Arguments">
/// The complete, already quoted argument string, passed to the program verbatim. Quoting depends on the
/// program (C runtime rules for most programs, cmd.exe rules for batch files), which is why it is not a list.
/// </param>
/// <param name="WorkingDirectory">
/// The folder the program starts in: normally the folder being opened; the batch file's own folder when a batch
/// file runs through cmd.exe.
/// </param>
public sealed record LaunchCommand(string FileName, string Arguments, string WorkingDirectory);

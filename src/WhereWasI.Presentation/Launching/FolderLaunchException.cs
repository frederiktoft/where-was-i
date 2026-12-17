namespace WhereWasI.Presentation.Launching;

/// <summary>
/// Thrown by <see cref="IFolderLauncher"/> and <see cref="LaunchCommandResolver"/> when a folder cannot be
/// opened. The message is meant for the user, e.g. "Visual Studio Code was not found on the PATH. …".
/// </summary>
public sealed class FolderLaunchException : Exception
{
    /// <summary>Creates the exception with a default message.</summary>
    public FolderLaunchException()
        : base("The folder could not be opened.")
    {
    }

    /// <summary>Creates the exception with a message for the user.</summary>
    /// <param name="message">What went wrong and, where possible, how to fix it.</param>
    public FolderLaunchException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message for the user and the underlying failure.</summary>
    /// <param name="message">What went wrong and, where possible, how to fix it.</param>
    /// <param name="innerException">The failure that caused it, e.g. the process start error.</param>
    public FolderLaunchException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

namespace WhereWasI.Application.Abstractions;

/// <summary>The user's saved preferences, shared by the desktop app and the command line.</summary>
/// <remarks>
/// An immutable record: change it with <c>with</c> expressions and save it through <see cref="ISettingsStore"/>.
/// Properties missing from a saved file keep the defaults below.
/// </remarks>
public sealed record AppSettings
{
    /// <summary>Folders that contain git repositories; each is searched recursively.</summary>
    public IReadOnlyList<string> RootFolders { get; init; } = [];

    /// <summary>E-mails that count as "me" in addition to <c>user.email</c> from git config.</summary>
    public IReadOnlyList<string> AdditionalEmails { get; init; } = [];

    /// <summary>How many folder levels below each root folder to search for repositories.</summary>
    public int DiscoveryMaxDepth { get; init; } = 4;

    /// <summary>Folder names that discovery never descends into: dependency, build output and tool folders.</summary>
    public IReadOnlyList<string> ExcludedFolderNames { get; init; } =
        ["node_modules", "bin", "obj", ".vs", ".idea", ".vscode", "packages", "dist", "build", "target", "out", ".venv", "venv"];

    /// <summary>Length of the default period in whole days, today included.</summary>
    public int DefaultDays { get; init; } = 7;

    /// <summary>How many repositories to scan at once; each scan runs a handful of git processes in sequence.</summary>
    public int MaxParallelism { get; init; } = Math.Max(2, Environment.ProcessorCount / 2);
}

/// <summary>Port: loads and saves <see cref="AppSettings"/>.</summary>
public interface ISettingsStore
{
    /// <summary>Loads the saved settings.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The saved settings, or defaults when nothing has been saved yet.</returns>
    /// <exception cref="InvalidDataException">The saved settings exist but cannot be read.</exception>
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Saves the settings, replacing any saved before.</summary>
    /// <param name="settings">The settings to save.</param>
    /// <param name="cancellationToken">Cancels writing; the previous settings then stay in place.</param>
    /// <returns>A task that completes when the settings are saved.</returns>
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken);
}

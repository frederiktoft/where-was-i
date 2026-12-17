namespace WhereWasI.Infrastructure.Settings;

/// <summary>
/// Decides where the settings file lives when no path is given: next to the executable for a portable copy,
/// otherwise in the user's application data folder. The desktop app and the CLI share this rule, so both
/// executables of a portable copy use the same file.
/// </summary>
/// <remarks>
/// A copy is portable when its folder holds a file named <see cref="PortableMarkerFileName"/> (any content) or
/// already holds <see cref="FileName"/>. There is no fallback when that folder is not writable: saving then fails
/// with an error the front ends already show.
/// </remarks>
public static class SettingsLocation
{
    /// <summary>The settings file's name, in either location.</summary>
    public const string FileName = "settings.json";

    /// <summary>The name of the marker file that makes the executable's folder hold the settings.</summary>
    public const string PortableMarkerFileName = "portable";

    /// <summary>
    /// The settings file for this process: <see cref="Resolve"/> applied to the executable's folder
    /// (<see cref="AppContext.BaseDirectory"/>, which is the exe's folder for a single-file app too) and the user's
    /// application data folder (<c>%APPDATA%</c> on Windows).
    /// </summary>
    public static string DefaultFilePath =>
        Resolve(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), File.Exists);

    /// <summary>Picks the settings file for an executable folder.</summary>
    /// <param name="appFolder">The folder the executable runs from.</param>
    /// <param name="appDataFolder">The user's application data folder.</param>
    /// <param name="fileExists">Tells whether a file exists at a full path.</param>
    /// <returns>
    /// <see cref="FileName"/> in <paramref name="appFolder"/> when that folder is portable; otherwise
    /// <c>WhereWasI\settings.json</c> in <paramref name="appDataFolder"/>.
    /// </returns>
    public static string Resolve(string appFolder, string appDataFolder, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(fileExists);

        var portable = Path.Combine(appFolder, FileName);
        return fileExists(Path.Combine(appFolder, PortableMarkerFileName)) || fileExists(portable)
            ? portable
            : Path.Combine(appDataFolder, "WhereWasI", FileName);
    }
}

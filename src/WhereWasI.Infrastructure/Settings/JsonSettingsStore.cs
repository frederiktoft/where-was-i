using System.Text.Json;
using WhereWasI.Application.Abstractions;

namespace WhereWasI.Infrastructure.Settings;

/// <summary>
/// <see cref="ISettingsStore"/> that keeps <see cref="AppSettings"/> as indented camelCase JSON in a single file.
/// </summary>
/// <remarks>
/// Saving writes a temporary file in the same folder and moves it over the target, so an interrupted save never
/// leaves a truncated settings file. There is no locking: concurrent saves resolve as last writer wins.
/// </remarks>
/// <param name="filePath">The settings file; it and its folder are created on the first save.</param>
internal sealed class JsonSettingsStore(string filePath) : ISettingsStore
{
    /// <summary>
    /// Web defaults (camelCase names, case-insensitive reading) with indentation, so the file is easy to edit by hand.
    /// </summary>
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// The default settings file: <c>WhereWasI\settings.json</c> in the user's application data folder
    /// (<c>%APPDATA%</c> on Windows).
    /// </summary>
    public static string DefaultFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WhereWasI", "settings.json");

    /// <summary>Reads the settings file.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>
    /// The saved settings, with missing properties and <c>null</c> lists at their defaults; all defaults when the
    /// file does not exist.
    /// </returns>
    /// <exception cref="InvalidDataException">The file is not valid JSON; the message contains its path.</exception>
    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(filePath))
        {
            return new AppSettings();
        }

        await using var stream = File.OpenRead(filePath);
        try
        {
            var settings = await JsonSerializer.DeserializeAsync<AppSettings>(stream, SerializerOptions, cancellationToken);
            return settings is null ? new AppSettings() : WithoutNullLists(settings);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"The settings file '{filePath}' is not valid JSON: {ex.Message}", ex);
        }
    }

    /// <summary>An explicit <c>null</c> in the file replaces a list default; treat it as not set.</summary>
    /// <returns>A copy of <paramref name="settings"/> in which every null list is replaced by its default.</returns>
    private static AppSettings WithoutNullLists(AppSettings settings)
    {
        var defaults = new AppSettings();
        return settings with
        {
            RootFolders = settings.RootFolders ?? defaults.RootFolders,
            AdditionalEmails = settings.AdditionalEmails ?? defaults.AdditionalEmails,
            ExcludedFolderNames = settings.ExcludedFolderNames ?? defaults.ExcludedFolderNames,
        };
    }

    /// <summary>Writes <paramref name="settings"/> atomically, creating the folder if needed.</summary>
    /// <remarks>
    /// The temporary file is deleted in every case; after a successful move it no longer exists and the delete does
    /// nothing.
    /// </remarks>
    /// <param name="settings">The settings to save; replaces the whole file.</param>
    /// <param name="cancellationToken">Cancels writing; the existing file is then left unchanged.</param>
    /// <exception cref="IOException">The file or folder could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not write to the settings location.</exception>
    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(filePath))!;
        Directory.CreateDirectory(directory);

        var tempPath = Path.Combine(directory, $"{Path.GetFileName(filePath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, settings, SerializerOptions, cancellationToken);
            }

            File.Move(tempPath, filePath, overwrite: true);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }
}

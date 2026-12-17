using System.Text.Json;
using WhereWasI.Application.Abstractions;

namespace WhereWasI.Infrastructure.Settings;

internal sealed class JsonSettingsStore(string filePath) : ISettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string DefaultFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WhereWasI", "settings.json");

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

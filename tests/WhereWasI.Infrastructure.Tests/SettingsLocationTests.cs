using WhereWasI.Infrastructure.Settings;

namespace WhereWasI.Infrastructure.Tests;

/// <summary>Tests of <see cref="SettingsLocation.Resolve"/> over a fake file system.</summary>
public sealed class SettingsLocationTests
{
    /// <summary>The executable's folder in every test.</summary>
    private const string AppFolder = @"C:\Tools\WhereWasI";

    /// <summary>The application data folder in every test.</summary>
    private const string AppData = @"C:\Users\me\AppData\Roaming";

    [Fact]
    public void Without_marker_or_settings_next_to_the_exe_uses_application_data()
    {
        var path = SettingsLocation.Resolve(AppFolder, AppData, _ => false);

        Assert.Equal(@"C:\Users\me\AppData\Roaming\WhereWasI\settings.json", path);
    }

    [Theory]
    [InlineData(@"C:\Tools\WhereWasI\portable")]
    [InlineData(@"C:\Tools\WhereWasI\settings.json")]
    public void A_portable_marker_or_existing_settings_next_to_the_exe_keeps_settings_there(string existing)
    {
        var path = SettingsLocation.Resolve(AppFolder, AppData, file => file == existing);

        Assert.Equal(@"C:\Tools\WhereWasI\settings.json", path);
    }

    [Fact]
    public void Settings_in_application_data_do_not_make_the_copy_portable()
    {
        var path = SettingsLocation.Resolve(AppFolder, AppData, file => file.StartsWith(AppData, StringComparison.Ordinal));

        Assert.Equal(@"C:\Users\me\AppData\Roaming\WhereWasI\settings.json", path);
    }
}

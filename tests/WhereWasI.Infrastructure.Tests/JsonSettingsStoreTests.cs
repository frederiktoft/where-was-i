using Microsoft.Extensions.DependencyInjection;
using WhereWasI.Application.Abstractions;
using WhereWasI.Infrastructure.Settings;

namespace WhereWasI.Infrastructure.Tests;

/// <summary>
/// Tests for <see cref="JsonSettingsStore"/> against real files in a per-test temporary folder, plus the
/// <see cref="ServiceCollectionExtensions.AddInfrastructure"/> registrations.
/// </summary>
public sealed class JsonSettingsStoreTests : IDisposable
{
    /// <summary>Folder for this test's settings files; deleted on dispose.</summary>
    private readonly TempDirectory _temp = new();

    /// <summary>Deletes the test's settings files.</summary>
    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task Missing_file_yields_defaults()
    {
        var settings = await new JsonSettingsStore(_temp.Combine("none.json")).LoadAsync(CancellationToken.None);

        var defaults = new AppSettings();
        Assert.Empty(settings.RootFolders);
        Assert.Equal(defaults.ExcludedFolderNames, settings.ExcludedFolderNames);
        Assert.Equal(defaults.DefaultDays, settings.DefaultDays);
    }

    [Fact]
    public async Task Settings_round_trip_as_camel_case_json_in_a_new_directory()
    {
        var path = _temp.Combine("nested", "dir", "settings.json");
        var store = new JsonSettingsStore(path);
        var saved = new AppSettings
        {
            RootFolders = [@"C:\Git", @"D:\Work"],
            AdditionalEmails = ["me@example.com"],
            DiscoveryMaxDepth = 2,
            ExcludedFolderNames = ["node_modules"],
            DefaultDays = 14,
            MaxParallelism = 3,
        };

        await store.SaveAsync(saved, CancellationToken.None);
        await store.SaveAsync(saved, CancellationToken.None);
        var loaded = await store.LoadAsync(CancellationToken.None);

        Assert.Equal(saved.RootFolders, loaded.RootFolders);
        Assert.Equal(saved.AdditionalEmails, loaded.AdditionalEmails);
        Assert.Equal(saved.ExcludedFolderNames, loaded.ExcludedFolderNames);
        Assert.Equal((2, 14, 3), (loaded.DiscoveryMaxDepth, loaded.DefaultDays, loaded.MaxParallelism));
        Assert.Contains("\"rootFolders\"", await File.ReadAllTextAsync(path), StringComparison.Ordinal);
        Assert.Equal(["settings.json"], Directory.GetFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Missing_properties_keep_their_defaults()
    {
        var path = _temp.Combine("partial.json");
        await File.WriteAllTextAsync(path, """{ "rootFolders": ["C:\\Git"] }""");

        var settings = await new JsonSettingsStore(path).LoadAsync(CancellationToken.None);

        Assert.Equal([@"C:\Git"], settings.RootFolders);
        Assert.Equal(new AppSettings().DiscoveryMaxDepth, settings.DiscoveryMaxDepth);
    }

    [Fact]
    public async Task Null_lists_fall_back_to_their_defaults()
    {
        var path = _temp.Combine("nulls.json");
        await File.WriteAllTextAsync(path, """{ "rootFolders": null, "additionalEmails": null, "excludedFolderNames": null }""");

        var settings = await new JsonSettingsStore(path).LoadAsync(CancellationToken.None);

        Assert.Empty(settings.RootFolders);
        Assert.Empty(settings.AdditionalEmails);
        Assert.Equal(new AppSettings().ExcludedFolderNames, settings.ExcludedFolderNames);
    }

    [Fact]
    public async Task Corrupt_file_throws_with_the_path_in_the_message()
    {
        var path = _temp.Combine("corrupt.json");
        await File.WriteAllTextAsync(path, "{ not json");

        var ex = await Assert.ThrowsAsync<InvalidDataException>(
            () => new JsonSettingsStore(path).LoadAsync(CancellationToken.None));

        Assert.Contains(path, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddInfrastructure_registers_every_port()
    {
        using var provider = new ServiceCollection()
            .AddInfrastructure(_temp.Combine("settings.json"))
            .BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<IRepositoryDiscovery>());
        Assert.NotNull(provider.GetRequiredService<IWorkingTreeReader>());
        Assert.NotNull(provider.GetRequiredService<IBranchReader>());
        Assert.NotNull(provider.GetRequiredService<IGitHistoryReader>());
        Assert.NotNull(provider.GetRequiredService<IReflogReader>());
        Assert.NotNull(provider.GetRequiredService<IGitIdentityReader>());
        Assert.NotNull(provider.GetRequiredService<ISettingsStore>());
    }
}

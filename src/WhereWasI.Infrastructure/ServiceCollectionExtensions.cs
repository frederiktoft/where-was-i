using Microsoft.Extensions.DependencyInjection;
using WhereWasI.Application.Abstractions;
using WhereWasI.Infrastructure.FileSystem;
using WhereWasI.Infrastructure.Git;
using WhereWasI.Infrastructure.Settings;

namespace WhereWasI.Infrastructure;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers git, file system and settings adapters for all Application ports.
    /// </summary>
    /// <param name="settingsFilePath">Settings JSON location; null uses %APPDATA%\WhereWasI\settings.json.</param>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string? settingsFilePath = null)
    {
        services.AddSingleton<IRepositoryDiscovery, RepositoryDiscovery>();
        services.AddSingleton<IWorkingTreeReader, GitWorkingTreeReader>();
        services.AddSingleton<IBranchReader, GitBranchReader>();
        services.AddSingleton<IGitHistoryReader, GitHistoryReader>();
        services.AddSingleton<IGitIdentityReader, GitIdentityReader>();
        services.AddSingleton<ISettingsStore>(new JsonSettingsStore(settingsFilePath ?? JsonSettingsStore.DefaultFilePath));
        return services;
    }
}

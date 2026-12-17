using Microsoft.Extensions.DependencyInjection;
using WhereWasI.Application.Abstractions;
using WhereWasI.Infrastructure.FileSystem;
using WhereWasI.Infrastructure.Git;
using WhereWasI.Infrastructure.Settings;

namespace WhereWasI.Infrastructure;

/// <summary>
/// Wires the Infrastructure adapters into a host's dependency injection container. Hosts call
/// <see cref="AddInfrastructure"/> once from their composition root.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers git, file system and settings adapters for all Application ports.
    /// </summary>
    /// <remarks>
    /// Every adapter is a singleton: none holds mutable state (each call starts its own git process or file
    /// access), so one instance can be shared by parallel repository scans.
    /// </remarks>
    /// <param name="services">The container to add the registrations to.</param>
    /// <param name="settingsFilePath">
    /// Settings JSON location; null uses <see cref="SettingsLocation.DefaultFilePath"/> (next to the executable for a
    /// portable copy, otherwise %APPDATA%\WhereWasI\settings.json).
    /// </param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string? settingsFilePath = null)
    {
        services.AddSingleton<IRepositoryDiscovery, RepositoryDiscovery>();
        services.AddSingleton<IWorkingTreeReader, GitWorkingTreeReader>();
        services.AddSingleton<IBranchReader, GitBranchReader>();
        services.AddSingleton<IGitHistoryReader, GitHistoryReader>();
        services.AddSingleton<IReflogReader, GitReflogReader>();
        services.AddSingleton<IGitIdentityReader, GitIdentityReader>();
        services.AddSingleton<ISettingsStore>(new JsonSettingsStore(settingsFilePath ?? SettingsLocation.DefaultFilePath));
        return services;
    }
}

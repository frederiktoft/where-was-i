using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WhereWasI.Application.Scanning;

namespace WhereWasI.Application;

/// <summary>Registers the Application layer with a dependency injection container.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the application use cases (<see cref="IActivityScanner"/>) and <see cref="TimeProvider.System"/> unless
    /// a <see cref="TimeProvider"/> is already registered.
    /// </summary>
    /// <param name="services">The container to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    /// <remarks>The ports in <c>WhereWasI.Application.Abstractions</c> must be registered separately, normally with <c>AddInfrastructure()</c>.</remarks>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IActivityScanner, ActivityScanner>();
        return services;
    }
}

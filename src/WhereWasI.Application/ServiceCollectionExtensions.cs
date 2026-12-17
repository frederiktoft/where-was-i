using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WhereWasI.Application.Scanning;

namespace WhereWasI.Application;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers application use cases. Requires the infrastructure ports to be registered separately.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IActivityScanner, ActivityScanner>();
        return services;
    }
}

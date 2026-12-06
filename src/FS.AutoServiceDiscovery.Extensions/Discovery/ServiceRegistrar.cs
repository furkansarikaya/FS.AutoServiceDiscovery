using FS.AutoServiceDiscovery.Extensions.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Discovery;

/// <summary>Last stages of discovery: service descriptors, then decorators.</summary>
internal static class ServiceRegistrar
{
    /// <summary>
    /// Adds the descriptors of one discovered service, one per service type. Returns how many service types were
    /// registered.
    /// </summary>
    public static int Register(IServiceCollection services, DiscoveredService service, ILogger logger)
    {
        // Several service types on a Singleton/Scoped class must resolve one instance, not one per service type.
        var shared = service.ServiceTypes.Count > 1 && service.Lifetime != ServiceLifetime.Transient &&
                     !service.ImplementationType.IsGenericTypeDefinition
            ? new SharedInstance(service.ImplementationType, service.Lifetime)
            : null;

        var added = 0;
        foreach (var serviceType in service.ServiceTypes)
        {
            var descriptor = shared is not null ? shared.Forward(serviceType, service.ServiceKey)
                : service.ServiceKey is null
                    ? new ServiceDescriptor(serviceType, service.ImplementationType, service.Lifetime)
                    : new ServiceDescriptor(serviceType, service.ServiceKey, service.ImplementationType, service.Lifetime);

            if (!Add(services, descriptor, service.UseTryAdd, logger))
                continue;

            added++;
            if (service.ServiceKey is not null)
                AutoServiceDiscoveryMetrics.KeyedRegistrations.Add(1);
            if (service.ImplementationType.IsGenericTypeDefinition)
                AutoServiceDiscoveryMetrics.OpenGenericRegistrations.Add(1);
            AutoServiceDiscoveryMetrics.ServicesRegistered.Add(1,
                new KeyValuePair<string, object?>("lifetime", service.Lifetime.ToString()));
            logger.LogDebug("Registered: {ServiceType} -> {ImplementationType} ({Lifetime}, Order: {Order})",
                serviceType.Name, service.ImplementationType.Name, service.Lifetime, service.Order);
        }

        if (shared is not null && added > 0)
            services.Add(shared.Implementation());

        return added;
    }

    private static bool Add(IServiceCollection services, ServiceDescriptor descriptor, bool useTryAdd, ILogger logger)
    {
        if (!useTryAdd)
        {
            services.Add(descriptor);
            return true;
        }

        var countBefore = services.Count;
        services.TryAdd(descriptor);
        if (services.Count != countBefore)
            return true;

        AutoServiceDiscoveryMetrics.DuplicatesPrevented.Add(1);
        logger.LogDebug("TryAdd skipped duplicate: {ServiceType}", descriptor.ServiceType.Name);
        return false;
    }

    /// <summary>
    /// Replaces the last non-keyed registration of <see cref="DiscoveredDecorator.ServiceType"/> with one that wraps it
    /// in the decorator, keeping its lifetime and position. Returns false (with a warning) when there is nothing to decorate.
    /// </summary>
    public static bool Decorate(IServiceCollection services, DiscoveredDecorator decorator, ILogger logger)
    {
        // Only the non-keyed registration is decorated: keyed registrations are separate services, and replacing
        // one with a non-keyed decorated descriptor would drop the key.
        var existing = services.LastOrDefault(d => d.ServiceType == decorator.ServiceType && !d.IsKeyedService);
        if (existing is null)
        {
            logger.LogWarning("Cannot apply decorator '{DecoratorType}': no existing registration for '{ServiceType}'.",
                decorator.DecoratorType.Name, decorator.ServiceType.Name);
            return false;
        }

        var factory = new DecoratedServiceFactory(decorator.DecoratorType, existing);
        services[services.IndexOf(existing)] = new ServiceDescriptor(decorator.ServiceType, factory.Create, existing.Lifetime);

        AutoServiceDiscoveryMetrics.DecoratorsApplied.Add(1);
        logger.LogDebug("Decorated: {ServiceType} with {DecoratorType}", decorator.ServiceType.Name, decorator.DecoratorType.Name);
        return true;
    }
}

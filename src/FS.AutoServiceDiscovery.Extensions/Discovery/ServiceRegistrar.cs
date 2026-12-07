using FS.AutoServiceDiscovery.Extensions.Diagnostics;
using FS.AutoServiceDiscovery.Extensions.Reporting;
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
    public static int Register(IServiceCollection services, DiscoveredService service, DiscoveryRun run)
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

            if (!Add(services, descriptor, service.UseTryAdd, run))
            {
                run.Report?.AddDuplicate(service, serviceType);
                continue;
            }

            added++;
            run.Report?.AddRegistered(service, serviceType);
            run.Instruments.RecordRegistered(service.Lifetime, service.ServiceKey is not null, service.ImplementationType.IsGenericTypeDefinition);
            Log.Registered(run.Logger, serviceType.Name, service.ImplementationType.Name, service.Lifetime, service.Order);
        }

        if (shared is not null && added > 0)
            services.Add(shared.Implementation());

        return added;
    }

    private static bool Add(IServiceCollection services, ServiceDescriptor descriptor, bool useTryAdd, DiscoveryRun run)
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

        run.Instruments.DuplicatesPrevented.Add(1);
        Log.DuplicateSkipped(run.Logger, descriptor.ServiceType.Name);
        return false;
    }

    /// <summary>
    /// Replaces the last non-keyed registration of <see cref="DiscoveredDecorator.ServiceType"/> with one that wraps it
    /// in the decorator, keeping its lifetime and position. Returns false (with a warning, counted as skipped) when there
    /// is nothing to decorate.
    /// </summary>
    public static bool Decorate(IServiceCollection services, DiscoveredDecorator decorator, DiscoveryRun run)
    {
        // Only the non-keyed registration is decorated: keyed registrations are separate services, and replacing
        // one with a non-keyed decorated descriptor would drop the key.
        var existing = services.LastOrDefault(d => d.ServiceType == decorator.ServiceType && !d.IsKeyedService);
        if (existing is null)
        {
            Log.DecoratorTargetMissing(run.Logger, decorator.DecoratorType.Name, decorator.ServiceType.Name);
            run.Skip(decorator.DecoratorType, DiscoverySkipReason.DecoratorTargetMissing);
            return false;
        }

        var factory = new DecoratedServiceFactory(decorator.DecoratorType, existing);
        services[services.IndexOf(existing)] = new ServiceDescriptor(decorator.ServiceType, factory.Create, existing.Lifetime);

        run.Instruments.DecoratorsApplied.Add(1);
        run.Report?.AddDecorator(decorator);
        Log.Decorated(run.Logger, decorator.ServiceType.Name, decorator.DecoratorType.Name);
        return true;
    }
}

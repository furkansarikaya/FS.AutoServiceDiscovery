using Microsoft.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions.Discovery;

/// <summary>
/// One Singleton or Scoped implementation registered under several service types: the implementation is registered
/// once, keyed by this object (a key no application code can know), and each service type forwards to it, so all of
/// them resolve the same instance (per scope for Scoped).
/// </summary>
internal sealed class SharedInstance(Type implementationType, ServiceLifetime lifetime)
{
    public Type ImplementationType => implementationType;

    /// <summary>The hidden keyed registration of the implementation.</summary>
    public ServiceDescriptor Implementation() => new(implementationType, this, implementationType, lifetime);

    /// <summary>A registration of <paramref name="serviceType"/> (keyed when <paramref name="serviceKey"/> is set) that resolves the shared instance.</summary>
    public ServiceDescriptor Forward(Type serviceType, object? serviceKey) => serviceKey is null
        ? new ServiceDescriptor(serviceType, Resolve, lifetime)
        : new ServiceDescriptor(serviceType, serviceKey, (provider, _) => Resolve(provider), lifetime);

    private object Resolve(IServiceProvider provider) => provider.GetRequiredKeyedService(implementationType, this);

    public override string ToString() => $"Shared instance of {implementationType.FullName}";
}

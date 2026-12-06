using FS.AutoServiceDiscovery.Extensions.Attributes;
using FS.AutoServiceDiscovery.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions.Discovery;

/// <summary>
/// A registration that passed every filter and has its service types resolved. One implementation can be registered
/// under several service types (<see cref="ServiceRegistrationAttribute.ServiceTypes"/>). Immutable.
/// </summary>
internal sealed record DiscoveredService(
    Type ImplementationType,
    IReadOnlyList<Type> ServiceTypes,
    ServiceLifetime Lifetime,
    int Order,
    object? ServiceKey,
    bool UseTryAdd,
    string? Profile,
    bool IgnoreInTests,
    ConditionalServiceAttribute[] Conditions)
{
    public IEnumerable<ServiceRegistrationInfo> ToInfos() => ServiceTypes.Select(serviceType => new ServiceRegistrationInfo
    {
        ServiceType = serviceType,
        ImplementationType = ImplementationType,
        Lifetime = Lifetime,
        Order = Order,
        Profile = Profile,
        IgnoreInTests = IgnoreInTests,
        ConditionalAttributes = Conditions,
        ServiceKey = ServiceKey,
        UseTryAdd = UseTryAdd
    });
}

/// <summary>A decorator that passed every filter. Immutable.</summary>
internal sealed record DiscoveredDecorator(Type DecoratorType, Type ServiceType, int Order, string? Profile)
{
    public ServiceRegistrationInfo ToInfo() => new()
    {
        ServiceType = ServiceType,
        ImplementationType = DecoratorType,
        Order = Order,
        Profile = Profile,
        IsDecorator = true,
        DecoratedServiceType = ServiceType
    };
}

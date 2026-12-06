using Microsoft.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions.Discovery;

/// <summary>
/// Factory of a decorated registration: builds the decorated service from the registration it replaced and passes it
/// to the decorator's constructor. Constructor lookup happens once (<see cref="ActivatorUtilities.CreateFactory"/>),
/// not per resolution. Scope validation reads <see cref="DecoratorType"/> and <see cref="Inner"/>.
/// </summary>
internal sealed class DecoratedServiceFactory(Type decoratorType, ServiceDescriptor inner)
{
    private ObjectFactory? _decoratorFactory;
    private ObjectFactory? _innerFactory;

    public Type DecoratorType => decoratorType;

    /// <summary>The registration the decorator wraps (possibly another decorated registration).</summary>
    public ServiceDescriptor Inner => inner;

    public object Create(IServiceProvider provider)
    {
        var decorated = CreateInner(provider);
        _decoratorFactory ??= ActivatorUtilities.CreateFactory(decoratorType, [inner.ServiceType]);
        return _decoratorFactory(provider, [decorated]);
    }

    private object CreateInner(IServiceProvider provider)
    {
        if (inner.ImplementationInstance is { } instance)
            return instance;

        if (inner.ImplementationFactory is { } factory)
            return factory(provider);

        _innerFactory ??= ActivatorUtilities.CreateFactory(inner.ImplementationType!, Type.EmptyTypes);
        return _innerFactory(provider, null);
    }
}

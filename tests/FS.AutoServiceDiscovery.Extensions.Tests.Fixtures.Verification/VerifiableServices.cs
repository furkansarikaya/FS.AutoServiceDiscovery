namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Verification;

/// <summary>Anchor type used by tests to get hold of this fixture assembly. Every service here is satisfiable.</summary>
public static class VerificationFixture
{
    public static System.Reflection.Assembly Assembly => typeof(VerificationFixture).Assembly;
}

public sealed record User;

public interface IRepo<T>;

[OpenGenericRegistration(ServiceLifetime.Scoped)]
public sealed class Repo<T> : IRepo<T>;

public interface IUserDirectory;

/// <summary>Closed generic dependency satisfied by the open generic registration.</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class UserDirectory(IRepo<User> users) : IUserDirectory
{
    public IRepo<User> Users => users;
}

public interface IPlugin;

[ServiceRegistration(ServiceLifetime.Singleton, ServiceKey = "a")]
public sealed class PluginA : IPlugin;

[ServiceRegistration(ServiceLifetime.Singleton, ServiceKey = "b")]
public sealed class PluginB : IPlugin;

public interface IPluginHost;

/// <summary>Keyed dependency, enumerable of something never registered, optional parameter and the container itself.</summary>
[ServiceRegistration(ServiceLifetime.Singleton)]
public sealed class PluginHost(
    [FromKeyedServices("a")] IPlugin first,
    IEnumerable<IUnregisteredPart> parts,
    IServiceProvider provider,
    IServiceScopeFactory scopes,
    string label = "default") : IPluginHost
{
    public IPlugin First => first;

    public IEnumerable<IUnregisteredPart> Parts => parts;

    public IServiceProvider Provider => provider;

    public IServiceScopeFactory Scopes => scopes;

    public string Label => label;
}

public interface IUnregisteredPart;

public interface IShipper
{
}

[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class Shipper : IShipper;

/// <summary>Decorator: the wrapped service is not a container dependency of the decorator's own parameter.</summary>
[DecoratorService(typeof(IShipper))]
public sealed class LoggingShipper(IShipper inner, IUserDirectory directory) : IShipper
{
    public IShipper Inner => inner;

    public IUserDirectory Directory => directory;
}

public interface IAuditTrail;

/// <summary>Two constructors: the larger one is not satisfiable, the smaller one is, so the class is fine.</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class AuditTrail : IAuditTrail
{
    public AuditTrail()
    {
    }

    public AuditTrail(IUnregisteredPart part)
    {
        Part = part;
    }

    public IUnregisteredPart? Part { get; }
}

public interface IKeyAware;

/// <summary>[ServiceKey] on a keyed registration.</summary>
[ServiceRegistration(ServiceLifetime.Singleton, ServiceKey = "aware")]
public sealed class KeyAware([ServiceKey] string key) : IKeyAware
{
    public string Key => key;
}

namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Unification;

// ── Attribute inheritance: only the class that carries the attribute is registered ──

public interface IBaseNotifier;

[ServiceRegistration(ServiceLifetime.Scoped)]
public class BaseNotifier : IBaseNotifier;

/// <summary>Inherits from an attributed class without its own attribute: not registered.</summary>
public sealed class InheritedNotifier : BaseNotifier;

public interface IDerivedNotifier;

/// <summary>Subclass with its own attribute: registered, by its own I{ClassName} interface.</summary>
[ServiceRegistration(ServiceLifetime.Singleton)]
public sealed class DerivedNotifier : BaseNotifier, IDerivedNotifier;

// ── Non-public nested types are registered ──

public static class NestedHost
{
    public interface INestedWorker;

    [ServiceRegistration(ServiceLifetime.Scoped)]
    private sealed class PrivateWorker : INestedWorker;
}

// ── Interface filter: only System, System.* and Microsoft.* interfaces are framework interfaces ──

/// <summary>Its single interface has no namespace: that interface is used.</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class GlobalContractService : IGlobalContract;

/// <summary>"Systems.*" is not "System.*": the interface is used.</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class SystemsContractService : Systems.Contracts.ISystemsContract;

public interface IOwnContract;

/// <summary>Microsoft.* interfaces do not count when picking the single interface.</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class FrameworkAwareService : IOwnContract, IServiceProviderIsService
{
    public bool IsService(Type serviceType) => false;
}

public interface IResourceHandle;

/// <summary>Its I{ClassName} interface would be System.IDisposable: the lookup only sees non-framework interfaces.</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class Disposable : IResourceHandle, IDisposable
{
    public void Dispose()
    {
    }
}

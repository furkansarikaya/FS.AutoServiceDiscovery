namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Generics;

/// <summary>Anchor type used by tests to get hold of this fixture assembly.</summary>
public static class GenericsFixture
{
    public static System.Reflection.Assembly Assembly => typeof(GenericsFixture).Assembly;
}

public sealed record Customer;

public sealed record Order;

public interface IRepository<T>;

/// <summary>I{ClassName} convention on the generic name (backtick arity stripped).</summary>
[OpenGenericRegistration(ServiceLifetime.Scoped)]
public sealed class Repository<T> : IRepository<T>;

public interface IReadStore<T>;

public interface IWriteStore<T>;

/// <summary>Explicit open generic ServiceType.</summary>
[OpenGenericRegistration(ServiceLifetime.Singleton, ServiceType = typeof(IReadStore<>))]
public sealed class InMemoryStore<T> : IReadStore<T>, IWriteStore<T>;

public interface IValidator<T>;

/// <summary>Name does not match, but it has exactly one generic interface: that one is used.</summary>
[OpenGenericRegistration(ServiceLifetime.Transient)]
public sealed class DataAnnotationsChecker<T> : IValidator<T>;

public interface IMapper<TIn, TOut>;

[OpenGenericRegistration(ServiceLifetime.Transient)]
public sealed class Mapper<TIn, TOut> : IMapper<TIn, TOut>;

public interface IHandlerA<T>;

public interface IHandlerB<T>;

/// <summary>No convention match and two generic interfaces: no service type, not registered.</summary>
[OpenGenericRegistration(ServiceLifetime.Transient)]
public sealed class UnresolvableHandler<T> : IHandlerA<T>, IHandlerB<T>;

public interface IEventBus<T>;

[OpenGenericRegistration(ServiceLifetime.Scoped, UseTryAdd = true)]
public sealed class EventBus<T> : IEventBus<T>;

public interface IAuditedRepository<T>;

[OpenGenericRegistration(ServiceLifetime.Scoped, Profile = "Production")]
public sealed class AuditedRepository<T> : IAuditedRepository<T>;

/// <summary>Open generic without the attribute: never registered.</summary>
public sealed class UnattributedRepository<T> : IRepository<T>;

public interface INotGeneric;

/// <summary>OpenGenericRegistration on a non-generic type is ignored.</summary>
[OpenGenericRegistration(ServiceLifetime.Transient)]
public sealed class NotGeneric : INotGeneric;

public interface IFeatureStore<T>;

/// <summary>[ConditionalService] applies to open generics too.</summary>
[OpenGenericRegistration(ServiceLifetime.Scoped)]
[ConditionalService("Features:Store", "on")]
public sealed class FeatureStore<T> : IFeatureStore<T>;

public interface IMisattributed<T>;

/// <summary>[ServiceRegistration] on a generic type definition: skipped with a warning (use [OpenGenericRegistration]).</summary>
#pragma warning disable ASD004 // deliberate misuse: the tests pin the run-time skip
[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class Misattributed<T> : IMisattributed<T>;
#pragma warning restore ASD004

// ── Declared without a lifetime: the discovery's DefaultLifetime applies ──

public interface IDefaultLifetimeService;

[ServiceRegistration]
public sealed class DefaultLifetimeService : IDefaultLifetimeService;

public interface IDefaultLifetimeHandler<T>;

[OpenGenericRegistration]
public sealed class DefaultLifetimeHandler<T> : IDefaultLifetimeHandler<T>;

// ── Several service types on one class: Singleton/Scoped share one instance across them ──

public interface ISharedReader;

public interface ISharedWriter;

[ServiceRegistration(ServiceLifetime.Singleton, ServiceTypes = new[] { typeof(ISharedReader), typeof(ISharedWriter) })]
public sealed class SharedSingletonStore : ISharedReader, ISharedWriter;

public interface ITransientReader;

public interface ITransientWriter;

[ServiceRegistration(ServiceLifetime.Transient, ServiceTypes = new[] { typeof(ITransientReader), typeof(ITransientWriter) })]
public sealed class TransientStore : ITransientReader, ITransientWriter;

public interface IKeyedReader;

public interface IKeyedWriter;

[ServiceRegistration(ServiceLifetime.Singleton, ServiceKey = "primary", ServiceTypes = new[] { typeof(IKeyedReader), typeof(IKeyedWriter) })]
public sealed class KeyedSharedStore : IKeyedReader, IKeyedWriter;

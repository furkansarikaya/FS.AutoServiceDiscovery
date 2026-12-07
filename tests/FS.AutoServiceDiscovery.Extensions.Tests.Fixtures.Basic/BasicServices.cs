namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;

/// <summary>Anchor type used by tests to get hold of this fixture assembly.</summary>
public static class BasicFixture
{
    public static System.Reflection.Assembly Assembly => typeof(BasicFixture).Assembly;
}

// ── Lifetimes ──

public interface ISingletonClock;

[ServiceRegistration(ServiceLifetime.Singleton)]
public sealed class SingletonClock : ISingletonClock;

public interface IScopedUnitOfWork;

[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class ScopedUnitOfWork : IScopedUnitOfWork;

public interface ITransientIdGenerator;

[ServiceRegistration(ServiceLifetime.Transient)]
public sealed class TransientIdGenerator : ITransientIdGenerator;

// ── Service type resolution ──

public interface IAuditSink;

public interface IExportSink;

/// <summary>Explicit ServiceType wins over every convention.</summary>
[ServiceRegistration(ServiceLifetime.Scoped, ServiceType = typeof(IExportSink))]
public sealed class ExplicitSink : IAuditSink, IExportSink;

public interface ISecondaryContract;

public interface IConventionService;

/// <summary>I{ClassName} wins even when other interfaces are implemented (and listed first).</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class ConventionService : ISecondaryContract, IConventionService;

public interface IOnlyContract;

/// <summary>No I{ClassName} interface, exactly one interface: that interface is used.</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class SingleInterfaceService : IOnlyContract;

/// <summary>No interfaces: registered as itself.</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class SelfRegisteredService;

public interface IFirstAmbiguous;

public interface ISecondAmbiguous;

/// <summary>Several interfaces, none matching the convention: registered as itself.</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class AmbiguousService : IFirstAmbiguous, ISecondAmbiguous;

public interface IResourceOwner;

/// <summary>System.* interfaces are ignored when picking the single interface.</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class DisposableResource : IResourceOwner, IDisposable
{
    public void Dispose()
    {
    }
}

public interface IPlainHelper;

/// <summary>No attribute: never registered.</summary>
public sealed class PlainHelper : IPlainHelper;

public interface IAbstractBase;

/// <summary>Abstract types are never registered, even with the attribute.</summary>
#pragma warning disable ASD006 // deliberate misuse: the tests pin the run-time skip
[ServiceRegistration(ServiceLifetime.Scoped)]
public abstract class AbstractBaseService : IAbstractBase;
#pragma warning restore ASD006

// ── Multiple service types ──

public interface IDocumentReader;

public interface IDocumentWriter;

[ServiceRegistration(ServiceLifetime.Scoped, ServiceTypes = new[] { typeof(IDocumentReader), typeof(IDocumentWriter) })]
public sealed class DocumentStore : IDocumentReader, IDocumentWriter;

// ── Keyed services ──

public interface IPaymentGateway
{
    string Name { get; }
}

[ServiceRegistration(ServiceLifetime.Scoped, ServiceKey = "stripe")]
public sealed class StripeGateway : IPaymentGateway
{
    public string Name => "stripe";
}

[ServiceRegistration(ServiceLifetime.Scoped, ServiceKey = "paypal")]
public sealed class PaypalGateway : IPaymentGateway
{
    public string Name => "paypal";
}

public interface INumberedChannel;

[ServiceRegistration(ServiceLifetime.Singleton, ServiceKey = 42)]
public sealed class NumberedChannel : INumberedChannel;

// ── TryAdd ──

public interface ITryAddCache;

[ServiceRegistration(ServiceLifetime.Singleton, UseTryAdd = true)]
public sealed class DefaultTryAddCache : ITryAddCache;

public interface IFallbackPolicy;

// Declared before the primary on purpose: Order, not declaration order, decides which TryAdd wins.
[ServiceRegistration(ServiceLifetime.Singleton, UseTryAdd = true, Order = 2)]
public sealed class SecondaryFallbackPolicy : IFallbackPolicy;

[ServiceRegistration(ServiceLifetime.Singleton, UseTryAdd = true, Order = 1)]
public sealed class PrimaryFallbackPolicy : IFallbackPolicy;

public interface IOverridableMailer;

/// <summary>Plain registration: only TryAdd-by-default keeps a pre-existing registration intact.</summary>
[ServiceRegistration(ServiceLifetime.Singleton)]
public sealed class DefaultMailer : IOverridableMailer;

// ── Order ──

public interface IPipelineStep;

[ServiceRegistration(ServiceLifetime.Transient, Order = 30)]
public sealed class ThirdStep : IPipelineStep;

[ServiceRegistration(ServiceLifetime.Transient, Order = 10)]
public sealed class FirstStep : IPipelineStep;

[ServiceRegistration(ServiceLifetime.Transient, Order = 20)]
public sealed class SecondStep : IPipelineStep;

// ── Profiles ──

public interface IEmailSender;

[ServiceRegistration(ServiceLifetime.Scoped, Profile = "Development")]
public sealed class ConsoleEmailSender : IEmailSender;

[ServiceRegistration(ServiceLifetime.Scoped, Profile = "Production")]
public sealed class SmtpEmailSender : IEmailSender;

// ── IgnoreInTests ──

public interface IExternalApiClient;

[ServiceRegistration(ServiceLifetime.Singleton, IgnoreInTests = true)]
public sealed class ExternalApiClient : IExternalApiClient;

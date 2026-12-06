# Service Registration

`[ServiceRegistration]` (namespace `FS.AutoServiceDiscovery.Extensions.Attributes`) marks a concrete class for
registration. It can only be placed on classes, once per class, and is not inherited.

## Declaring a lifetime

```csharp
[ServiceRegistration(ServiceLifetime.Singleton)]
public class SingletonClock : IClock;

[ServiceRegistration(ServiceLifetime.Scoped)]
public class ScopedUnitOfWork : IUnitOfWork;

[ServiceRegistration(ServiceLifetime.Transient)]
public class TransientIdGenerator : IIdGenerator;

[ServiceRegistration]                      // no lifetime: AutoServiceOptions.DefaultLifetime, Scoped unless you change it
public class DefaultLifetimeService : IDefaultService;
```

`ServiceRegistrationAttribute.Lifetime` is a `ServiceLifetime?`: `null` means "declared without a lifetime". The
default for those classes comes from `AutoServiceOptions.DefaultLifetime` or the fluent `WithDefaultLifetime(...)`:

```csharp
services.AddAutoServices(options => options.DefaultLifetime = ServiceLifetime.Transient);
```

## Generic forms

`[ServiceRegistration<TService>]` names the service type as a type argument (`where TService : class`). It derives from
`ServiceRegistrationAttribute`, so every property and every discovery path works the same.

```csharp
[ServiceRegistration<IGreeter>(ServiceLifetime.Scoped)]
public class FriendlyGreeter : IGreeter, IDisposable
{
    public string Greet(string name) => $"Hi {name}";

    public void Dispose()
    {
    }
}
```

Assigning `ServiceType` on the generic form is a compile-time error; use `ServiceTypes` to add more service types.
`[OpenGenericRegistration]` has no generic form (its service type is an open generic definition).
`[DecoratorService<TService>]` and `[ConditionalService<TCondition>]` are covered on their own pages.

A class must not carry both the plain and the generic form of the same attribute: the compiler accepts it, discovery
skips the class with a warning (log event 106, skip reason `ambiguous_attribute`), and the analyzer reports
[ASD003](SourceGeneration.md#analyzer-diagnostics).

## Properties

| Property | Default | Meaning |
|---|---|---|
| `Lifetime` | `null` | Constructor argument; `null` falls back to `DefaultLifetime` |
| `ServiceType` | `null` | One explicit service type; the class must implement it |
| `ServiceTypes` | `null` | Several service types, see [Multiple service types](MultipleInterfaceRegistration.md); wins over `ServiceType` |
| `ServiceKey` | `null` | Registers a keyed service, see [Keyed services](KeyedServices.md) |
| `UseTryAdd` | `false` | Skip the registration when the service type is already registered, see [TryAdd](TryAddPattern.md) |
| `Order` | `0` | Registrations are added in ascending `Order` (equal values keep their discovery order) |
| `Profile` | `null` | Only registered when the active profile matches |
| `IgnoreInTests` | `false` | Skipped when `IsTestEnvironment` is set |

An explicit service type (`ServiceType`, `ServiceTypes`, `[ServiceRegistration<TService>]`) that the class does not
implement can never be resolved. Discovery skips the whole class with a warning (event 107, skip reason
`invalid_service_type`) and the analyzer reports [ASD002](SourceGeneration.md#analyzer-diagnostics).

## Explicit service types

```csharp
public interface IAuditSink;
public interface IExportSink;

[ServiceRegistration(ServiceLifetime.Scoped, ServiceType = typeof(IExportSink))]
public class ExplicitSink : IAuditSink, IExportSink;
```

Without `ServiceType` the class above implements two interfaces, none named `IExplicitSink`, so it would be registered
as itself.

## Profiles

```csharp
[ServiceRegistration(ServiceLifetime.Scoped, Profile = "Development")]
public class ConsoleEmailSender : IEmailSender;

[ServiceRegistration(ServiceLifetime.Scoped, Profile = "Production")]
public class SmtpEmailSender : IEmailSender;

public class ProfileSetup
{
    public static void Configure(IServiceCollection services) =>
        services.AddAutoServices(options => options.Profile = "Production");
}
```

A class is registered when the active profile is empty, the class has no profile, or both match
(case-insensitive). With no active profile every profile is registered. `[DecoratorService]` and
`[OpenGenericRegistration]` have a `Profile` too.

## Ignoring services in tests

```csharp
[ServiceRegistration(ServiceLifetime.Singleton, IgnoreInTests = true)]
public class ExternalApiClient : IExternalApiClient;
```

```csharp
services.AddAutoServices(options => options.IsTestEnvironment = true, typeof(Program).Assembly);
```

## Order

```csharp
[ServiceRegistration(ServiceLifetime.Transient, Order = 10)]
public class FirstStep : IPipelineStep;

[ServiceRegistration(ServiceLifetime.Transient, Order = 20)]
public class SecondStep : IPipelineStep;
```

`GetServices<IPipelineStep>()` returns the steps in registration order (10 then 20). `Order` also decides which
`UseTryAdd` registration wins when several classes register the same service type, and the nesting of
[decorators](DecoratorPattern.md).

## Filtering types

```csharp
services.AddAutoServices(options =>
{
    options.TypeExcludeFilters.Add(type => type.Namespace?.StartsWith("MyApp.Legacy", StringComparison.Ordinal) == true);
    options.TypeIncludeFilters.Add(type => type.Name.EndsWith("Service", StringComparison.Ordinal));
});
```

With include filters set, a class must match one of them; a class matching an exclude filter is skipped even if an
include filter matches it. The fluent `ExcludeTypes`, `IncludeOnlyTypes` and `ExcludeNamespaces` write the same lists.

## Generic type definitions

`[ServiceRegistration]` on a generic class (or a class nested in a generic class) cannot register a closed service.
Discovery skips it with a warning (event 105, skip reason `generic_definition`); use
[`[OpenGenericRegistration]`](OpenGenerics.md). The analyzer reports [ASD004](SourceGeneration.md#analyzer-diagnostics).

## Why a class was not registered

Every skipped candidate has a reason (`DiscoverySkipReason`): `type_excluded`, `type_not_included`,
`profile_mismatch`, `test_excluded`, `condition_failed`, `generic_definition`, `no_service_type`, `invalid_decorator`,
`decorator_target_missing`, `invalid_service_type`, `ambiguous_attribute`. Read them from the
[discovery report](DiscoveryReport.md) or the `fs.auto_service_discovery.services.skipped` metric
([Telemetry](Telemetry.md)). A class without any attribute is simply not a candidate.

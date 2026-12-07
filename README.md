# FS.AutoServiceDiscovery.Extensions

**Put an attribute on the class, delete the registration line, and let the compiler flag the mistakes.**

[![NuGet](https://img.shields.io/nuget/v/FS.AutoServiceDiscovery.Extensions.svg)](https://www.nuget.org/packages/FS.AutoServiceDiscovery.Extensions)
[![Downloads](https://img.shields.io/nuget/dt/FS.AutoServiceDiscovery.Extensions.svg)](https://www.nuget.org/packages/FS.AutoServiceDiscovery.Extensions)
[![Build](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/LICENSE)
[![.NET 11](https://img.shields.io/badge/.NET-11-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/11.0)

Every new service in a .NET app costs a line in `Program.cs`, and every forgotten line costs a runtime exception.
FS.AutoServiceDiscovery.Extensions registers your services from attributes, checks them with a Roslyn analyzer while
you build, and tells you exactly what it registered and why. It plugs into the standard `IServiceCollection`, so
there is no new container to learn.

## Before and after

```csharp
// Before: one line per class, and the list never stops growing
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddKeyedScoped<IPaymentGateway, StripeGateway>("stripe");
```

```csharp
// After: the class says how it is registered
[ServiceRegistration(ServiceLifetime.Scoped)]
public class OrderService : IOrderService { /* ... */ }

[ServiceRegistration(ServiceLifetime.Scoped, ServiceKey = "stripe")]
public class StripeGateway : IPaymentGateway { /* ... */ }

// Program.cs: one line, whatever the number of services
builder.Services.AddAutoServices();
```

`AddAutoServices()` scans the assembly that calls it. `OrderService` is registered as `IOrderService` because the
interface named `I{ClassName}` wins; otherwise a single non-framework interface, otherwise the class itself.

## Install

```bash
dotnet add package FS.AutoServiceDiscovery.Extensions
```

Targets .NET 11. On .NET 10, use `--version "10.*"`.

## Why this package

| | |
|---|---|
| **One dependency** | `Microsoft.Extensions.Configuration.Binder`, nothing else. DI, logging and configuration abstractions come from the .NET 11 shared framework. No container, no OpenTelemetry package, no Roslyn at run time. |
| **Compile-time manifest** | A source generator ships in the package and lists the attributed classes of your assembly, so discovery skips `GetTypes()` and attribute reflection. |
| **Mistakes show up while you build** | Analyzers ASD001 to ASD006 flag registrations that could never work: a decorator that does not implement its target, a service type the class does not implement, and four more. |
| **Every decision is explained** | `DiscoveryReport` lists each registration with the rule that picked its service type, and each skipped class with the reason. |
| **Testable** | `VerifyAutoServices()` checks in a unit test that every registration can be constructed, without building a provider. |
| **Observable** | `ActivitySource` and `Meter` named `FS.AutoServiceDiscovery`: plug them into OpenTelemetry with two calls. |
| **Covers the real cases** | Keyed services, TryAdd, several service types per class, open generics, decorators, configuration conditions, profiles, naming conventions, plugins, scope validation. |

On the manifest: in a local measurement (cold process, first discovery of one assembly with 5,000 plain and 100
attributed classes) discovery took about 16 ms with the manifest and about 23.5 ms with reflection. Treat it as an
indication, not a promise; the gap grows with the number of types in the assembly. Measure your own app with the
`discover` span or `DiscoveryReport.Duration`.

## Feature tour

Each feature below is the smallest working example. The linked page has the details.

### Lifetimes and the generic attribute

```csharp
[ServiceRegistration(ServiceLifetime.Singleton)]
public class SystemClock : IClock { /* ... */ }

[ServiceRegistration]                                   // no lifetime: AutoServiceOptions.DefaultLifetime (Scoped)
public class Mailer : IMailer { /* ... */ }

[ServiceRegistration<IAuditLog>(ServiceLifetime.Singleton)]   // service type as a type argument
public class AuditLog : IAuditLog { /* ... */ }
```

[Service registration](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/ServiceRegistration.md)

### Keyed services, TryAdd, several service types

```csharp
[ServiceRegistration(ServiceLifetime.Scoped, ServiceKey = "stripe")]
public class StripeGateway : IPaymentGateway { /* ... */ }

[ServiceRegistration(ServiceLifetime.Singleton, UseTryAdd = true)]      // a default the app can override
public class InMemoryCache : ICache { /* ... */ }

[ServiceRegistration(ServiceLifetime.Scoped, ServiceTypes = [typeof(IReader), typeof(IWriter)])]
public class Store : IReader, IWriter { /* ... */ }                      // one instance behind both
```

[Keyed services](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/KeyedServices.md) ·
[TryAdd](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/TryAddPattern.md) ·
[Several service types](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/MultipleInterfaceRegistration.md)

### Open generics and decorators

```csharp
[OpenGenericRegistration(ServiceLifetime.Scoped)]
public class Repository<T> : IRepository<T> { /* ... */ }               // IRepository<> -> Repository<>

[DecoratorService<IOrderService>(Order = 1)]
public class LoggingOrderService(IOrderService inner) : IOrderService   // wraps the registered IOrderService
{
    public Order? Find(int id) => inner.Find(id);
}
```

[Open generics](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/OpenGenerics.md) ·
[Decorators](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/DecoratorPattern.md)

### Conditions and profiles

Register a class only when configuration, the environment or your own rule says so.

```csharp
[ServiceRegistration(ServiceLifetime.Singleton)]
[ConditionalService("Cache:Provider", "Redis")]
public class RedisCache : ICache { /* ... */ }

public class BetaEnabled : IServiceCondition
{
    public bool Evaluate(IConditionalContext context) =>
        context.Environment.IsStaging() && context.FeatureEnabled("Beta");
}

[ServiceRegistration(ServiceLifetime.Scoped)]
[ConditionalService<BetaEnabled>]
public class BetaDashboard : IBetaDashboard { /* ... */ }

[ServiceRegistration(ServiceLifetime.Scoped, Profile = "Development")]
public class ConsoleEmailSender : IEmailSender { /* ... */ }

[ServiceRegistration(ServiceLifetime.Singleton, IgnoreInTests = true)]
public class ExternalApiClient : IExternalApiClient { /* ... */ }
```

```csharp
builder.Services.AddAutoServices(options =>
{
    options.Configuration = builder.Configuration;   // read by [ConditionalService]
    options.Profile = builder.Environment.EnvironmentName;
});
```

[Conditional registration](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/ConditionalRegistration.md)

### Naming conventions and plugins

Teach discovery your own conventions with `INamingConvention`, or register classes without attributes with an
`IServiceDiscoveryPlugin`. Plugin results go through the same filters, decorators and scope validation as attributed
classes.

[Naming conventions](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/NamingConventions.md) ·
[Plugins](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/PluginDevelopment.md)

### Scope validation

Catch a singleton that captures a scoped service while the app starts, not under load.

```csharp
builder.Services.AddAutoServices(options =>
{
    options.EnableScopeValidation = true;   // singleton -> scoped is a violation, singleton -> transient a warning
    options.ThrowOnScopeViolation = true;
});
```

[Scope validation](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/ScopeValidation.md)

## Fluent configuration

When options are not enough, the fluent builder reads like a sentence:

```csharp
builder.Services.ConfigureAutoServices()
    .FromAssemblies(typeof(Program).Assembly)
    .WithProfile(ctx => ctx.Environment ?? "Production")
    .WithConfiguration(builder.Configuration)
    .When("Features:AutoDiscovery", "true")          // nothing is discovered unless this holds
    .ExcludeNamespaces("MyApp.Internal.*")
    .WithNamingConvention<SuffixConvention>()
    .WithPlugin<LegacyServicesPlugin>()
    .WithScopeValidation(throwOnViolation: true)
    .Apply();
```

Every entry point, fluent or not, runs the same discovery pipeline, so they register the same services.
[Fluent configuration](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/FluentConfiguration.md)

## See what happened

### Discovery report

```csharp
builder.Services.AddAutoServices(options =>
    options.OnDiscoveryCompleted = report => Console.WriteLine(report.GenerateTextReport()));
```

```text
=== Discovery Report ===
Operation: Register
Duration: 10.6ms
Assemblies scanned: 1
  MyApp (cache: Generated, 2.1ms)
Services: 10
  IOrderService -> OrderService (Scoped, rule: InterfaceNameConvention)
  IPaymentGateway -> StripeGateway (Scoped, key: stripe, rule: SingleInterface)
  IAuditLog -> AuditLog (Singleton, rule: Explicit)
  IRepository`1 -> Repository`1 (Scoped, rule: InterfaceNameConvention)
  ...
Decorators: 1
  LoggingOrderService decorates IOrderService (order 1)
Skipped: 3
  RedisCache: condition_failed
  BetaDashboard: condition_failed
  ConsoleEmailSender: profile_mismatch
```

`cache: Generated` means the assembly was read from its compile-time manifest. When a class is missing, the
skip reason tells you why.
[Discovery report](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/DiscoveryReport.md)

### Verify the container in a unit test

```csharp
var services = new ServiceCollection();
services.AddAutoServices(typeof(Program).Assembly);

services.VerifyAutoServices(o => o.AssumeAvailable.Add(typeof(ILogger<>)))
        .ThrowIfInvalid();   // fails with the consumer, the parameter and the missing service
```

Keyed services, open generics, `IEnumerable<T>`, optional parameters and scope rules are all checked.
[Verification](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/Verification.md)

### Telemetry

Spans (`discover`, `scan {Assembly}`, `plugin {Plugin}`) and metrics such as
`fs.auto_service_discovery.discovery.duration` and `fs.auto_service_discovery.services.registered`, in seconds and
with bounded tag cardinality. No OpenTelemetry package is required by the library; subscribe from your app:

```csharp
builder.Services.AddOpenTelemetry()
    .WithTracing(t => t.AddSource(AutoServiceDiscoveryTelemetry.ActivitySourceName))
    .WithMetrics(m => m.AddMeter(AutoServiceDiscoveryTelemetry.MeterName));
```

Logs use source-generated `[LoggerMessage]` methods with stable event ids, and every duration comes from an
injectable `TimeProvider`.
[Telemetry](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/Telemetry.md)

## Compile-time manifest and analyzers

Reference the package and both are on. Nothing to configure.

```csharp
[ServiceRegistration<IOrderService>(ServiceLifetime.Scoped)]
public class InvoiceService { }
// warning ASD002: 'InvoiceService' does not implement its explicit service type 'IOrderService';
//                 discovery skips the class
```

| Id | Reports |
|---|---|
| ASD001 | Decorator does not implement the type it decorates |
| ASD002 | Explicit service type not implemented by the class |
| ASD003 | Plain and generic form of the same attribute on one class |
| ASD004 | `[ServiceRegistration]` on a generic type definition (use `[OpenGenericRegistration]`) |
| ASD005 | Unusable `[ConditionalService(typeof(X))]` condition type |
| ASD006 | Discovery attribute on an abstract or static class |

The rules are warnings and only fire where discovery would skip the class at run time anyway. With
`TreatWarningsAsErrors` they stop the build; fix the attribute or lower the rule in `.editorconfig`
(`dotnet_diagnostic.ASD006.severity = suggestion`). To turn off the manifest, set
`<AutoServiceDiscoveryGenerateManifest>false</AutoServiceDiscoveryGenerateManifest>`; discovery then falls back to
reflection.
[Source generation and analyzers](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/SourceGeneration.md)

## Limits

- **Not trim or AOT safe.** Interfaces, constructors and decorators are still resolved by reflection, with or without
  the manifest. Entry points carry `[RequiresUnreferencedCode]`.
- **Discovery runs at registration time**, inside `AddAutoServices()`, before the host starts. Telemetry listeners
  created later miss the startup discovery; the [Telemetry](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/Telemetry.md)
  page shows how to capture it.

## Requirements and versions

The package major version follows the .NET version it targets.

| FS.AutoServiceDiscovery.Extensions | Target framework |
|---|---|
| 11.x | `net11.0` |
| 10.x | `net10.0` |

Coming from 10.x? 11.0 has breaking changes; the
[upgrade guide](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/migration/upgrading.md)
walks through each one, and the [changelog](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/CHANGELOG.md)
lists every change.

## Documentation

Start at the [documentation index](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/README.md),
or jump to [Getting started](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/GettingStarted.md)
and [Troubleshooting](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/Troubleshooting.md).

## Contributing, security, license

Issues and pull requests are welcome: read [CONTRIBUTING.md](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/CONTRIBUTING.md) first.
Report vulnerabilities as described in [SECURITY.md](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/SECURITY.md).
Licensed under [MIT](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/LICENSE).

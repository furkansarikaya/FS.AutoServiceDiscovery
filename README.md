# FS.AutoServiceDiscovery.Extensions

[![NuGet](https://img.shields.io/nuget/v/FS.AutoServiceDiscovery.Extensions.svg)](https://www.nuget.org/packages/FS.AutoServiceDiscovery.Extensions)
[![Downloads](https://img.shields.io/nuget/dt/FS.AutoServiceDiscovery.Extensions.svg)](https://www.nuget.org/packages/FS.AutoServiceDiscovery.Extensions)
[![Build](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/actions/workflows/build.yml/badge.svg)](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/LICENSE)
[![.NET 11](https://img.shields.io/badge/.NET-11-512BD4.svg)](https://dotnet.microsoft.com/)

Attribute-driven service registration for `IServiceCollection`. Mark a class, call `AddAutoServices()` once, and the
library finds and registers it, with keyed services, open generics, decorators, conditions, profiles, scope
validation, a discovery report, OpenTelemetry-compatible telemetry and an optional compile-time manifest.

```bash
dotnet add package FS.AutoServiceDiscovery.Extensions
```

## Requirements

- **.NET 11** (`net11.0`) for 11.x. Projects on .NET 10 keep using 10.x: `dotnet add package FS.AutoServiceDiscovery.Extensions --version "10.*"`.
- **No dependencies beyond `Microsoft.Extensions.Configuration.Binder`.** Dependency injection, logging and
  configuration abstractions are part of the .NET 11 shared framework. The package does not reference a container
  implementation, an OpenTelemetry package or Roslyn at run time.

## Quick start

```csharp
using FS.AutoServiceDiscovery.Extensions;
using FS.AutoServiceDiscovery.Extensions.Attributes;
using Microsoft.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAutoServices();          // scans the assembly that makes this call

var app = builder.Build();
app.MapGet("/orders/{id:int}", (int id, IOrderService orders) => orders.Find(id));
app.Run();

public interface IOrderService
{
    string Find(int id);
}

[ServiceRegistration(ServiceLifetime.Scoped)]
public class OrderService : IOrderService
{
    public string Find(int id) => $"order {id}";
}
```

`OrderService` is registered as `IOrderService` (scoped): the interface named `I{ClassName}` wins, then a single
non-framework interface, then the class itself. Details: [Getting started](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/GettingStarted.md).

## Feature tour

### Attributes and lifetimes

```csharp
[ServiceRegistration(ServiceLifetime.Singleton)]
public class Clock : IClock { /* ... */ }

[ServiceRegistration]                       // no lifetime: AutoServiceOptions.DefaultLifetime (Scoped)
public class Mailer : IMailer { /* ... */ }

[ServiceRegistration<IAuditLog>(ServiceLifetime.Singleton)]   // generic form: the service type is a type argument
public class AuditLog : IAuditLog { /* ... */ }
```

`[ServiceRegistration]`, `[DecoratorService]` and `[ConditionalService]` have generic forms, and the attributes
have options such as `Order`, `Profile` and `IgnoreInTests`. See [Service registration](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/ServiceRegistration.md).

### Keyed services, TryAdd, several service types

```csharp
[ServiceRegistration(ServiceLifetime.Scoped, ServiceKey = "stripe")]
public class StripeGateway : IPaymentGateway { /* ... */ }

[ServiceRegistration(ServiceLifetime.Singleton, UseTryAdd = true)]      // skipped when already registered
public class DefaultCache : ICache { /* ... */ }

[ServiceRegistration(ServiceLifetime.Scoped, ServiceTypes = new[] { typeof(IReader), typeof(IWriter) })]
public class Store : IReader, IWriter { /* ... */ }                      // one instance behind both services
```

[Keyed services](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/KeyedServices.md), [TryAdd](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/TryAddPattern.md),
[multiple service types](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/MultipleInterfaceRegistration.md).

### Open generics and decorators

```csharp
[OpenGenericRegistration(ServiceLifetime.Scoped)]
public class Repository<T> : IRepository<T> { /* ... */ }               // IRepository<> -> Repository<>

[DecoratorService<IOrderService>(Order = 1)]
public class LoggingOrderService(IOrderService inner) : IOrderService   // wraps the registered IOrderService
{
    public string Find(int id) => inner.Find(id);
}
```

[Open generics](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/OpenGenerics.md), [decorators](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/DecoratorPattern.md).

### Profiles and tests

```csharp
[ServiceRegistration(ServiceLifetime.Scoped, Profile = "Development")]
public class ConsoleSender : IEmailSender { /* ... */ }

[ServiceRegistration(ServiceLifetime.Scoped, Profile = "Production")]
public class SmtpSender : IEmailSender { /* ... */ }

[ServiceRegistration(ServiceLifetime.Singleton, IgnoreInTests = true)]  // skipped when IsTestEnvironment is set
public class ExternalApiClient : IExternalApiClient { /* ... */ }
```

```csharp
services.AddAutoServices(options =>
{
    options.Profile = "Production";
    options.IsTestEnvironment = false;
});
```

### Conditions

```csharp
[ServiceRegistration(ServiceLifetime.Singleton)]
[ConditionalService("Cache:Provider", "Redis")]                         // configuration key / value
public class RedisCache : ICache { /* ... */ }

public class BetaEnabled : IServiceCondition                           // a condition type
{
    public bool Evaluate(IConditionalContext context) =>
        context.Environment.IsStaging() && context.FeatureEnabled("Beta");
}

[ServiceRegistration(ServiceLifetime.Scoped)]
[ConditionalService<BetaEnabled>]                                       // or [ConditionalService(typeof(BetaEnabled))]
public class BetaDashboard : IBetaDashboard { /* ... */ }
```

```csharp
services.AddAutoServices(options =>
{
    options.Configuration = configuration;
    options.CustomConditions["tenant-ready"] = context => context.GetConfigValue("Tenant:Ready", false);
});
```

All conditions on a class must hold. See [Conditional registration](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/ConditionalRegistration.md).

### Fluent builder

```csharp
services.ConfigureAutoServices()
    .FromAssemblies(typeof(Program).Assembly)
    .WithProfile("Production")
    .WithConfiguration(configuration)
    .When("Features:AutoDiscovery", "true")                  // nothing is discovered unless this holds
    .ExcludeNamespaces("MyApp.Internal.*")
    .WithDefaultLifetime(ServiceLifetime.Scoped)
    .WithScopeValidation(throwOnViolation: true)
    .Apply();
```

[Fluent configuration](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/FluentConfiguration.md).

### Naming conventions and plugins

```csharp
services.ConfigureAutoServices()
    .FromAssemblies(typeof(Program).Assembly)
    .WithNamingConvention<SuffixConvention>()                // INamingConvention, public parameterless constructor
    .WithPlugin<MyPlugin>()                                  // IServiceDiscoveryPlugin, public parameterless constructor
    .Apply();
```

[Naming conventions](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/NamingConventions.md), [plugins](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/PluginDevelopment.md).

### Scan cache and performance

The assembly scan cache (on by default) keeps the candidate types of an assembly per process; assemblies read from a
generated manifest skip it. Four or more assemblies are scanned in parallel. See
[Advanced caching](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/AdvancedCaching.md) and [Performance](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/PerformanceOptimization.md).

### Scope validation

```csharp
services.AddAutoServices(options =>
{
    options.EnableScopeValidation = true;     // singleton -> scoped is a violation, singleton -> transient a warning
    options.ThrowOnScopeViolation = true;
});
```

[Scope validation](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/ScopeValidation.md).

### Discovery report

```csharp
services.AddAutoServices(options =>
    options.OnDiscoveryCompleted = report => Console.WriteLine(report.GenerateTextReport()));
```

What was registered, from which rule, what was skipped and why, which assemblies came from the cache or a manifest.
[Discovery report](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/DiscoveryReport.md).

### Verify the container in a test

```csharp
var services = new ServiceCollection();
services.AddAutoServices(typeof(Program).Assembly);
services.VerifyAutoServices(o => o.AssumeAvailable.Add(typeof(ILogger<>))).ThrowIfInvalid();
```

Checks that every registered class can be constructed from the registrations, without building a provider.
[Verification](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/Verification.md).

### Telemetry

`ActivitySource` and `Meter` named `FS.AutoServiceDiscovery`, with spans (`discover`, `scan {Assembly}`,
`plugin {Plugin}`) and metrics under `fs.auto_service_discovery.`. No OpenTelemetry package is needed:

```csharp
builder.Services.AddOpenTelemetry()
    .WithTracing(t => t.AddSource(AutoServiceDiscoveryTelemetry.ActivitySourceName))
    .WithMetrics(m => m.AddMeter(AutoServiceDiscoveryTelemetry.MeterName));
```

Discovery runs while services are registered, before the host starts its providers: read
[Telemetry](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/Telemetry.md) for how to see the startup discovery. Logging uses source-generated `[LoggerMessage]`
messages with stable event ids; durations come from an injectable `TimeProvider`.

### Compile-time manifest and analyzers

The package ships a source generator and analyzer. In every project that references the package the generator writes
a manifest of the classes carrying discovery attributes, so discovery does not reflect over every type of the
assembly, and the analyzer reports mistakes at build time:

| Id | Reports |
|---|---|
| ASD001 | decorator does not implement the type it decorates |
| ASD002 | explicit service type not implemented by the class |
| ASD003 | plain and generic form of the same attribute on one class |
| ASD004 | `[ServiceRegistration]` on a generic type definition |
| ASD005 | unusable `[ConditionalService(typeof(X))]` condition type |
| ASD006 | discovery attribute on an abstract or static class |

The rules are warnings and only fire where discovery would skip the class at run time anyway. With
`TreatWarningsAsErrors` they stop the build: fix the attribute, or lower a rule in `.editorconfig`
(`dotnet_diagnostic.ASD006.severity = suggestion`), `<NoWarn>` or `<WarningsNotAsErrors>ASD006</WarningsNotAsErrors>`.

Opt out of the manifest with `<AutoServiceDiscoveryGenerateManifest>false</AutoServiceDiscoveryGenerateManifest>`.
The library is **not** trim or AOT safe either way. [Source generation](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/SourceGeneration.md).

## Documentation

The [documentation index](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/README.md) lists every page. Upgrading from 10.x: [upgrade guide](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/docs/migration/upgrading.md).
Release history: [CHANGELOG.md](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/CHANGELOG.md).

## Versions

| FS.AutoServiceDiscovery.Extensions | Target framework |
|---|---|
| 11.x | `net11.0` |
| 10.x | `net10.0` |

## Contributing and security

See [CONTRIBUTING.md](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/CONTRIBUTING.md) and [SECURITY.md](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/SECURITY.md).

## License

[MIT](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/blob/main/LICENSE)

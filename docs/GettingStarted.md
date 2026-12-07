# Getting Started

FS.AutoServiceDiscovery.Extensions registers services in an `IServiceCollection` from attributes and conventions, so
you do not maintain a list of `AddScoped`/`AddSingleton` calls by hand.

## Requirements

- .NET 11 (`net11.0`). On .NET 10 use FS.AutoServiceDiscovery.Extensions 10.x.
- A project that already uses `Microsoft.Extensions.DependencyInjection` (ASP.NET Core, the Generic Host, or a plain
  `ServiceCollection`).

The only package dependency is `Microsoft.Extensions.Configuration.Binder`. The dependency injection, logging and
configuration abstractions come from the .NET 11 shared framework. The package does not bring a container
implementation: ASP.NET Core and the Generic Host include one; a plain console app that calls
`BuildServiceProvider()` adds the `Microsoft.Extensions.DependencyInjection` package itself.

## Install

```bash
dotnet add package FS.AutoServiceDiscovery.Extensions
```

## Your first service

```csharp
using FS.AutoServiceDiscovery.Extensions;
using FS.AutoServiceDiscovery.Extensions.Attributes;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddAutoServices();                 // no assembly given: scans the assembly that calls AddAutoServices

using var provider = services.BuildServiceProvider();
using var scope = provider.CreateScope();
Console.WriteLine(scope.ServiceProvider.GetRequiredService<IGreeter>().Greet("world"));

public interface IGreeter
{
    string Greet(string name);
}

[ServiceRegistration(ServiceLifetime.Scoped)]
public class Greeter : IGreeter
{
    public string Greet(string name) => $"Hello, {name}!";
}
```

`Greeter` is registered as `IGreeter` with a scoped lifetime.

## What gets registered

Discovery looks at every **concrete class** that carries `[ServiceRegistration]`, `[OpenGenericRegistration]` or
`[DecoratorService]` (plain or generic form). Attributes are **not inherited**: a subclass of an attributed class is
only registered if it carries the attribute itself. Abstract classes and static classes are never registered.
Non-public nested classes are.

For each class the service type is chosen in this order:

1. `ServiceTypes` (several types) or `ServiceType` on the attribute, or the type argument of
   `[ServiceRegistration<TService>]`
2. a naming convention you configured (fluent `WithNamingConvention`, see [Naming conventions](NamingConventions.md))
3. the interface named `I{ClassName}`
4. the single implemented interface that is not a framework interface (`System`, `System.*` and `Microsoft.*`
   namespaces are framework interfaces)
5. the class itself

## Where to scan

```csharp
services.AddAutoServices();                                         // the calling assembly
services.AddAutoServices(typeof(Program).Assembly);                 // given assemblies
services.AddAutoServices(typeof(Program).Assembly, typeof(Greeter).Assembly);
services.AddAutoServices(options => options.Profile = "Production", typeof(Program).Assembly);
```

Fluent form: `services.ConfigureAutoServices()...Apply()`, see [Fluent configuration](FluentConfiguration.md). Without
`FromAssemblies(...)` it also scans the calling assembly.

## Options at a glance

`AutoServiceOptions` (namespace `FS.AutoServiceDiscovery.Extensions.Configuration`):

| Option | Default | Meaning |
|---|---|---|
| `Profile` | `null` | Active profile; classes with another `Profile` are skipped |
| `IsTestEnvironment` | `false` | Skips classes marked `IgnoreInTests = true` |
| `EnvironmentName` | `null` | Environment name conditions see; `null` reads `ASPNETCORE_ENVIRONMENT`, then `DOTNET_ENVIRONMENT` ([details](ConditionalRegistration.md#the-context)) |
| `DefaultLifetime` | `Scoped` | Lifetime of attributes declared without one |
| `UseTryAddByDefault` | `false` | Every registration behaves as `UseTryAdd = true` |
| `Configuration` | `null` | `IConfiguration` for `[ConditionalService("key", "value")]` and conditions |
| `CustomConditions` | empty | Named conditions, see [Conditional registration](ConditionalRegistration.md) |
| `TypeExcludeFilters` / `TypeIncludeFilters` | empty | Type predicates; a type matching an exclude filter is skipped even if an include filter matches |
| `EnableScopeValidation` / `ThrowOnScopeViolation` | `false` | See [Scope validation](ScopeValidation.md) |
| `EnablePerformanceOptimizations` | `true` | Use the assembly scan cache, see [Advanced caching](AdvancedCaching.md) |
| `CustomCache` | `null` | Replaces the process-wide scan cache |
| `EnableParallelProcessing` / `MaxDegreeOfParallelism` | `true` / `null` | Four or more assemblies are scanned in parallel; `MaxDegreeOfParallelism` must be at least 1 |
| `EnableLogging` / `LoggerFactory` | `true` / `null` | See [Troubleshooting](Troubleshooting.md#logging) |
| `TimeProvider` | `TimeProvider.System` | Clock for every duration discovery measures |
| `MeterFactory` | `null` | Creates the meter, see [Telemetry](Telemetry.md) |
| `OnDiscoveryCompleted` | `null` | Receives a [`DiscoveryReport`](DiscoveryReport.md) |

## Check what happened

```csharp
services.AddAutoServices(options => options.OnDiscoveryCompleted = report => Console.WriteLine(report.GenerateTextReport()));
```

The report lists the registered services, why each class was skipped and which assemblies were scanned. In a test,
[`VerifyAutoServices`](Verification.md) checks that every registered class can be constructed.

## Next steps

- [Service registration](ServiceRegistration.md): every attribute property
- [Keyed services](KeyedServices.md), [TryAdd](TryAddPattern.md), [multiple service types](MultipleInterfaceRegistration.md),
  [open generics](OpenGenerics.md), [decorators](DecoratorPattern.md)
- [Conditional registration](ConditionalRegistration.md) and [fluent configuration](FluentConfiguration.md)
- [Source generation and analyzers](SourceGeneration.md)

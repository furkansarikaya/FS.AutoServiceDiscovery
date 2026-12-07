# FS.AutoServiceDiscovery.Extensions documentation

Everything on these pages describes FS.AutoServiceDiscovery.Extensions 11.x (`net11.0`). Code samples use the real
API; if a sample and the library disagree, that is a documentation bug, please
[open an issue](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/issues).

## Start here

| Page | What it covers |
|---|---|
| [Getting started](GettingStarted.md) | Install, first service, how service types are chosen, the options |
| [Service registration](ServiceRegistration.md) | `[ServiceRegistration]`: lifetimes, generic form, profiles, order, filters |
| [Troubleshooting](Troubleshooting.md) | Why a class is not registered, errors, logging event ids |
| [Public API index](ApiIndex.md) | Every public type and the page that explains it |

## Registration features

| Page | What it covers |
|---|---|
| [Keyed services](KeyedServices.md) | `ServiceKey`, `[FromKeyedServices]` |
| [TryAdd](TryAddPattern.md) | `UseTryAdd`, `UseTryAddByDefault`, modular defaults |
| [Multiple service types](MultipleInterfaceRegistration.md) | `ServiceTypes`, one shared instance |
| [Open generics](OpenGenerics.md) | `[OpenGenericRegistration]` |
| [Decorators](DecoratorPattern.md) | `[DecoratorService]`, ordering |
| [Conditional registration](ConditionalRegistration.md) | Config key/value, condition types, custom conditions, fluent `When` |

## Configuration and extension

| Page | What it covers |
|---|---|
| [Fluent configuration](FluentConfiguration.md) | `ConfigureAutoServices()`, every method, validation rules |
| [Naming conventions](NamingConventions.md) | `INamingConvention`, the resolver |
| [Plugins](PluginDevelopment.md) | `IServiceDiscoveryPlugin`, `AddAutoServicesWithPlugin`, the coordinator |
| [Scope validation](ScopeValidation.md) | Captive dependencies, `ScopeValidator` |

## Checking and observing

| Page | What it covers |
|---|---|
| [Discovery report](DiscoveryReport.md) | `OnDiscoveryCompleted`, `DiscoveryReport` |
| [Verification](Verification.md) | `VerifyAutoServices` in tests |
| [Telemetry](Telemetry.md) | Spans, metrics, tags, units, subscribing |
| [Performance metrics collector](PerformanceMonitoring.md) | `IPerformanceMetricsCollector` and `PerformanceMetricsSummary` |

## Performance and internals

| Page | What it covers |
|---|---|
| [Source generation and analyzers](SourceGeneration.md) | The compile-time manifest, ASD001-ASD006, trimming and AOT |
| [Assembly scan cache](AdvancedCaching.md) | `IAssemblyScanCache`, statistics |
| [Performance](PerformanceOptimization.md) | Parallel scanning, `AddAutoDiscoveryInfrastructure`, `IOptimizedDiscoveryService` |
| [System architecture](SystemArchitecture.md) | The pipeline, process-wide state, extension points |

## Migration

| Page | What it covers |
|---|---|
| [Upgrading](migration/upgrading.md) | Version/framework table, 10.x to 11.0, telemetry name mapping |
| [Changelog](../CHANGELOG.md) | Every change per release |

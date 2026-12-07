# Upgrading

## Version compatibility

The major version of FS.AutoServiceDiscovery.Extensions matches the .NET version it targets. Each major version
targets exactly one framework.

| FS.AutoServiceDiscovery.Extensions | Target framework | Highlights |
|---|---|---|
| 11.x | `net11.0` | One discovery pipeline, generic attributes, condition types, `DiscoveryReport`, `VerifyAutoServices`, OpenTelemetry-compatible telemetry, `TimeProvider`/`IMeterFactory` injection, `[LoggerMessage]` logging, compile-time manifest generator and ASD001-ASD006 analyzers, no dependencies beyond `Microsoft.Extensions.Configuration.Binder` |
| 10.x | `net10.0` | Keyed services, TryAdd, multiple service types, open generics, decorators, scope validation, metrics |

Pick the package version that matches your target framework:

```xml
<PackageReference Include="FS.AutoServiceDiscovery.Extensions" Version="11.*" />   <!-- net11.0 -->
<PackageReference Include="FS.AutoServiceDiscovery.Extensions" Version="10.*" />   <!-- net10.0 -->
```

## Upgrading from 10.x to 11.0

1. **Move the project to .NET 11** (`<TargetFramework>net11.0</TargetFramework>`). 11.x targets `net11.0` only; on
   .NET 10 stay on 10.x.
2. **Update the package**: `dotnet add package FS.AutoServiceDiscovery.Extensions --version 11.0.0`.
3. **Dependencies.** The package no longer references `Microsoft.Extensions.DependencyInjection`,
   `Microsoft.Extensions.DependencyModel` or the abstractions packages; only
   `Microsoft.Extensions.Configuration.Binder` is left. The abstractions are part of the .NET 11 shared framework. If
   your project references them explicitly, the SDK reports NU1510 and you can remove those references. A console
   application that calls `BuildServiceProvider()` must now reference `Microsoft.Extensions.DependencyInjection`
   itself (ASP.NET Core and the Generic Host already include it).
4. **Build, fix the compile errors** with the table below, then **run your tests**. Most applications that only use the
   attributes and `AddAutoServices` compile unchanged. After the first run, print the [discovery report](../DiscoveryReport.md):
   it shows anything discovery now skips.
5. **New build warnings.** The analyzer reports ASD001-ASD006 for attribute mistakes that discovery already skipped
   in 10.x with a log message. With `TreatWarningsAsErrors` they stop the build: fix the attribute, or suppress the
   rule ([Source generation](../SourceGeneration.md#severity-and-suppression)).

### Breaking changes

#### Registration behavior

| Change | What to do |
|---|---|
| A Singleton or Scoped class with several `ServiceTypes` is registered once and every service type forwards to it with a factory descriptor, so all resolve the **same** instance (per scope for Scoped). The forwarding descriptors have no `ImplementationType`. Transient classes keep one type registration per service type. | Nothing for resolution. Code or tests that inspect `ServiceDescriptor.ImplementationType`, or that expected one instance per service type, must adapt ([Multiple service types](../MultipleInterfaceRegistration.md)). |
| Attributes are read with `inherit: false` and declared `Inherited = false`: a subclass of a `[ServiceRegistration]` class is no longer registered unless it carries the attribute itself. | Put the attribute on every concrete class that should be registered. |
| `[ServiceRegistration]` on a generic type definition is skipped with a warning (event 105, ASD004). It used to be skipped silently on one path and registered as an unusable descriptor on the other. | Use `[OpenGenericRegistration]`. |
| `[ServiceRegistration]` whose explicit `ServiceType`/`ServiceTypes` the class does not implement is skipped with a warning (event 107, ASD002) instead of failing when the provider is built. A class with both the plain and the generic form of an attribute is skipped (event 106, ASD003). | Fix the attribute. |
| `[ConditionalService]` now applies to open generic registrations and to decorators (decorators ignored it before; open generics ignored it when optimizations were off). | Check conditions on those classes. |
| `UseTryAddByDefault` now applies to open generic registrations on every path. | Nothing, unless you relied on open generics being added twice. |
| The `ServiceType` property of `ServiceRegistrationAttribute` is `virtual`. | Recompile. |
| Interfaces without a namespace are user interfaces, and only `System`, `System.*` and `Microsoft.*` interfaces are excluded when choosing a service type (`Systems.*` used to be excluded, `Microsoft.*` was not). | Check the service type of classes implementing such interfaces in the report. |

#### Entry points and options

| Change | What to do |
|---|---|
| One discovery pipeline: `AddAutoServices`, `AddAutoServicesWithPerformanceOptimizations`, `AddAutoServicesWithCustomOptimizations`, `AddAutoServicesWithPlugin(s)`, `ConfigureAutoServices().Apply()` and `IOptimizedDiscoveryService` run the same engine. | Nothing; behavior no longer depends on the entry point. |
| `EnablePerformanceOptimizations` only means "use the assembly scan cache" (`CustomCache` or the process-wide default). It never changes what is registered. | Nothing. |
| `AddAutoServicesWithCustomOptimizations(cache, scanner, ...)` lost the `OptimizedTypeScanner` parameter: it is `AddAutoServicesWithCustomOptimizations(cache, configureOptions, assemblies)`. | Drop the scanner argument. |
| `ServiceRegistrationAttribute.Lifetime` and `OpenGenericRegistrationAttribute.Lifetime` are `ServiceLifetime?` (`null` for an attribute declared without a lifetime). | Use `attribute.Lifetime ?? ServiceLifetime.Scoped` where you read them. |
| `ConditionalServiceAttribute(Expression<Func<IConditionalContext, bool>>)`, `ConditionExpression` and `IsExpressionBased` are removed (attribute arguments cannot be lambdas, so the constructor was unusable). | Use `[ConditionalService(typeof(TCondition))]` or `[ConditionalService<TCondition>]` ([Conditional registration](../ConditionalRegistration.md)). |
| `AddAutoServicesWithPlugin<TPlugin>()` requires `TPlugin : new()` and creates the plugin directly. It no longer registers `TPlugin` as a transient service or builds a temporary `ServiceProvider` from the collection being configured. | Give the plugin a public parameterless constructor, or pass an instance (`AddAutoServicesWithPlugin(new MyPlugin(dependency), ...)`). |
| Fluent `WithPlugin<TPlugin>()` and `WithNamingConvention<TNamingConvention>()` require a public parameterless constructor (`new()`); the instance is created when the method is called. | Same: pass an instance. |
| `AddAutoServicesWithPlugin(s)` also runs attribute discovery on the given assemblies (as documented), and plugin registrations go through the same registration stage: `ServiceKey`, `UseTryAdd`/`UseTryAddByDefault`, decorators (`IsDecorator`) and scope validation apply. | Check what your plugins return. |
| Plugin results are filtered like attributed classes: the type include/exclude filters, `Profile`, `IgnoreInTests` (test environment) and `ConditionalAttributes` of each `ServiceRegistrationInfo` are evaluated, and a skipped result is reported with the usual skip reason. | A plugin that returned services regardless of profile, test environment or conditions no longer gets them registered; set the fields only when you want the filter. |
| Every plugin exception, `InvalidOperationException` included, is wrapped in `InvalidOperationException("Plugin '<name>' encountered an error during discovery: ...")`. Plugins with equal `Priority` run in `Name` order. | Update `catch` blocks and tests. |
| `EnableLogging = false` now silences all discovery logging (it only affected plugins before). | Nothing. |

#### Caches and the optimized service

| Change | What to do |
|---|---|
| `IAssemblyScanCache` caches the raw candidate types of an assembly (`IReadOnlyList<Type>`) instead of `ServiceRegistrationInfo`; options (filters, profile, conditions, conventions) are applied after the cache. | Custom caches implement the new signatures (`TryGetCachedResults(Assembly, out IReadOnlyList<Type>?)`, `CacheResults(Assembly, IReadOnlyList<Type>)`) ([Advanced caching](../AdvancedCaching.md)). |
| `MemoryAssemblyScanCache` keys entries by `Assembly` instance and no longer invalidates by file timestamp or size. `CacheStatistics.TotalCachedServices` counts cached candidate types. | Nothing. |
| `IOptimizedDiscoveryService.DiscoverServicesAsync` runs the shared pipeline and completes synchronously (it returns a completed task). It no longer removes "duplicate" registrations, and plugins run whenever the coordinator has plugins registered. | Nothing, unless you relied on the old de-duplication. |
| `OptimizedDiscoveryService`'s constructor no longer takes an `OptimizedTypeScanner`. | Resolve the service from the container, or drop the argument. |
| Assemblies read from a generated manifest bypass the scan cache: `CustomCache` is neither queried nor filled for them. | Tests that count cache lookups need an assembly without a manifest: set `AutoServiceDiscoveryGenerateManifest` to `false` in that project ([Source generation](../SourceGeneration.md#turning-it-off)). |

#### Time, constructors and interfaces

| Change | What to do |
|---|---|
| Time comes from an injected `TimeProvider`, never from `DateTime.UtcNow` or `Stopwatch`. `PluginInfo.RegistrationTime`, `PluginCoordinatorStatistics.StatisticsStartTime` and `ConfigurationContext.CreatedAt` no longer default to the current time; they are `default` until their creator sets them (`PluginCoordinator` and the fluent configuration do). | Only matters for objects you create yourself. |
| `PluginCoordinatorStatistics.StatisticsCollectionDuration` is a settable property filled by `GetStatistics()` (copied by `CreateSnapshot()`), no longer computed from the current time on every read. | Read it from `GetStatistics()`. |
| Constructors gained an optional trailing `TimeProvider? timeProvider = null` (source compatible, binary breaking): `PluginCoordinator`, `NamingConventionResolver`, `PerformanceMetricsCollector`, `NoOpPerformanceMetricsCollector`, `OptimizedDiscoveryService`, `FluentAutoServiceConfiguration`. `PluginCoordinator` and `OptimizedDiscoveryService` also take an optional trailing `IMeterFactory? meterFactory = null`. The container injects a registered `TimeProvider`/`IMeterFactory`. `PluginCoordinator` additionally takes an optional trailing `IEnumerable<IServiceDiscoveryPlugin>? plugins = null` that the container fills with the plugins added through `AddAutoDiscoveryInfrastructure` / `AddServiceDiscoveryPlugin<T>()`; they are registered like `RegisterPlugin` (a duplicate name throws when the coordinator is created). | Recompile referencing assemblies. |
| `PluginInfo.IsActive` and `PluginInfo.Metadata` are removed (`IsActive` was always `true`, `Metadata` always empty). `PluginInfo.LastExecutionTime` (set by `ExecutePlugins` after a successful run, from the coordinator's `TimeProvider`) and `PluginInfo.Version` (informational or assembly version of the plugin's assembly) are filled now. | Delete reads of `IsActive`/`Metadata`; use `GetRegisteredPlugins()` for what is registered. |
| `IFluentAutoServiceConfiguration` has new members: `WithLoggerFactory`, `WithTimeProvider`, `WithMeterFactory`, `OnDiscoveryCompleted` and `WithEnvironment`. | Implementers add them (rare; the builder is the usual implementation). |

#### Removed API

| Removed | What to do |
|---|---|
| `Diagnostics.AutoServiceDiscoveryMetrics` (public static class with the `Meter`, `ActivitySource` and instruments as fields) | Subscribe by name with `AutoServiceDiscoveryTelemetry.ActivitySourceName` / `MeterName` (both `"FS.AutoServiceDiscovery"`). Every span and instrument was renamed, see [Telemetry names](#telemetry-names). |
| `CacheConfiguration`, `UseCacheConfiguration` and `AutoDiscoveryInfrastructureOptions.CacheConfiguration` | Delete; no cache read them. |
| `AutoServiceOptions.EnablePerformanceMetrics` and `AutoServiceOptions.EnablePlugins` | Delete; nothing read them. Metrics collection is `AutoDiscoveryInfrastructureOptions.EnablePerformanceMetrics`; plugins run when you give them. |
| Fluent `WithKeyedServices()` | Delete; it did nothing. Keyed registration follows `ServiceKey`. |
| `OptimizedTypeScanner` and its registration in `AddAutoDiscoveryInfrastructure` | Delete. |
| `IOptimizedDiscoveryService.DiscoverServicesIncrementalAsync` and `PreloadAssembliesAsync` (they threw `NotImplementedException`), with `IncrementalDiscoveryResult` and `PreloadResult` | Delete. |

### Behavior changes from bug fixes

These were defects in 10.x. If your code depended on the old behavior it will notice:

- **Infrastructure services are singletons.** `AddAutoDiscoveryInfrastructure` registers `IPluginCoordinator`,
  `IOptimizedDiscoveryService` and `INamingConventionResolver` as singletons (they were transient, so a plugin passed
  to `RegisterPlugin` was lost on the next resolution and statistics restarted every time). Plugins and naming
  conventions registered in the container are resolved once, when the coordinator or resolver is first created; they
  must not depend on scoped services. Register your own implementation first to keep another lifetime (`TryAdd`).

- **Fluent settings now take effect.** `WithDefaultLifetime`, `WithNamingConvention` (both overloads) and
  `WithPlugin` (both overloads) were stored and ignored. Fluent `When(...)` conditions were stored and ignored: now all
  must be true, otherwise discovery registers nothing (attribute services and plugins).
- **Shared instances.** Singleton/Scoped classes with several `ServiceTypes` resolved a different instance per service
  type; they share one now, keyed registrations included.
- **Decorators wrap the last non-keyed registration.** A keyed registration added later used to be replaced by a
  non-keyed decorated descriptor, losing its key; with only keyed registrations the decorator is now skipped with a
  warning. Decorators resolve their constructor once and replace the decorated registration in place.
- **Scope validation** looks up keyed and non-keyed registrations separately, checks keyed consumers and
  `[FromKeyedServices]` parameters, validates decorated registrations, uses the open generic registration for a closed
  generic dependency, and checks every registration for `IEnumerable<T>`.
- **Entry points called without assemblies scan the assembly that called them.** Overloads that chained to another
  overload (`AddAutoServices(params)`, `AddAutoServicesWithPlugin`) scanned the library itself, and
  `ConfigureAutoServices().Apply()` without assemblies failed validation with "No assemblies specified".
- **Fluent `ExcludeNamespaces`:** `"Foo*"` and `"Foo.*"` match `Foo` and `Foo.*` but no longer `FooBar`; null entries
  no longer throw; blank and duplicate entries are ignored. Validation rules run against a refreshed context. The
  include/exclude filter warning now says that exclude filters win.
- **Service type choice.** The `I{ClassName}` convention looks only at non-framework interfaces (a class named
  `Disposable` was registered as `IDisposable` when optimizations were off).
- **Non-public nested classes** with `[ServiceRegistration]` are registered on every path.
- **Assemblies with partially loadable types** register the loadable types and log a warning on every path; other
  `GetTypes()` failures propagate (the default path used to swallow them and register nothing).
- **`ConditionalContext.GetConfigValue<T>(key, defaultValue)`** returns `defaultValue` for a missing value-type key (it
  returned `default(T)`).
- **Naming convention resolver** caches per `Type` instead of per full name: same-named types from different
  assemblies or load contexts no longer get each other's service type.
- **Scan cache and load contexts.** The same assembly loaded into two `AssemblyLoadContext`s no longer shares one cache
  entry, and caches no longer keep collectible assemblies alive.
- **Plugin coordinator.** Statistics update atomically; `StatisticsStartTime` is the coordinator's creation time;
  every `PluginResult.ExecutionTime` is set; a plugin with no relevant assemblies counts as successful; concurrent
  `RegisterPlugin` calls with one name let exactly one win; `GetRegisteredPlugins()` reports when each plugin was
  registered; a plugin's `DiscoverServices` result is enumerated once.
- **Performance metrics.** `RecordCustomMetric` updates min/max atomically, treats `0` as a valid minimum, tracks
  negative values and copies the tags of the first recording; durations are summed in ticks so sub-millisecond
  averages are no longer 0; `CacheMetrics` is no longer always empty; custom metrics and plugin warnings are reported.
- **Telemetry.** Scan durations of cache hits are measured (they were reported as zero) and include the cache lookup;
  the `ActivitySource`/`Meter` version is the assembly version (it was hard-coded to `10.0.2`).

### Telemetry names

10.x instruments and span; each has a new name. All new names start with `fs.auto_service_discovery.`, durations are
histograms in **seconds** (10.x used milliseconds), counters are `long` with UCUM units. Update dashboards and alerts.

| 10.x | 11.0 |
|---|---|
| span `ServiceDiscovery` (tags `assembly.count`, `services.registered`) | span `discover` (tags `fs.auto_service_discovery.operation`, `.assembly_count`, `.discovered_count`, `.skipped_count`, `.registered_count`, `.decorator_count`, `.outcome`, `error.type`) with child spans `scan {Assembly}` and `plugin {Plugin}` |
| `autoservice.discovery.duration` (ms) | `fs.auto_service_discovery.discovery.duration` (s; tags operation, outcome, `error.type`) |
| `autoservice.assembly.scan.duration` (ms, tag `assembly`) | `fs.auto_service_discovery.assembly.scan.duration` (s; tags `fs.auto_service_discovery.assembly`, `fs.auto_service_discovery.cache.result`; cache hits are recorded too) |
| `autoservice.assemblies.scanned` | the count of `fs.auto_service_discovery.assembly.scan.duration` |
| `autoservice.cache.hits`, `autoservice.cache.misses` | `fs.auto_service_discovery.cache.lookups` (`{lookup}`, tag `fs.auto_service_discovery.cache.result` = `hit`/`miss`) |
| `autoservice.services.registered` (tag `lifetime` = `Singleton`, ...) | `fs.auto_service_discovery.services.registered` (`{service}`; tags `fs.auto_service_discovery.service.lifetime` = `singleton`/`scoped`/`transient`, `.service.keyed`, `.service.open_generic`) |
| `autoservice.keyed.registrations` | `services.registered` with `service.keyed = true` |
| `autoservice.opengeneric.registrations` | `services.registered` with `service.open_generic = true` |
| `autoservice.services.skipped` (tag `reason`) | `fs.auto_service_discovery.services.skipped` (`{service}`, tag `fs.auto_service_discovery.skip.reason`; `conditional_failed` is now `condition_failed`; new reasons `decorator_target_missing`, `invalid_service_type`, `ambiguous_attribute`) |
| `autoservice.tryadd.prevented` | `fs.auto_service_discovery.services.duplicates_prevented` (`{service}`) |
| `autoservice.decorators.applied` | `fs.auto_service_discovery.decorators.applied` (`{decorator}`) |
| `autoservice.scope.violations`, `autoservice.scope.warnings` | `fs.auto_service_discovery.scope.violations` (`{violation}`), `fs.auto_service_discovery.scope.warnings` (`{warning}`); no longer recorded when zero |
| `autoservice.scope.validation.duration` (ms) | `fs.auto_service_discovery.scope_validation.duration` (s) |
| (none) | `fs.auto_service_discovery.plugin.duration` (s; tags plugin name, outcome, `error.type`) |

The source and meter names are unchanged: `"FS.AutoServiceDiscovery"`. Details: [Telemetry](../Telemetry.md).

### New in 11.0

| Feature | Docs |
|---|---|
| Generic attribute forms `[ServiceRegistration<T>]`, `[DecoratorService<T>]`, `[ConditionalService<TCondition>]` | [Service registration](../ServiceRegistration.md) |
| `[ConditionalService(typeof(TCondition))]`, `IServiceCondition`, `AutoServiceOptions.CustomConditions` | [Conditional registration](../ConditionalRegistration.md) |
| `[ServiceRegistration]` / `[OpenGenericRegistration]` without a lifetime and `AutoServiceOptions.DefaultLifetime` | [Service registration](../ServiceRegistration.md) |
| `AutoServiceOptions.LoggerFactory`, `[LoggerMessage]` logging with event ids | [Troubleshooting](../Troubleshooting.md#logging) |
| `EnableParallelProcessing`, `MaxDegreeOfParallelism` and `CustomCache` are honored | [Performance](../PerformanceOptimization.md) |
| `DiscoveryReport` through `OnDiscoveryCompleted` | [Discovery report](../DiscoveryReport.md) |
| `VerifyAutoServices` | [Verification](../Verification.md) |
| OpenTelemetry-compatible tracing and metrics, `TimeProvider`, `MeterFactory` | [Telemetry](../Telemetry.md) |
| Compile-time manifest generator and the ASD001-ASD006 analyzers | [Source generation](../SourceGeneration.md) |

The full list is in the [changelog](../../CHANGELOG.md).

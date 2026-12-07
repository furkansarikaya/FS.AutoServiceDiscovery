# Changelog

All notable changes to FS.AutoServiceDiscovery.Extensions are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/); the package major version follows the .NET version it targets.

## [11.0.0] - 2026-12-07

Targets `net11.0` only. Projects on .NET 10 keep using FS.AutoServiceDiscovery.Extensions 10.x. See the
[upgrade guide](docs/migration/upgrading.md).

### Breaking changes

- The package now ships analyzer rules ASD001–ASD006 (warnings). Each one marks an attribute that discovery already skipped at run time, so nothing that used to work is affected, but projects with `TreatWarningsAsErrors` now fail to build on such attributes. Fix the attribute, or lower the rule in `.editorconfig` (`dotnet_diagnostic.ASD006.severity = suggestion`), `<NoWarn>` or `<WarningsNotAsErrors>` ([Source generation](docs/SourceGeneration.md#severity-and-suppression)).
- Targets `net11.0` only. The package no longer depends on `Microsoft.Extensions.DependencyInjection` or the abstractions packages (they are part of the .NET 11 shared framework); the only package dependency is `Microsoft.Extensions.Configuration.Binder`.
- One discovery pipeline: `AddAutoServices`, `AddAutoServicesWithPerformanceOptimizations`, `AddAutoServicesWithCustomOptimizations`, `AddAutoServicesWithPlugin(s)`, `ConfigureAutoServices().Apply()` and `IOptimizedDiscoveryService` run the same engine. `EnablePerformanceOptimizations` now only means "use the assembly scan cache" and never changes what is registered.
- A Singleton or Scoped class with several `ServiceTypes` is registered once and every service type forwards to it, so all resolve the same instance (per scope for Scoped); the forwarding descriptors have no `ImplementationType`. Transient classes keep one registration per service type.
- Discovery attributes are read with `inherit: false` and are `Inherited = false`: a subclass of an attributed class is only registered if it carries the attribute itself.
- `[ServiceRegistration]` on a generic type definition is skipped with a warning (use `[OpenGenericRegistration]`). A class whose explicit service type it does not implement, or that carries both the plain and the generic form of an attribute, is skipped with a warning instead of failing later.
- `[ConditionalService]` now applies to open generic registrations and decorators; `UseTryAddByDefault` now applies to open generic registrations on every path.
- `ServiceRegistrationAttribute.Lifetime` and `OpenGenericRegistrationAttribute.Lifetime` are `ServiceLifetime?`; `ServiceRegistrationAttribute.ServiceType` is `virtual`.
- `ConditionalServiceAttribute(Expression<Func<IConditionalContext, bool>>)`, `ConditionExpression` and `IsExpressionBased` are removed (attribute arguments cannot be lambdas). Use `[ConditionalService(typeof(TCondition))]`.
- `AddAutoServicesWithPlugin<TPlugin>()`, fluent `WithPlugin<TPlugin>()` and `WithNamingConvention<TNamingConvention>()` require a public parameterless constructor (`new()`) and create the instance directly; `AddAutoServicesWithPlugin<TPlugin>()` no longer registers the plugin or builds a temporary `ServiceProvider`.
- `AddAutoServicesWithPlugin(s)` also runs attribute discovery on the given assemblies, and plugin registrations honor `ServiceKey`, `UseTryAdd`/`UseTryAddByDefault`, decorators and scope validation. Plugin exceptions are always wrapped in `InvalidOperationException("Plugin '<name>' encountered an error during discovery: ...")`; plugins with equal `Priority` run in `Name` order.
- `EnableLogging = false` silences all discovery logging (it only affected plugins before).
- `IAssemblyScanCache` caches the raw candidate types of an assembly (`IReadOnlyList<Type>`) instead of `ServiceRegistrationInfo`; options are applied after the cache. `MemoryAssemblyScanCache` keys entries by `Assembly` instance and no longer invalidates by file timestamp or size; `CacheStatistics.TotalCachedServices` counts candidate types. Assemblies read from a generated manifest bypass the cache.
- `AddAutoServicesWithCustomOptimizations` lost its `OptimizedTypeScanner` parameter: `AddAutoServicesWithCustomOptimizations(cache, configureOptions, assemblies)`.
- `IOptimizedDiscoveryService.DiscoverServicesAsync` completes synchronously, no longer removes "duplicate" registrations, and runs plugins whenever the coordinator has plugins registered.
- Times come from an injected `TimeProvider`. `PluginInfo.RegistrationTime`, `PluginCoordinatorStatistics.StatisticsStartTime` and `ConfigurationContext.CreatedAt` no longer default to the current time; `PluginCoordinatorStatistics.StatisticsCollectionDuration` is a settable property filled by `GetStatistics()`.
- Constructors gained optional trailing `TimeProvider? timeProvider = null` (`PluginCoordinator`, `NamingConventionResolver`, `PerformanceMetricsCollector`, `NoOpPerformanceMetricsCollector`, `OptimizedDiscoveryService`, `FluentAutoServiceConfiguration`) and `IMeterFactory? meterFactory = null` (`PluginCoordinator`, `OptimizedDiscoveryService`): source compatible, binary breaking. `OptimizedDiscoveryService` no longer takes an `OptimizedTypeScanner`.
- `IFluentAutoServiceConfiguration` has new members `WithLoggerFactory`, `WithTimeProvider`, `WithMeterFactory`, `OnDiscoveryCompleted` and `WithEnvironment`; implementers must add them.
- `Diagnostics.AutoServiceDiscoveryMetrics` is removed. Subscribe by name with `AutoServiceDiscoveryTelemetry.ActivitySourceName` / `MeterName` (both `"FS.AutoServiceDiscovery"`). Every span and instrument was renamed to OpenTelemetry style under the `fs.auto_service_discovery.` prefix, durations are in seconds: see the [telemetry name mapping](docs/migration/upgrading.md#telemetry-names).
- `PluginInfo.IsActive` (always `true`) and `PluginInfo.Metadata` (always empty) are removed; there is no activation concept to report. `LastExecutionTime` and `Version` were never filled and are now: `PluginCoordinator.ExecutePlugins` stamps the plugin with its `TimeProvider` after a successful run, and `Version` is the informational (else assembly) version of the plugin's assembly.
- `AddAutoDiscoveryInfrastructure` registers `IPluginCoordinator`, `IOptimizedDiscoveryService` and `INamingConventionResolver` as singletons (they were transient). The coordinator keeps its plugins and statistics and the resolver its cache, so a plugin passed to `RegisterPlugin` on one resolution was invisible to the next and statistics reset per resolution. `TryAdd` semantics are unchanged; `INamingConvention`, `IServiceDiscoveryPlugin`, `CacheStatistics` and `PerformanceMetricsSummary` stay transient. See [Plugin development](docs/PluginDevelopment.md#the-plugin-coordinator).

### Added

- Generic attribute forms: `[ServiceRegistration<TService>]`, `[DecoratorService<TService>]` and `[ConditionalService<TCondition>]`; `[ServiceRegistration]` and `[OpenGenericRegistration]` can be declared without a lifetime and use the new `AutoServiceOptions.DefaultLifetime` (default Scoped).
- Condition types: `IServiceCondition` with `[ConditionalService(typeof(TCondition))]`, and `AutoServiceOptions.CustomConditions` queried with `IConditionalContext.EvaluateCustomCondition(name)`. An unusable condition type fails with a clear `InvalidOperationException`, logged as a warning, and the class is not registered.
- `DiscoveryReport` (namespace `Reporting`) through `AutoServiceOptions.OnDiscoveryCompleted` and fluent `OnDiscoveryCompleted(...)`: assemblies with their scan cache result, registrations with the rule that chose the service type, skipped classes with a `DiscoverySkipReason`, duplicates prevented, applied decorators and scope validation.
- `IServiceCollection.VerifyAutoServices(...)`: checks in a test, without building a provider, that every registration can be constructed from the registrations (keyed, open generic, optional, `IEnumerable<T>` and container services included) and that the scope rules hold.
- Compile-time discovery manifest: a Roslyn source generator shipped in the package writes a manifest of every attributed class, so discovery reads an assembly without `GetTypes()` or attribute reflection and in the same order as a reflection scan. Opt out with `<AutoServiceDiscoveryGenerateManifest>false</AutoServiceDiscoveryGenerateManifest>`. Not trim or AOT safe either way.
- Analyzer diagnostics ASD001 to ASD006 for attributes discovery would skip at run time: decorator not implementing its target, explicit service type not implemented, plain and generic attribute on one class, `[ServiceRegistration]` on a generic definition, unusable condition type, attribute on an abstract or static class.
- OpenTelemetry-compatible tracing and metrics (`ActivitySource` and `Meter` named `FS.AutoServiceDiscovery`, no package dependency): `discover`, `scan {Assembly}` and `plugin {Plugin}` spans with outcome and `error.type`, and the instruments documented on `AutoServiceDiscoveryTelemetry`.
- `AutoServiceOptions.TimeProvider` and `MeterFactory` (fluent `WithTimeProvider`, `WithMeterFactory`) so durations are deterministic in tests and measurements of parallel hosts stay apart.
- `AutoServiceOptions.LoggerFactory` (fluent `WithLoggerFactory`): discovery logs there first, then to an `ILoggerFactory` instance registered in the collection. Log messages are source-generated (`[LoggerMessage]`) with stable event ids: 1xx discovery, 2xx assembly scan, 3xx registration, 4xx plugins, 5xx scope validation, 6xx plugin coordinator and `OptimizedDiscoveryService`.
- `EnableParallelProcessing` and `MaxDegreeOfParallelism` are honored (four or more assemblies are scanned in parallel, registrations keep the sequential order), and `CustomCache` replaces the process-wide scan cache.
- `AutoServiceOptions.EnvironmentName` and fluent `WithEnvironment(name)`: the environment name `[ConditionalService]` conditions and fluent `When(...)` see, overriding `ASPNETCORE_ENVIRONMENT` / `DOTNET_ENVIRONMENT`.
- `PerformanceMetricsSummary.CustomMetrics` and a "Custom Metrics" section in `GenerateTextReport()`; `PluginSummary.AverageWarningsPerExecution`; `OptimizedDiscoveryService.CacheLookupOperation`.

### Fixed

- Fluent `WithDefaultLifetime`, `WithNamingConvention`, `WithPlugin` and `When(...)` were stored and ignored; they take effect now (`When` gates the whole discovery).
- Singleton and Scoped classes with several `ServiceTypes` resolved a different instance per service type; they share one now, keyed registrations included.
- Entry points called without assemblies scan the assembly that called them (overloads that chained scanned the library itself, and `ConfigureAutoServices().Apply()` without assemblies failed validation).
- Decorators wrap the last non-keyed registration (a later keyed registration used to be replaced and lose its key; with only keyed registrations the decorator is skipped with a warning), resolve their constructor once and replace the decorated registration in place.
- `ScopeValidator` looks up keyed and non-keyed registrations separately, checks keyed consumers and `[FromKeyedServices]` parameters, validates decorated registrations, uses the open generic registration for a closed generic dependency and checks every registration for `IEnumerable<T>`.
- Fluent `ExcludeNamespaces`: `"Foo*"` and `"Foo.*"` no longer match `FooBar`, null entries no longer throw, blank and duplicate entries are ignored; validation rules run against a refreshed context; the include/exclude warning says that exclude filters win.
- Interfaces without a namespace are user interfaces, and only `System`, `System.*` and `Microsoft.*` interfaces are excluded from convention-based service types; the `I{ClassName}` convention ignores framework interfaces (a class named `Disposable` was registered as `IDisposable`).
- Non-public nested classes with `[ServiceRegistration]` are registered on every path; assemblies with partially loadable types register the loadable types and log a warning on every path, other `GetTypes()` failures propagate.
- `ConditionalContext.GetConfigValue<T>(key, defaultValue)` returns `defaultValue` for a missing value-type key.
- `NamingConventionResolver` caches per `Type` (weakly): same-named types from different assemblies or load contexts no longer share an entry, and collectible assemblies are not kept alive. The same holds for the scan cache.
- `PluginCoordinator`: atomic statistics, a stable `StatisticsStartTime`, `ExecutionTime` on every result, a plugin with no relevant assemblies counts as successful, deterministic order for equal priorities, concurrent `RegisterPlugin` calls with one name let exactly one win, `GetRegisteredPlugins()` reports the real registration time, a plugin's results are enumerated once.
- `PerformanceMetricsCollector`: `RecordCustomMetric` updates min/max atomically, accepts `0` and negative values and copies tags; durations are summed in ticks (sub-millisecond averages were 0); `CacheMetrics` is filled; custom metrics and plugin warnings are reported.
- Scan durations of cache hits are measured and include the cache lookup; the `ActivitySource`/`Meter` version is the assembly version (it was hard-coded to `10.0.2`).
- `ConfigurationContext.Environment` was never set, so fluent `When(ctx => ctx.Environment == ...)` always saw null; the fluent configuration sets it with the same resolution `ConditionalContext` uses (`WithEnvironment`, then `ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT`, `Testing`/`Production`).
- Plugin results (`ServiceRegistrationInfo`) bypassed `Profile`, `IgnoreInTests`, `ConditionalAttributes` and the type include/exclude filters; they go through the same candidate filter as attributed classes now, with the same skip reasons in the `DiscoveryReport`, telemetry and logs, also in `IOptimizedDiscoveryService`. Plugins that returned services for a non-active profile, in a test environment or with a failing condition no longer get them registered.
- Plugins added with `AddAutoDiscoveryInfrastructure(o => o.AddPlugin...)` or `AddServiceDiscoveryPlugin<T>()` were only registered in the container and never run: `PluginCoordinator` takes an optional trailing `IEnumerable<IServiceDiscoveryPlugin>? plugins = null` constructor parameter (the container supplies the registered plugins) and registers them like `RegisterPlugin`, so a duplicate or empty plugin name throws when the coordinator is created.

### Removed

- `CacheConfiguration` (with `UseCacheConfiguration` and `AutoDiscoveryInfrastructureOptions.CacheConfiguration`): no cache read it.
- `AutoServiceOptions.EnablePerformanceMetrics` and `AutoServiceOptions.EnablePlugins`: nothing read them.
- Fluent `WithKeyedServices()`: it did nothing.
- `OptimizedTypeScanner` and its registration in `AddAutoDiscoveryInfrastructure`.
- `IOptimizedDiscoveryService.DiscoverServicesIncrementalAsync` and `PreloadAssembliesAsync` (they threw `NotImplementedException`), with `IncrementalDiscoveryResult` and `PreloadResult`.
- `Diagnostics.AutoServiceDiscoveryMetrics` (see Breaking changes).
- `ConditionalServiceAttribute(Expression<...>)`, `ConditionExpression` and `IsExpressionBased` (see Breaking changes).

## Earlier versions

Releases before 11.0.0 (10.x, targeting `net10.0`) are listed on the
[GitHub releases page](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/releases).

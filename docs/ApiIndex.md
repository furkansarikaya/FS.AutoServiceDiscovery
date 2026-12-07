# Public API index

Every public type of the package and the page that explains it. Namespaces start with
`FS.AutoServiceDiscovery.Extensions`; nested types are written `Outer.Inner`.

## Entry points (extension methods on `IServiceCollection`)

| Method | Class | Page |
|---|---|---|
| `AddAutoServices(params Assembly[])`, `AddAutoServices(Action<AutoServiceOptions>?, params Assembly[])` | `ServiceCollectionExtensions` | [Getting started](GettingStarted.md#where-to-scan) |
| `ConfigureAutoServices()`, `ConfigureAutoServicesFromCurrentAssembly()`, `ConfigureAutoServicesFromAssemblies(...)` | `FluentServiceCollectionExtensions` | [Fluent configuration](FluentConfiguration.md#entry-points) |
| `AddAutoServicesWithPlugin(plugin)`, `AddAutoServicesWithPlugin<T>()`, `AddAutoServicesWithPlugins(plugins)` | `PluginServiceCollectionExtensions` | [Plugins](PluginDevelopment.md#running-plugins) |
| `AddAutoServicesWithPerformanceOptimizations`, `AddAutoServicesWithCustomOptimizations`, `PerformanceServiceCollectionExtensions.GetCacheStatistics()` / `ClearAllCaches()` | `PerformanceServiceCollectionExtensions` | [Performance](PerformanceOptimization.md#one-pipeline), [Scan cache](AdvancedCaching.md#statistics-and-clearing) |
| `AddAutoDiscoveryInfrastructure`, `AddNamingConvention<T>`, `AddServiceDiscoveryPlugin<T>`, `UseAssemblyScanCache<T>`, `EnablePerformanceMonitoring` | `AutoDiscoveryServiceCollectionExtensions` | [Performance](PerformanceOptimization.md#discovery-without-registering-ioptimizeddiscoveryservice) |
| `VerifyAutoServices(Action<ServiceVerificationOptions>?)` | `AutoServiceVerificationExtensions` | [Verification](Verification.md) |

## Attributes and conditions (`Attributes`)

| Type | Page |
|---|---|
| `ServiceRegistrationAttribute`, `ServiceRegistrationAttribute<TService>` | [Service registration](ServiceRegistration.md) |
| `OpenGenericRegistrationAttribute` | [Open generics](OpenGenerics.md) |
| `DecoratorServiceAttribute`, `DecoratorServiceAttribute<TService>` | [Decorators](DecoratorPattern.md) |
| `ConditionalServiceAttribute`, `ConditionalServiceAttribute<TCondition>` | [Conditional registration](ConditionalRegistration.md) |
| `IServiceCondition`, `IConditionalContext`, `IEnvironmentContext`, `IFeatureFlagContext` | [Conditional registration](ConditionalRegistration.md#the-context) |
| `ConditionalContext`, `EnvironmentContext`, `ConfigurationFeatureFlagContext` | [Conditional registration](ConditionalRegistration.md#building-a-context-yourself) |

## Configuration (`Configuration`, `Configuration.FluentConfiguration`, `DependencyInjection`)

| Type | Page |
|---|---|
| `AutoServiceOptions` | [Getting started](GettingStarted.md#options-at-a-glance) |
| `ServiceRegistrationInfo` | [Plugins](PluginDevelopment.md#writing-a-plugin) |
| `IFluentAutoServiceConfiguration`, `FluentAutoServiceConfiguration` | [Fluent configuration](FluentConfiguration.md#methods) |
| `FluentAutoServiceConfigurationBuilder` | [Fluent configuration](FluentConfiguration.md) |
| `ConfigurationContext` | [Fluent configuration](FluentConfiguration.md#when-gate-the-whole-discovery) |
| `ConfigurationValidationResult`, `ValidationSeverity` | [Fluent configuration](FluentConfiguration.md#validation) |
| `AutoDiscoveryInfrastructureOptions` | [Performance](PerformanceOptimization.md#discovery-without-registering-ioptimizeddiscoveryservice) |

## Naming conventions and plugins (`Architecture`, `Architecture.Conventions`)

| Type | Page |
|---|---|
| `INamingConvention`, `StandardInterfacePrefixConvention` | [Naming conventions](NamingConventions.md) |
| `INamingConventionResolver`, `NamingConventionResolver`, `NamingConventionStatistics`, `ConventionPerformanceMetrics` | [Naming conventions](NamingConventions.md#the-resolver) |
| `IServiceDiscoveryPlugin`, `PluginValidationResult` | [Plugins](PluginDevelopment.md#writing-a-plugin) |
| `IPluginCoordinator`, `PluginCoordinator` | [Plugins](PluginDevelopment.md#the-plugin-coordinator) |
| `PluginExecutionResult`, `PluginExecutionResult.PluginResult`, `PluginExecutionResult.PluginExecutionStatistics`, `PluginCoordinatorStatistics`, `PluginInfo` | [Plugins](PluginDevelopment.md#results-and-statistics) |

## Caching and performance (`Caching`, `Performance`)

| Type | Page |
|---|---|
| `IAssemblyScanCache`, `MemoryAssemblyScanCache`, `CacheStatistics` | [Scan cache](AdvancedCaching.md) |
| `IOptimizedDiscoveryService`, `OptimizedDiscoveryService`, `OptimizedDiscoveryResult`, `OptimizedDiscoveryResult.DiscoveryPerformanceStatistics` | [Performance](PerformanceOptimization.md#discovery-without-registering-ioptimizeddiscoveryservice) |
| `IPerformanceMetricsCollector`, `PerformanceMetricsCollector`, `NoOpPerformanceMetricsCollector`, `PerformanceMetricsSummary` and its `AssemblySummary`, `CacheSummary`, `PluginSummary`, `CustomMetricSummary` | [Metrics collector](PerformanceMonitoring.md) |

## Reporting, validation, diagnostics (`Reporting`, `Validation`, `Diagnostics`)

| Type | Page |
|---|---|
| `DiscoveryReport`, `ReportedRegistration`, `SkippedCandidate`, `AppliedDecorator`, `ScannedAssembly`, `DiscoveryOperation`, `ScanCacheResult`, `ServiceTypeRule`, `DiscoverySkipReason`, `DiscoverySkipReasons.ToTag()` | [Discovery report](DiscoveryReport.md) |
| `ScopeValidator`, `ScopeValidationResult`, `ScopeViolation`, `ScopeWarning` | [Scope validation](ScopeValidation.md) |
| `ServiceVerificationResult`, `ServiceVerificationError`, `ServiceVerificationOptions` | [Verification](Verification.md) |
| `AutoServiceDiscoveryTelemetry` (`ActivitySourceName`, `MeterName`) | [Telemetry](Telemetry.md) |

## Infrastructure for generated code (`SourceGeneration`)

`GeneratedManifestRegistry`, `IGeneratedServiceManifest`, `GeneratedServiceType` and `GeneratedServiceManifestAttribute`
are public only because generated code calls them; see [Source generation](SourceGeneration.md#public-infrastructure-for-generated-code).

## Build-time surface

| Item | Page |
|---|---|
| MSBuild property `AutoServiceDiscoveryGenerateManifest` | [Source generation](SourceGeneration.md#turning-it-off) |
| Analyzer rules `ASD001` to `ASD006` | [Source generation](SourceGeneration.md#analyzer-diagnostics) |
| Log event ids 100 to 607 | [Troubleshooting](Troubleshooting.md#logging) |
| Spans, instruments and tags (`fs.auto_service_discovery.*`) | [Telemetry](Telemetry.md#spans) |

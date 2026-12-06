# Performance

What discovery costs, and what you can do about it. For measuring, see [Telemetry](Telemetry.md) and the
[discovery report](DiscoveryReport.md).

## One pipeline

`AddAutoServices`, `AddAutoServicesWithPerformanceOptimizations`, `AddAutoServicesWithCustomOptimizations`,
`AddAutoServicesWithPlugin(s)`, `ConfigureAutoServices()...Apply()` and `IOptimizedDiscoveryService` all run the same
discovery engine. The names of the "performance" entry points are kept for source compatibility; they only set
options:

| Call | Same as |
|---|---|
| `AddAutoServicesWithPerformanceOptimizations(configure, assemblies)` | `AddAutoServices` with `EnablePerformanceOptimizations = true` |
| `AddAutoServicesWithCustomOptimizations(cache, configure, assemblies)` | the same plus `CustomCache = cache` |

## What makes it fast

1. **Compile-time manifest.** With the source generator (on by default) an assembly's candidates are read from
   generated code: no `Assembly.GetTypes()`, no attribute reflection per type. See [Source generation](SourceGeneration.md).
2. **Scan cache.** For assemblies without a manifest, the candidate types of each assembly are cached per process.
   See [Advanced caching](AdvancedCaching.md).
3. **Parallel scanning.** With `EnableParallelProcessing` (default `true`) and four or more assemblies, assemblies
   are scanned in parallel (`MaxDegreeOfParallelism`, default: the processor count; `1` or less than four assemblies
   means sequential; a value below 1 throws `ArgumentOutOfRangeException`). Registrations come out in the same order
   as a sequential scan. If several scans fail, the failure of the first assembly in the list is thrown.
4. **Cached attribute metadata.** Attributes of a candidate class are read once per `Type` (weakly cached).

Things that stay reflection-based even with a manifest (`Type.GetInterfaces()` on candidates, constructor
reflection by the container, decorators, scope validation) are listed in [Source generation](SourceGeneration.md#what-it-buys-and-what-it-does-not).

## Turning things off

```csharp
services.AddAutoServices(options =>
{
    options.EnablePerformanceOptimizations = false;     // no scan cache
    options.EnableParallelProcessing = false;           // scan sequentially
}, typeof(Program).Assembly);
```

Use this to diagnose, never to change results: output is identical either way.

## Discovery without registering: `IOptimizedDiscoveryService`

`AddAutoDiscoveryInfrastructure()` (namespace `FS.AutoServiceDiscovery.Extensions.DependencyInjection`) registers the
supporting services in the container:

| Service | Implementation |
|---|---|
| `IAssemblyScanCache` | `MemoryAssemblyScanCache` (singleton) |
| `IPerformanceMetricsCollector` | `NoOpPerformanceMetricsCollector`, or `PerformanceMetricsCollector` with `EnablePerformanceMetrics = true` or `EnablePerformanceMonitoring()` |
| `INamingConvention` / `INamingConventionResolver` | `StandardInterfacePrefixConvention` plus yours, `NamingConventionResolver` |
| `IPluginCoordinator` | `PluginCoordinator` |
| `IOptimizedDiscoveryService` | `OptimizedDiscoveryService` |
| `CacheStatistics`, `PerformanceMetricsSummary` | snapshots read from the cache and the collector |

It needs `ILogger<T>` (`services.AddLogging()`); `TimeProvider` and `IMeterFactory` are injected when registered.

```csharp
services.AddLogging();
services.AddAutoDiscoveryInfrastructure(options => options.EnablePerformanceMetrics = true);

await using var provider = services.BuildServiceProvider();
var discovery = provider.GetRequiredService<IOptimizedDiscoveryService>();

OptimizedDiscoveryResult result = await discovery.DiscoverServicesAsync([typeof(Program).Assembly], new AutoServiceOptions());
Console.WriteLine(result.GenerateSummaryReport());
```

`DiscoverServicesAsync` runs the shared pipeline and **completes synchronously** (it returns a completed task); it
registers nothing. `OptimizedDiscoveryResult` has `IsSuccessful`, `ErrorMessage`/`Exception` (a failure is reported
there, not thrown), `AllDiscoveredServices` (`ServiceRegistrationInfo` per service type, decorators with
`IsDecorator`), `CachedAssemblies`, `ProcessedAssemblies` (scanned fresh or read from a manifest),
`PluginExecutionResult` (plugins registered with the coordinator), `CacheHitRatio`, `TotalExecutionTime` and
`GenerateSummaryReport()`. `OnDiscoveryCompleted` in the options is called with a report whose `Operation` is
`Discover`, and `GetPerformanceStatistics()` / `Reset()` expose and reset the collector.

Companion helpers: `services.AddNamingConvention<T>()`, `services.AddServiceDiscoveryPlugin<T>()`,
`services.UseAssemblyScanCache<T>()`, `services.EnablePerformanceMonitoring()`.

`IOptimizedDiscoveryService` is mainly a diagnostics and tooling seam ("what would discovery register?"). It does not
replace `AddAutoServices`.

## Practical advice

- Keep the generator on and the cache on; both are the defaults.
- Scan only the assemblies that contain services (`AddAutoServices(typeof(A).Assembly, typeof(B).Assembly)`) instead
  of `FromCurrentDomain()`.
- Scope validation and `VerifyAutoServices` reflect over constructors; enable scope validation in development and
  tests, not necessarily in production.
- Measure with the `fs.auto_service_discovery.discovery.duration` histogram or `DiscoveryReport.Duration` rather than
  guessing.

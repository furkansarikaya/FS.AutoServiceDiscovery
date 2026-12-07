# Performance Metrics Collector

Two things measure discovery:

- **Telemetry** (`ActivitySource` and `Meter` named `FS.AutoServiceDiscovery`): always on, OpenTelemetry-compatible,
  covers every discovery. See [Telemetry](Telemetry.md). This is what you should export to your monitoring system.
- **`IPerformanceMetricsCollector`**: an in-process collector used by `OptimizedDiscoveryService` and
  `PluginCoordinator`, read back as a `PerformanceMetricsSummary`. It is opt-in and described here.

## Enabling the collector

```csharp
services.AddLogging();
services.AddAutoDiscoveryInfrastructure(options => options.EnablePerformanceMetrics = true);
// or, after AddAutoDiscoveryInfrastructure():
services.EnablePerformanceMonitoring();
```

By default `NoOpPerformanceMetricsCollector` is registered: it records nothing and its summary is empty.
`AutoDiscoveryInfrastructureOptions.EnablePerformanceMetrics` is the only switch for the collector.

## Reading it

```csharp
await using var provider = services.BuildServiceProvider();
await provider.GetRequiredService<IOptimizedDiscoveryService>()
    .DiscoverServicesAsync([typeof(Program).Assembly], new AutoServiceOptions());

PerformanceMetricsSummary summary = provider.GetRequiredService<IPerformanceMetricsCollector>().GetMetricsSummary();
Console.WriteLine(summary.GenerateTextReport());
```

`PerformanceMetricsSummary` (namespace `FS.AutoServiceDiscovery.Extensions.Performance`):

| Property | Meaning |
|---|---|
| `AssemblyMetrics` | per assembly: `ScanCount`, `AverageScanTimeMs`, `TotalServicesFound`, `SuccessRate`, `LastScanTime` |
| `CacheMetrics` | per operation (`OptimizedDiscoveryService.CacheLookupOperation`): `OperationCount`, `HitRate`, `AverageOperationTimeMs`, `EffectivenessRating` |
| `PluginMetrics` | per plugin: `ExecutionCount`, `AverageExecutionTimeMs`, `TotalServicesDiscovered`, `SuccessRate`, `AverageErrorsPerExecution`, `AverageWarningsPerExecution`, `HealthStatus` |
| `CustomMetrics` | values recorded with `RecordCustomMetric`: `RecordCount`, `Total`, `Minimum`, `Maximum`, `Average`, `Tags` |
| `TotalServiceRegistrations`, `AverageRegistrationTimeMs`, `RegistrationFailureRate` | registration totals |
| `SlowestAssembly`, `SlowestPlugin`, `MostEffectiveCache` | convenience lookups |

Durations are summed in ticks, so sub-millisecond scans do not average to zero. Cache hits are measured too.

Derived members, all computed from the recorded values:

| Type | Member | Value |
|---|---|---|
| `PerformanceMetricsSummary` | `CollectionStartTime`, `CollectionEndTime`, `CollectionDuration` | The window the summary covers |
| `AssemblySummary` | `AssemblyName`, `AverageServicesPerScan` | `TotalServicesFound / ScanCount` |
| `CacheSummary` | `OperationType`, `MissRate` | `100 - HitRate` |
| `CacheSummary` | `EffectivenessRating` | `Excellent` (hit rate above 80% and under 10 ms), `Good` (above 60% and under 50 ms), `Fair` (above 40%), else `Poor` |
| `PluginSummary` | `AverageServicesPerExecution` | `TotalServicesDiscovered / ExecutionCount` |
| `PluginSummary` | `HealthStatus` | `Healthy` (success above 95%, under 0.1 errors per run), `Warning` (above 85%, under 0.5), else `Critical` |

`SlowestAssembly`, `SlowestPlugin` and `MostEffectiveCache` are `null` when nothing was recorded. The nested types
(`AssemblySummary`, `CacheSummary`, `PluginSummary`, `CustomMetricSummary`) live inside `PerformanceMetricsSummary`.

## Recording your own

```csharp
IPerformanceMetricsCollector collector = new PerformanceMetricsCollector();
collector.RecordCustomMetric("handlers.found", 12, new Dictionary<string, string> { ["area"] = "orders" });
collector.RecordAssemblyScan("MyApp", TimeSpan.FromMilliseconds(3), servicesFound: 12, wasSuccessful: true);
Console.WriteLine(collector.GetMetricsSummary().CustomMetrics.Single().Maximum);
collector.ResetMetrics();
```

`RecordCustomMetric` keeps count, total, minimum, maximum (negative values and `0` included) atomically and copies the
tags of the first recording. The interface also has `RecordCacheOperation`, `RecordPluginExecution` and
`RecordServiceRegistration`. `PerformanceMetricsCollector` takes an optional `TimeProvider`, so tests can drive it
with a fake clock.

## Plugin and convention statistics

- `IPluginCoordinator.GetStatistics()` returns `PluginCoordinatorStatistics` (`TotalExecutions`, `SuccessRate`,
  `StatisticsStartTime`, `StatisticsCollectionDuration`, ...).
- `INamingConventionResolver.GetStatistics()` returns `NamingConventionStatistics`
  ([Naming conventions](NamingConventions.md)).
- `CacheStatistics` for the scan cache ([Advanced caching](AdvancedCaching.md)).

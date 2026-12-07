# Assembly Scan Cache

Reading every type of an assembly and its attributes is the expensive part of discovery. The scan cache keeps the
result per assembly so a second discovery of the same assembly in the same process (a second `ServiceCollection`, a
test host per test, a re-run) does not repeat it.

## What is cached

`IAssemblyScanCache` (namespace `FS.AutoServiceDiscovery.Extensions.Caching`) caches the **raw candidate types** of
an assembly: the concrete classes carrying a discovery attribute (`IReadOnlyList<Type>`). It does not cache
registrations. Everything that depends on your options (profile, `IsTestEnvironment`, filters, conditions, naming
conventions, default lifetime, plugins) is applied after the cache, so the same cache entry serves any options.

```csharp
public interface IAssemblyScanCache
{
    bool TryGetCachedResults(Assembly assembly, out IReadOnlyList<Type>? candidateTypes);
    void CacheResults(Assembly assembly, IReadOnlyList<Type> candidateTypes);
    void ClearCache();
    CacheStatistics GetStatistics();
}
```

## The default cache

`MemoryAssemblyScanCache` is a process-wide singleton used by every `AddAutoServices*` call when
`EnablePerformanceOptimizations` is `true` (the default). Entries are keyed by `Assembly` **instance** in a
`ConditionalWeakTable`: the same assembly loaded into two `AssemblyLoadContext`s gets two entries, and a collectible
context can still unload. A loaded assembly never changes, so entries never expire and nothing is invalidated by
file timestamps.

| Setting | Effect |
|---|---|
| `EnablePerformanceOptimizations = false` (fluent `WithPerformanceOptimizations(false)`) | No cache at all: every discovery scans by reflection |
| `CustomCache = myCache` | Replaces the process-wide cache for this call |
| neither | The process-wide default cache |

`EnablePerformanceOptimizations` only decides whether the cache is used. It never changes what is registered.

## Assemblies with a generated manifest

An assembly read from its compile-time manifest ([Source generation](SourceGeneration.md)) does not use the cache at
all: no lookup, no entry, and neither the default cache nor `CustomCache` sees it. `CacheStatistics` therefore does
not count such assemblies, and `EnablePerformanceOptimizations` makes no difference for them. In the
[report](DiscoveryReport.md) they show `ScanCacheResult.Generated`.

## Statistics and clearing

```csharp
CacheStatistics statistics = PerformanceServiceCollectionExtensions.GetCacheStatistics();   // the default cache
Console.WriteLine($"{statistics.CacheHits} hits, {statistics.CacheMisses} misses, {statistics.HitRatio:F0}% hit ratio");

PerformanceServiceCollectionExtensions.ClearAllCaches();                                    // default cache and attribute metadata
```

`CacheStatistics`: `TotalRequests`, `CacheHits`, `CacheMisses`, `CachedAssembliesCount`,
`TotalCachedServices` (the number of cached candidate **types**), `HitRatio` (percent) and
`AverageServicesPerAssembly`. Each scan is also in the telemetry: `fs.auto_service_discovery.cache.lookups` and the
`cache.result` tag of `assembly.scan.duration` ([Telemetry](Telemetry.md)).

## A custom cache

Implement `IAssemblyScanCache` to share results some other way, or to count lookups in a test.

```csharp
using System.Diagnostics.CodeAnalysis;

public class CountingCache : IAssemblyScanCache
{
    private readonly MemoryAssemblyScanCache _inner = new();

    public int Lookups { get; private set; }

    public bool TryGetCachedResults(Assembly assembly, [NotNullWhen(true)] out IReadOnlyList<Type>? candidateTypes)
    {
        Lookups++;
        return _inner.TryGetCachedResults(assembly, out candidateTypes);
    }

    public void CacheResults(Assembly assembly, IReadOnlyList<Type> candidateTypes) => _inner.CacheResults(assembly, candidateTypes);

    public void ClearCache() => _inner.ClearCache();

    public CacheStatistics GetStatistics() => _inner.GetStatistics();
}

public static class CacheUsage
{
    public static void Run(IServiceCollection services)
    {
        var cache = new CountingCache();
        services.AddAutoServicesWithCustomOptimizations(cache, configureOptions: null, typeof(CacheUsage).Assembly);
        services.AddAutoServices(options => options.CustomCache = cache, typeof(CacheUsage).Assembly);
    }
}
```

An implementation should be thread-safe (four or more assemblies are scanned in parallel) and should not keep
collectible assemblies alive (key by `Assembly` weakly, as the default does). Cached lists must not be mutated.

## With the container

`AddAutoDiscoveryInfrastructure()` registers `MemoryAssemblyScanCache` as the singleton `IAssemblyScanCache` that
`OptimizedDiscoveryService` uses; `services.UseAssemblyScanCache<TCache>()` replaces it. See
[Performance](PerformanceOptimization.md).

## In tests

Tests that assert on cache statistics should pass their own `CustomCache`, because the default cache is shared by
every discovery in the process.

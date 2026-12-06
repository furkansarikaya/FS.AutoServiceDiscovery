using System.Reflection.Emit;
using System.Runtime.Loader;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.Performance;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Caching;

public sealed class MemoryAssemblyScanCacheTests
{
    private static ServiceRegistrationInfo Info(Type type) =>
        new() { ServiceType = type, ImplementationType = type, Lifetime = ServiceLifetime.Transient };

    [Fact]
    public void Lookup_misses_until_results_are_cached()
    {
        var cache = new MemoryAssemblyScanCache();

        Assert.False(cache.TryGetCachedResults(Fixture.Basic, out var missing));
        Assert.Null(missing);

        cache.CacheResults(Fixture.Basic, [Info(typeof(string)), Info(typeof(int))]);

        Assert.True(cache.TryGetCachedResults(Fixture.Basic, out var cached));
        Assert.Equal([typeof(string), typeof(int)], cached!.Select(i => i.ImplementationType));
        Assert.False(cache.TryGetCachedResults(Fixture.Generics, out _));
    }

    [Fact]
    public void Caching_materializes_the_results_once()
    {
        var cache = new MemoryAssemblyScanCache();
        var enumerations = 0;

        IEnumerable<ServiceRegistrationInfo> Lazy()
        {
            enumerations++;
            yield return Info(typeof(string));
        }

        cache.CacheResults(Fixture.Basic, Lazy());
        cache.TryGetCachedResults(Fixture.Basic, out var first);
        cache.TryGetCachedResults(Fixture.Basic, out var second);
        _ = first!.Count() + second!.Count();

        Assert.Equal(1, enumerations);
    }

    [Fact]
    public void Caching_again_replaces_the_entry()
    {
        var cache = new MemoryAssemblyScanCache();
        cache.CacheResults(Fixture.Basic, [Info(typeof(string))]);

        cache.CacheResults(Fixture.Basic, [Info(typeof(int)), Info(typeof(long))]);

        cache.TryGetCachedResults(Fixture.Basic, out var cached);
        Assert.Equal([typeof(int), typeof(long)], cached!.Select(i => i.ImplementationType));
        Assert.Equal(1, cache.GetStatistics().CachedAssembliesCount);
    }

    [Fact]
    public void Statistics_count_requests_hits_misses_and_entries()
    {
        var cache = new MemoryAssemblyScanCache();
        cache.TryGetCachedResults(Fixture.Basic, out _);
        cache.CacheResults(Fixture.Basic, [Info(typeof(string)), Info(typeof(int))]);
        cache.CacheResults(Fixture.Generics, [Info(typeof(long))]);
        cache.TryGetCachedResults(Fixture.Basic, out _);
        cache.TryGetCachedResults(Fixture.Generics, out _);
        cache.TryGetCachedResults(Fixture.Scopes, out _);

        var statistics = cache.GetStatistics();

        Assert.Equal(4, statistics.TotalRequests);
        Assert.Equal(2, statistics.CacheHits);
        Assert.Equal(2, statistics.CacheMisses);
        Assert.Equal(2, statistics.CachedAssembliesCount);
        Assert.Equal(3, statistics.TotalCachedServices);
        Assert.Equal(50, statistics.HitRatio);
        Assert.Equal(1.5, statistics.AverageServicesPerAssembly);
    }

    [Fact]
    public void ClearCache_drops_entries_and_resets_statistics()
    {
        var cache = new MemoryAssemblyScanCache();
        cache.CacheResults(Fixture.Basic, [Info(typeof(string))]);
        cache.TryGetCachedResults(Fixture.Basic, out _);

        cache.ClearCache();

        var statistics = cache.GetStatistics();
        Assert.Equal((0L, 0L, 0L, 0, 0), (statistics.TotalRequests, statistics.CacheHits, statistics.CacheMisses,
            statistics.CachedAssembliesCount, statistics.TotalCachedServices));
        Assert.False(cache.TryGetCachedResults(Fixture.Basic, out _));
    }

    [Fact]
    public void Entry_is_dropped_when_the_assembly_file_changes()
    {
        var directory = Directory.CreateTempSubdirectory("asd-cache-");
        var context = new AssemblyLoadContext("cache-invalidation", isCollectible: true);
        try
        {
            var copy = Path.Combine(directory.FullName, Path.GetFileName(Fixture.Basic.Location));
            File.Copy(Fixture.Basic.Location, copy);
            File.SetLastWriteTimeUtc(copy, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            var assembly = context.LoadFromAssemblyPath(copy);
            var cache = new MemoryAssemblyScanCache();
            cache.CacheResults(assembly, [Info(typeof(string))]);
            Assert.True(cache.TryGetCachedResults(assembly, out _));

            File.SetLastWriteTimeUtc(copy, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));

            Assert.False(cache.TryGetCachedResults(assembly, out var stale));
            Assert.Null(stale);
            var statistics = cache.GetStatistics();
            Assert.Equal(0, statistics.CachedAssembliesCount);
            Assert.Equal((2L, 1L, 1L), (statistics.TotalRequests, statistics.CacheHits, statistics.CacheMisses));
        }
        finally
        {
            context.Unload();
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Dynamic_assemblies_can_be_cached()
    {
        var dynamicAssembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName($"Dynamic{Guid.NewGuid():N}"), AssemblyBuilderAccess.Run);
        var cache = new MemoryAssemblyScanCache();

        cache.CacheResults(dynamicAssembly, [Info(typeof(string))]);

        Assert.True(cache.TryGetCachedResults(dynamicAssembly, out var cached));
        Assert.Single(cached!);
    }

    [Fact]
    public void Empty_statistics_have_zero_ratios()
    {
        var statistics = new CacheStatistics();

        Assert.Equal(0, statistics.HitRatio);
        Assert.Equal(0, statistics.AverageServicesPerAssembly);
    }

    [Fact]
    public void Scanner_returns_registration_infos_for_an_assembly()
    {
        var infos = new OptimizedTypeScanner().ScanAssemblies([Fixture.Basic]).ToList();

        var clock = Assert.Single(infos, i => i.ImplementationType == typeof(Fixtures.Basic.SingletonClock));
        Assert.Equal(typeof(Fixtures.Basic.ISingletonClock), clock.ServiceType);
        Assert.Equal(ServiceLifetime.Singleton, clock.Lifetime);
        Assert.Contains(infos, i => i.ImplementationType == typeof(Fixtures.Basic.ConsoleEmailSender) && i.Profile == "Development");
        Assert.DoesNotContain(infos, i => i.ImplementationType == typeof(Fixtures.Basic.PlainHelper));
    }

    [Fact]
    public void Scanner_processes_many_assemblies()
    {
        Assembly[] assemblies = [Fixture.Basic, Fixture.Generics, Fixture.Decorators, Fixture.Conditional, Fixture.Scopes, typeof(ServiceCollectionExtensions).Assembly];

        var infos = new OptimizedTypeScanner().ScanAssemblies(assemblies).ToList();

        Assert.Contains(infos, i => i.ImplementationType == typeof(Fixtures.Basic.SingletonClock));
        Assert.Contains(infos, i => i.ImplementationType == typeof(Fixtures.Generics.Repository<>));
        Assert.Contains(infos, i => i.ImplementationType == typeof(Fixtures.Decorators.LoggingMessageSender) && i.IsDecorator
                                    && i.DecoratedServiceType == typeof(Fixtures.Decorators.IMessageSender));
        Assert.Contains(infos, i => i.ImplementationType == typeof(Fixtures.Scopes.ReportCache));
    }
}

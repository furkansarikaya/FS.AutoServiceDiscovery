using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.Performance;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Conditional;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary>
/// The scan cache behind the optimized path, through a cache owned by the test
/// (<c>AddAutoServicesWithCustomOptimizations</c>), so these tests can run in parallel with everything else.
/// </summary>
public sealed class OptimizedPathCustomCacheTests
{
    [Fact]
    public void First_scan_misses_and_fills_the_cache_second_scan_hits()
    {
        var cache = new MemoryAssemblyScanCache();

        new ServiceCollection().AddAutoServicesWithCustomOptimizations(cache, new OptimizedTypeScanner(), null, Fixture.Basic);
        var afterFirst = cache.GetStatistics();
        new ServiceCollection().AddAutoServicesWithCustomOptimizations(cache, new OptimizedTypeScanner(), null, Fixture.Basic);
        var afterSecond = cache.GetStatistics();

        Assert.Equal((1, 0, 1, 1), (afterFirst.TotalRequests, afterFirst.CacheHits, afterFirst.CacheMisses, afterFirst.CachedAssembliesCount));
        Assert.Equal((2, 1, 1, 1), (afterSecond.TotalRequests, afterSecond.CacheHits, afterSecond.CacheMisses, afterSecond.CachedAssembliesCount));
        Assert.True(afterSecond.TotalCachedServices > 0);
    }

    [Fact]
    public void Cached_scan_produces_the_same_registrations_as_a_fresh_one()
    {
        var cache = new MemoryAssemblyScanCache();
        var fresh = new ServiceCollection().AddAutoServicesWithCustomOptimizations(cache, new OptimizedTypeScanner(), null, Fixture.Basic);
        var cached = new ServiceCollection().AddAutoServicesWithCustomOptimizations(cache, new OptimizedTypeScanner(), null, Fixture.Basic);

        Assert.Equal(1, cache.GetStatistics().CacheHits);
        Assert.Equal(fresh.Select(Describe), cached.Select(Describe));
    }

    [Fact]
    public void Options_are_applied_after_the_cache_so_one_cached_scan_serves_different_options()
    {
        var cache = new MemoryAssemblyScanCache();
        var scanner = new OptimizedTypeScanner();

        var all = new ServiceCollection().AddAutoServicesWithCustomOptimizations(cache, scanner, null, Fixture.Basic);
        var production = new ServiceCollection().AddAutoServicesWithCustomOptimizations(cache, scanner, o => o.Profile = "Production", Fixture.Basic);
        var tests = new ServiceCollection().AddAutoServicesWithCustomOptimizations(cache, scanner, o => o.IsTestEnvironment = true, Fixture.Basic);

        Assert.Equal(2, cache.GetStatistics().CacheHits);
        Assert.Equal(2, all.For<IEmailSender>().Count);
        Assert.Equal(typeof(SmtpEmailSender), Assert.Single(production.For<IEmailSender>()).ImplementationType);
        Assert.Single(all.For<IExternalApiClient>());
        Assert.Empty(tests.For<IExternalApiClient>());
    }

    [Fact]
    public void Conditions_are_evaluated_after_the_cache()
    {
        var cache = new MemoryAssemblyScanCache();
        var scanner = new OptimizedTypeScanner();

        var redis = new ServiceCollection().AddAutoServicesWithCustomOptimizations(cache, scanner,
            o => o.Configuration = TestConfiguration.From(("Cache:Provider", "Redis")), Fixture.Conditional);
        var memory = new ServiceCollection().AddAutoServicesWithCustomOptimizations(cache, scanner,
            o => o.Configuration = TestConfiguration.From(("Cache:Provider", "Memory")), Fixture.Conditional);

        Assert.Equal(typeof(RedisCacheProvider), Assert.Single(redis.For<ICacheProvider>()).ImplementationType);
        Assert.Equal(typeof(MemoryCacheProvider), Assert.Single(memory.For<ICacheProvider>()).ImplementationType);
    }

    [Fact]
    public void Each_assembly_is_cached_separately()
    {
        var cache = new MemoryAssemblyScanCache();

        var services = new ServiceCollection().AddAutoServicesWithCustomOptimizations(cache, new OptimizedTypeScanner(), null,
            Fixture.Basic, Fixture.Generics);

        Assert.Equal(2, cache.GetStatistics().CachedAssembliesCount);
        Assert.Single(services.For<ISingletonClock>());
        Assert.Single(services.For(typeof(Fixtures.Generics.IRepository<>)));
    }

    [Fact]
    public void Default_options_are_used_when_no_configuration_is_given()
    {
        var services = new ServiceCollection().AddAutoServicesWithPerformanceOptimizations(null, Fixture.Basic);

        Assert.Equal(2, services.For<IEmailSender>().Count);
        Assert.Single(services.For<IExternalApiClient>());
    }

    private static string Describe(ServiceDescriptor d) =>
        $"{d.ServiceType.FullName}|{d.ServiceKey}|{(d.IsKeyedService ? d.KeyedImplementationType : d.ImplementationType)?.FullName}|{d.Lifetime}";
}

/// <summary>The process-wide default cache of the optimized path. Runs alone (see <see cref="ProcessWideStateCollection"/>).</summary>
[Collection(ProcessWideStateCollection.Name)]
public sealed class OptimizedPathDefaultCacheTests
{
    [Fact]
    public void ClearAllCaches_resets_the_default_cache_and_the_type_metadata_cache()
    {
        new ServiceCollection().AddAutoServices(DiscoveryPath.Optimized, Fixture.Basic);
        Assert.True(OptimizedTypeScanner.GetCachedTypeCount() > 0);

        PerformanceServiceCollectionExtensions.ClearAllCaches();

        var statistics = PerformanceServiceCollectionExtensions.GetCacheStatistics();
        Assert.Equal(0, statistics.TotalRequests);
        Assert.Equal(0, statistics.CachedAssembliesCount);
        Assert.Equal(0, OptimizedTypeScanner.GetCachedTypeCount());
    }

    [Fact]
    public void Default_cache_records_a_miss_then_hits()
    {
        PerformanceServiceCollectionExtensions.ClearAllCaches();

        var first = new ServiceCollection().AddAutoServices(DiscoveryPath.Optimized, Fixture.Basic);
        var afterFirst = PerformanceServiceCollectionExtensions.GetCacheStatistics();
        var second = new ServiceCollection().AddAutoServices(DiscoveryPath.Optimized, Fixture.Basic);
        var afterSecond = PerformanceServiceCollectionExtensions.GetCacheStatistics();

        Assert.Equal((1, 0, 1, 1), (afterFirst.TotalRequests, afterFirst.CacheHits, afterFirst.CacheMisses, afterFirst.CachedAssembliesCount));
        Assert.Equal((2, 1, 1, 1), (afterSecond.TotalRequests, afterSecond.CacheHits, afterSecond.CacheMisses, afterSecond.CachedAssembliesCount));
        Assert.Equal(first.Count, second.Count);
    }

    [Fact]
    public void Standard_path_does_not_use_the_default_cache()
    {
        PerformanceServiceCollectionExtensions.ClearAllCaches();

        new ServiceCollection().AddAutoServices(DiscoveryPath.Standard, Fixture.Basic);

        Assert.Equal(0, PerformanceServiceCollectionExtensions.GetCacheStatistics().TotalRequests);
    }
}

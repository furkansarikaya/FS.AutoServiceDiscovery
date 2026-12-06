using System.Reflection.Emit;
using System.Runtime.Loader;
using FS.AutoServiceDiscovery.Extensions.Caching;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Caching;

public sealed class MemoryAssemblyScanCacheTests
{
    [Fact]
    public void Lookup_misses_until_results_are_cached()
    {
        var cache = new MemoryAssemblyScanCache();

        Assert.False(cache.TryGetCachedResults(Fixture.Basic, out var missing));
        Assert.Null(missing);

        cache.CacheResults(Fixture.Basic, [typeof(string), typeof(int)]);

        Assert.True(cache.TryGetCachedResults(Fixture.Basic, out var cached));
        Assert.Equal([typeof(string), typeof(int)], cached);
        Assert.False(cache.TryGetCachedResults(Fixture.Generics, out _));
    }

    [Fact]
    public void Cached_list_is_a_copy_the_caller_cannot_change()
    {
        var cache = new MemoryAssemblyScanCache();
        var types = new List<Type> { typeof(string) };

        cache.CacheResults(Fixture.Basic, types);
        types.Add(typeof(int));

        cache.TryGetCachedResults(Fixture.Basic, out var cached);
        Assert.Equal([typeof(string)], cached);
        Assert.Throws<NotSupportedException>(() => ((IList<Type>)cached!).Add(typeof(long)));
    }

    [Fact]
    public void Caching_again_replaces_the_entry()
    {
        var cache = new MemoryAssemblyScanCache();
        cache.CacheResults(Fixture.Basic, [typeof(string)]);

        cache.CacheResults(Fixture.Basic, [typeof(int), typeof(long)]);

        cache.TryGetCachedResults(Fixture.Basic, out var cached);
        Assert.Equal([typeof(int), typeof(long)], cached);
        Assert.Equal(1, cache.GetStatistics().CachedAssembliesCount);
    }

    [Fact]
    public void Statistics_count_requests_hits_misses_and_entries()
    {
        var cache = new MemoryAssemblyScanCache();
        cache.TryGetCachedResults(Fixture.Basic, out _);
        cache.CacheResults(Fixture.Basic, [typeof(string), typeof(int)]);
        cache.CacheResults(Fixture.Generics, [typeof(long)]);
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
        cache.CacheResults(Fixture.Basic, [typeof(string)]);
        cache.TryGetCachedResults(Fixture.Basic, out _);

        cache.ClearCache();

        var statistics = cache.GetStatistics();
        Assert.Equal((0L, 0L, 0L, 0, 0), (statistics.TotalRequests, statistics.CacheHits, statistics.CacheMisses,
            statistics.CachedAssembliesCount, statistics.TotalCachedServices));
        Assert.False(cache.TryGetCachedResults(Fixture.Basic, out _));
    }

    [Fact]
    public void Same_assembly_loaded_in_another_load_context_has_its_own_entry()
    {
        // Entries used to be keyed by assembly name, so a copy loaded elsewhere got the original's types.
        var context = new AssemblyLoadContext("cache-isolation", isCollectible: true);
        try
        {
            var copy = context.LoadFromAssemblyPath(Fixture.Basic.Location);
            Assert.Equal(Fixture.Basic.FullName, copy.FullName);
            var cache = new MemoryAssemblyScanCache();
            cache.CacheResults(Fixture.Basic, [typeof(string)]);

            Assert.False(cache.TryGetCachedResults(copy, out _));
            cache.CacheResults(copy, [typeof(int)]);
            Assert.True(cache.TryGetCachedResults(copy, out var cached));
            Assert.Equal([typeof(int)], cached);
            Assert.Equal(2, cache.GetStatistics().CachedAssembliesCount);
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void Dynamic_assemblies_can_be_cached()
    {
        var dynamicAssembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName($"Dynamic{Guid.NewGuid():N}"), AssemblyBuilderAccess.Run);
        var cache = new MemoryAssemblyScanCache();

        cache.CacheResults(dynamicAssembly, [typeof(string)]);

        Assert.True(cache.TryGetCachedResults(dynamicAssembly, out var cached));
        Assert.Single(cached);
    }

    [Fact]
    public void Arguments_are_required()
    {
        var cache = new MemoryAssemblyScanCache();

        Assert.Throws<ArgumentNullException>(() => cache.TryGetCachedResults(null!, out _));
        Assert.Throws<ArgumentNullException>(() => cache.CacheResults(null!, []));
        Assert.Throws<ArgumentNullException>(() => cache.CacheResults(Fixture.Basic, null!));
    }

    [Fact]
    public void Empty_statistics_have_zero_ratios()
    {
        var statistics = new CacheStatistics();

        Assert.Equal(0, statistics.HitRatio);
        Assert.Equal(0, statistics.AverageServicesPerAssembly);
    }
}

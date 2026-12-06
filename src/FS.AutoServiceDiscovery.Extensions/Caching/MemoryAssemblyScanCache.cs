using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace FS.AutoServiceDiscovery.Extensions.Caching;

/// <summary>
/// In-memory <see cref="IAssemblyScanCache"/>. Entries are keyed by the <see cref="Assembly"/> instance in a
/// <see cref="ConditionalWeakTable{TKey,TValue}"/>: the same assembly loaded into two load contexts gets two
/// entries, and a cached collectible assembly can still be unloaded. A loaded assembly never changes, so an entry
/// never goes stale. Thread-safe.
/// </summary>
public class MemoryAssemblyScanCache : IAssemblyScanCache
{
    private readonly ConditionalWeakTable<Assembly, IReadOnlyList<Type>> _cache = new();

    private long _totalRequests;
    private long _cacheHits;
    private long _cacheMisses;

    /// <inheritdoc />
    public bool TryGetCachedResults(Assembly assembly, [NotNullWhen(true)] out IReadOnlyList<Type>? candidateTypes)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        Interlocked.Increment(ref _totalRequests);

        if (_cache.TryGetValue(assembly, out candidateTypes))
        {
            Interlocked.Increment(ref _cacheHits);
            return true;
        }

        Interlocked.Increment(ref _cacheMisses);
        return false;
    }

    /// <inheritdoc />
    /// <remarks>The list is copied, so later changes to it do not reach the cache.</remarks>
    public void CacheResults(Assembly assembly, IReadOnlyList<Type> candidateTypes)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(candidateTypes);

        _cache.AddOrUpdate(assembly, Array.AsReadOnly(candidateTypes.ToArray()));
    }

    /// <inheritdoc />
    public void ClearCache()
    {
        _cache.Clear();
        Interlocked.Exchange(ref _totalRequests, 0);
        Interlocked.Exchange(ref _cacheHits, 0);
        Interlocked.Exchange(ref _cacheMisses, 0);
    }

    /// <inheritdoc />
    public CacheStatistics GetStatistics()
    {
        var assemblies = 0;
        var types = 0;
        foreach (var entry in (IEnumerable<KeyValuePair<Assembly, IReadOnlyList<Type>>>)_cache)
        {
            assemblies++;
            types += entry.Value.Count;
        }

        return new CacheStatistics
        {
            TotalRequests = Interlocked.Read(ref _totalRequests),
            CacheHits = Interlocked.Read(ref _cacheHits),
            CacheMisses = Interlocked.Read(ref _cacheMisses),
            CachedAssembliesCount = assemblies,
            TotalCachedServices = types
        };
    }
}

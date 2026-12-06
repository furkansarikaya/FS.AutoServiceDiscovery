using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace FS.AutoServiceDiscovery.Extensions.Caching;

/// <summary>
/// Caches the result of scanning an assembly: its candidate types, the concrete classes that carry a discovery
/// attribute (<c>[ServiceRegistration]</c>, <c>[OpenGenericRegistration]</c> or <c>[DecoratorService]</c>), in the
/// order the assembly declares them.
/// </summary>
/// <remarks>
/// Only the raw candidates are cached. Everything that depends on <c>AutoServiceOptions</c> (type filters,
/// profiles, test environment, conditions, default lifetime, naming conventions) is applied after the cache, so one
/// cached scan serves every set of options. Discovery never modifies a list it gets from the cache.
/// Implementations must be thread-safe: assemblies may be scanned in parallel.
/// </remarks>
/// <example>
/// <code>
/// services.AddAutoServices(options => options.CustomCache = new MyCache(), typeof(Program).Assembly);
/// </code>
/// </example>
/// <seealso cref="MemoryAssemblyScanCache"/>
/// <seealso cref="CacheStatistics"/>
public interface IAssemblyScanCache
{
    /// <summary>Looks up the cached candidate types of <paramref name="assembly"/>.</summary>
    /// <param name="assembly">The scanned assembly.</param>
    /// <param name="candidateTypes">The cached candidate types when found; otherwise null.</param>
    /// <returns>True when the assembly has a cache entry.</returns>
    bool TryGetCachedResults(Assembly assembly, [NotNullWhen(true)] out IReadOnlyList<Type>? candidateTypes);

    /// <summary>Stores the candidate types found in <paramref name="assembly"/>, replacing any earlier entry.</summary>
    /// <param name="assembly">The scanned assembly.</param>
    /// <param name="candidateTypes">The candidate types, in declaration order.</param>
    void CacheResults(Assembly assembly, IReadOnlyList<Type> candidateTypes);

    /// <summary>Removes every entry and resets the statistics.</summary>
    void ClearCache();

    /// <summary>Returns a snapshot of the cache statistics.</summary>
    /// <returns>Request, hit and miss counters and the number of cached assemblies and types.</returns>
    CacheStatistics GetStatistics();
}

using System.Reflection;
using System.Runtime.ExceptionServices;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.Diagnostics;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Discovery;

/// <summary>Candidate types of one assembly, and whether they came from the scan cache.</summary>
internal readonly record struct AssemblyScan(Assembly Assembly, IReadOnlyList<Type> Candidates, bool FromCache, TimeSpan ScanDuration);

/// <summary>
/// First stage of discovery: assemblies to candidate types, through the scan cache when there is one. Results are
/// returned in assembly order whether or not the scan ran in parallel.
/// </summary>
internal static class AssemblyScanner
{
    /// <summary>Fewer assemblies than this are always scanned sequentially; the parallel overhead is not worth it.</summary>
    internal const int ParallelThreshold = 4;

    public static AssemblyScan[] Scan(IReadOnlyList<Assembly> assemblies, IAssemblyScanCache? cache, bool parallel,
        int? maxDegreeOfParallelism, TimeProvider timeProvider, ILogger logger)
    {
        var results = new AssemblyScan[assemblies.Count];
        var degree = maxDegreeOfParallelism ?? Environment.ProcessorCount;

        if (parallel && degree > 1 && assemblies.Count >= ParallelThreshold)
        {
            // Each failure is kept with its assembly's index; the first one (by index) is rethrown, which is the
            // exception a sequential scan would have thrown.
            var errors = new ExceptionDispatchInfo?[assemblies.Count];
            Parallel.For(0, assemblies.Count, new ParallelOptions { MaxDegreeOfParallelism = degree }, i =>
            {
                try
                {
                    results[i] = ScanOne(assemblies[i], cache, timeProvider, logger);
                }
                catch (Exception ex)
                {
                    errors[i] = ExceptionDispatchInfo.Capture(ex);
                }
            });

            foreach (var error in errors)
                error?.Throw();
        }
        else
        {
            for (var i = 0; i < assemblies.Count; i++)
                results[i] = ScanOne(assemblies[i], cache, timeProvider, logger);
        }

        return results;
    }

    private static AssemblyScan ScanOne(Assembly assembly, IAssemblyScanCache? cache, TimeProvider timeProvider, ILogger logger)
    {
        AutoServiceDiscoveryMetrics.AssembliesScanned.Add(1);

        if (cache is not null)
        {
            if (cache.TryGetCachedResults(assembly, out var cached))
            {
                AutoServiceDiscoveryMetrics.CacheHits.Add(1);
                logger.LogDebug("Using cached scan of {AssemblyName} ({Count} candidate types)", assembly.GetName().Name, cached.Count);
                return new AssemblyScan(assembly, cached, FromCache: true, TimeSpan.Zero);
            }

            AutoServiceDiscoveryMetrics.CacheMisses.Add(1);
        }

        var start = timeProvider.GetTimestamp();
        var candidates = FindCandidates(assembly, logger);
        var elapsed = timeProvider.GetElapsedTime(start);

        AutoServiceDiscoveryMetrics.AssemblyScanDuration.Record(elapsed.TotalMilliseconds,
            new KeyValuePair<string, object?>("assembly", assembly.GetName().Name ?? "unknown"));
        logger.LogDebug("Scanned {AssemblyName} in {Duration:F1}ms, found {Count} candidate types",
            assembly.GetName().Name, elapsed.TotalMilliseconds, candidates.Length);

        cache?.CacheResults(assembly, candidates);
        return new AssemblyScan(assembly, candidates, FromCache: false, elapsed);
    }

    private static Type[] FindCandidates(Assembly assembly, ILogger logger)
    {
        Type?[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            logger.LogWarning("Assembly '{AssemblyName}' has type loading issues. Some types may be skipped.", assembly.GetName().Name);
            types = ex.Types;
        }

        var candidates = new List<Type>();
        foreach (var type in types)
        {
            if (type is not null && TypeMetadata.IsCandidate(type) && TypeMetadata.For(type).Kind is not null)
                candidates.Add(type);
        }

        return candidates.ToArray();
    }
}

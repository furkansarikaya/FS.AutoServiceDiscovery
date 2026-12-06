using System.Reflection;
using System.Runtime.ExceptionServices;
using FS.AutoServiceDiscovery.Extensions.Caching;
using Microsoft.Extensions.Logging;
using static FS.AutoServiceDiscovery.Extensions.Diagnostics.AutoServiceDiscoveryInstrumentation;

namespace FS.AutoServiceDiscovery.Extensions.Discovery;

/// <summary>How an assembly scan used the scan cache.</summary>
internal enum ScanCacheResult
{
    /// <summary>No cache configured: the assembly was scanned.</summary>
    Disabled,

    /// <summary>The candidates came from the cache.</summary>
    Hit,

    /// <summary>Not cached: the assembly was scanned and the result cached.</summary>
    Miss
}

/// <summary>
/// Candidate types of one assembly, how the scan cache was used, how long the scan took (lookup included) and how long
/// the cache lookup alone took (zero without a cache).
/// </summary>
internal readonly record struct AssemblyScan(Assembly Assembly, IReadOnlyList<Type> Candidates, ScanCacheResult Cache, TimeSpan ScanDuration,
    TimeSpan LookupDuration)
{
    public bool FromCache => Cache == ScanCacheResult.Hit;
}

/// <summary>
/// First stage of discovery: assemblies to candidate types, through the scan cache when there is one. Results are
/// returned in assembly order whether or not the scan ran in parallel.
/// </summary>
internal static class AssemblyScanner
{
    /// <summary>Fewer assemblies than this are always scanned sequentially; the parallel overhead is not worth it.</summary>
    internal const int ParallelThreshold = 4;

    public static AssemblyScan[] Scan(IReadOnlyList<Assembly> assemblies, IAssemblyScanCache? cache, bool parallel,
        int? maxDegreeOfParallelism, DiscoveryRun run)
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
                    results[i] = ScanOne(assemblies[i], cache, run);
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
                results[i] = ScanOne(assemblies[i], cache, run);
        }

        return results;
    }

    private static AssemblyScan ScanOne(Assembly assembly, IAssemblyScanCache? cache, DiscoveryRun run)
    {
        var name = assembly.GetName().Name ?? "unknown";
        var activity = Source.HasListeners() ? StartSpan("scan " + name, run.SpanContext) : null;
        if (activity is { IsAllDataRequested: true })
            activity.SetTag(AssemblyTag, name);

        var start = run.TimeProvider.GetTimestamp();
        try
        {
            var scan = Lookup(assembly, name, cache, run, start, out var lookupDuration)
                       ?? Fresh(assembly, name, cache, run, start, lookupDuration);

            if (activity is { IsAllDataRequested: true })
            {
                activity.SetTag(CacheResultTag, CacheResultName(scan.Cache));
                activity.SetTag(CandidateCountTag, scan.Candidates.Count);
            }

            EndSpan(activity, Success);
            var duration = run.Instruments.AssemblyScanDuration;
            if (duration.Enabled)
                duration.Record(scan.ScanDuration.TotalSeconds, new KeyValuePair<string, object?>(AssemblyTag, name),
                    new KeyValuePair<string, object?>(CacheResultTag, CacheResultName(scan.Cache)));
            return scan;
        }
        catch (Exception ex)
        {
            EndSpan(activity, Error, ex);
            throw;
        }
    }

    private static AssemblyScan? Lookup(Assembly assembly, string name, IAssemblyScanCache? cache, DiscoveryRun run, long start,
        out TimeSpan lookupDuration)
    {
        lookupDuration = TimeSpan.Zero;
        if (cache is null)
            return null;

        var hit = cache.TryGetCachedResults(assembly, out var cached);
        lookupDuration = run.TimeProvider.GetElapsedTime(start);
        var lookups = run.Instruments.CacheLookups;
        if (lookups.Enabled)
            lookups.Add(1, new KeyValuePair<string, object?>(CacheResultTag, CacheResultName(hit ? ScanCacheResult.Hit : ScanCacheResult.Miss)));
        if (!hit)
            return null;

        run.Logger.LogDebug("Using cached scan of {AssemblyName} ({Count} candidate types)", name, cached!.Count);
        return new AssemblyScan(assembly, cached, ScanCacheResult.Hit, lookupDuration, lookupDuration);
    }

    private static AssemblyScan Fresh(Assembly assembly, string name, IAssemblyScanCache? cache, DiscoveryRun run, long start,
        TimeSpan lookupDuration)
    {
        var candidates = FindCandidates(assembly, run.Logger);
        cache?.CacheResults(assembly, candidates);
        var elapsed = run.TimeProvider.GetElapsedTime(start);

        run.Logger.LogDebug("Scanned {AssemblyName} in {Duration:F1}ms, found {Count} candidate types",
            name, elapsed.TotalMilliseconds, candidates.Length);
        return new AssemblyScan(assembly, candidates, cache is null ? ScanCacheResult.Disabled : ScanCacheResult.Miss, elapsed, lookupDuration);
    }

    private static string CacheResultName(ScanCacheResult result) => result switch
    {
        ScanCacheResult.Hit => "hit",
        ScanCacheResult.Miss => "miss",
        _ => "disabled"
    };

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

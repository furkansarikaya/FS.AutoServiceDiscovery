using System.Reflection;
using System.Runtime.ExceptionServices;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.Diagnostics;
using FS.AutoServiceDiscovery.Extensions.Reporting;
using FS.AutoServiceDiscovery.Extensions.SourceGeneration;
using Microsoft.Extensions.Logging;
using static FS.AutoServiceDiscovery.Extensions.Diagnostics.AutoServiceDiscoveryInstrumentation;

namespace FS.AutoServiceDiscovery.Extensions.Discovery;

/// <summary>
/// Candidate types of one assembly (in <see cref="Assembly.GetTypes"/> order), where they came from (scan cache or
/// generated manifest), how long the scan took (lookup included) and how long the cache lookup alone took (zero without
/// a cache).
/// </summary>
internal readonly record struct AssemblyScan(Assembly Assembly, IReadOnlyList<TypeMetadata> Candidates, ScanCacheResult Cache, TimeSpan ScanDuration,
    TimeSpan LookupDuration)
{
    public bool FromCache => Cache == ScanCacheResult.Hit;
}

/// <summary>
/// First stage of discovery: assemblies to candidate types, from the assembly's generated manifest when it has one,
/// otherwise by reflection through the scan cache when there is one. Results are returned in assembly order whether or
/// not the scan ran in parallel.
/// </summary>
internal static class AssemblyScanner
{
    /// <summary>Fewer assemblies than this are always scanned sequentially; the parallel overhead is not worth it.</summary>
    internal const int ParallelThreshold = 4;

    public static AssemblyScan[] Scan(IReadOnlyList<Assembly> assemblies, IAssemblyScanCache? cache, bool useGeneratedManifests,
        bool parallel, int? maxDegreeOfParallelism, DiscoveryRun run)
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
                    results[i] = ScanOne(assemblies[i], cache, useGeneratedManifests, run);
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
                results[i] = ScanOne(assemblies[i], cache, useGeneratedManifests, run);
        }

        return results;
    }

    private static AssemblyScan ScanOne(Assembly assembly, IAssemblyScanCache? cache, bool useGeneratedManifests, DiscoveryRun run)
    {
        var name = assembly.GetName().Name ?? "unknown";
        var activity = Source.HasListeners() ? StartSpan("scan " + name, run.SpanContext) : null;
        if (activity is { IsAllDataRequested: true })
            activity.SetTag(AssemblyTag, name);

        var start = run.TimeProvider.GetTimestamp();
        try
        {
            var scan = (useGeneratedManifests ? FromManifest(assembly, name, run, start) : null)
                       ?? Lookup(assembly, name, cache, run, start, out var lookupDuration)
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

    /// <summary>The candidates of the assembly's generated manifest; null when it has none or it cannot be read.</summary>
    private static AssemblyScan? FromManifest(Assembly assembly, string name, DiscoveryRun run, long start)
    {
        if (!GeneratedManifestRegistry.TryGetCandidates(assembly, out var candidates, out var failure))
        {
            if (failure is not null)
                Log.ManifestFailed(run.Logger, failure, name);
            return null;
        }

        var elapsed = run.TimeProvider.GetElapsedTime(start);
        Log.ScannedFromManifest(run.Logger, name, elapsed.TotalMilliseconds, candidates.Count);
        return new AssemblyScan(assembly, candidates, ScanCacheResult.Generated, elapsed, TimeSpan.Zero);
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

        Log.ScanCacheHit(run.Logger, name, cached!.Count);
        return new AssemblyScan(assembly, cached.Select(TypeMetadata.For).ToArray(), ScanCacheResult.Hit, lookupDuration, lookupDuration);
    }

    private static AssemblyScan Fresh(Assembly assembly, string name, IAssemblyScanCache? cache, DiscoveryRun run, long start,
        TimeSpan lookupDuration)
    {
        var candidates = FindCandidates(assembly, run.Logger);
        cache?.CacheResults(assembly, candidates.Select(c => c.Type).ToArray());
        var elapsed = run.TimeProvider.GetElapsedTime(start);

        Log.Scanned(run.Logger, name, elapsed.TotalMilliseconds, candidates.Length);
        return new AssemblyScan(assembly, candidates, cache is null ? ScanCacheResult.Disabled : ScanCacheResult.Miss, elapsed, lookupDuration);
    }

    private static string CacheResultName(ScanCacheResult result) => result switch
    {
        ScanCacheResult.Hit => "hit",
        ScanCacheResult.Miss => "miss",
        ScanCacheResult.Generated => "generated",
        _ => "disabled"
    };

    private static TypeMetadata[] FindCandidates(Assembly assembly, ILogger logger)
    {
        Type?[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            Log.TypeLoadIssues(logger, assembly.GetName().Name);
            types = ex.Types;
        }

        var candidates = new List<TypeMetadata>();
        foreach (var type in types)
        {
            if (type is not null && TypeMetadata.IsCandidate(type) && TypeMetadata.For(type) is { Kind: not null } metadata)
                candidates.Add(metadata);
        }

        return candidates.ToArray();
    }
}

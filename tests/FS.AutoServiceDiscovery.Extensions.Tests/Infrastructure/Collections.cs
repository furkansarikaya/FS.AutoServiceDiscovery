namespace FS.AutoServiceDiscovery.Extensions.Tests.Infrastructure;

/// <summary>
/// Tests that read or reset process-wide state (the default assembly scan cache and the type metadata cache of
/// <c>PerformanceServiceCollectionExtensions</c>/<c>OptimizedTypeScanner</c>) run alone: every other test that takes
/// the optimized path touches the same caches.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessWideStateCollection
{
    public const string Name = "Process-wide discovery caches";
}

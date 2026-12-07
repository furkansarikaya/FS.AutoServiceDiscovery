using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary>Assembly scanning: parallelism, the scan cache option and assemblies that fail to load.</summary>
public sealed class PipelineTests
{
    private static readonly Assembly[] AllFixtures = [Fixture.Basic, Fixture.Generics, Fixture.Decorators, Fixture.Conditional, Fixture.Scopes];

    [Fact]
    public void Parallel_scan_registers_the_same_descriptors_in_the_same_order_as_a_sequential_scan()
    {
        static string[] Run(bool parallel, int? degree)
        {
            var services = new ServiceCollection().AddAutoServices(o =>
            {
                o.EnablePerformanceOptimizations = false;
                o.EnableParallelProcessing = parallel;
                o.MaxDegreeOfParallelism = degree;
            }, AllFixtures);
            return services.Select(Describe).ToArray();
        }

        var sequential = Run(parallel: false, degree: null);

        Assert.Equal(sequential, Run(parallel: true, degree: 4));
        Assert.Equal(sequential, Run(parallel: true, degree: null));
        Assert.Equal(sequential, Run(parallel: true, degree: 1));
        Assert.Contains(sequential, d => d.StartsWith(typeof(ISingletonClock).FullName!, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void MaxDegreeOfParallelism_below_one_is_rejected(int degree)
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ServiceCollection().AddAutoServices(o => o.MaxDegreeOfParallelism = degree, Fixture.Basic));

        Assert.Contains(nameof(AutoServiceOptions.MaxDegreeOfParallelism), ex.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Assembly_that_cannot_list_its_types_fails_discovery_with_its_own_exception(bool parallel)
    {
        var broken = new FakeAssembly("Broken", new NotSupportedException("no types"));

        var ex = Assert.Throws<NotSupportedException>(() => new ServiceCollection().AddAutoServices(o =>
        {
            o.EnablePerformanceOptimizations = false;
            o.EnableParallelProcessing = parallel;
            o.MaxDegreeOfParallelism = 4;
        }, Fixture.Basic, Fixture.Generics, broken, Fixture.Scopes));

        Assert.Equal("no types", ex.Message);
    }

    [Fact]
    public void Types_that_load_are_discovered_when_some_types_of_an_assembly_fail_to_load()
    {
        var partial = new FakeAssembly("Partial", new ReflectionTypeLoadException(
            [typeof(SingletonClock), null, typeof(PlainHelper)], [new TypeLoadException("missing dependency")]));
        var logs = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(logs);

        services.AddAutoServices(o => o.EnablePerformanceOptimizations = false, partial);

        Assert.Equal(typeof(SingletonClock), Assert.Single(services.For<ISingletonClock>()).ImplementationType);
        Assert.Contains(logs.MessagesAt(LogLevel.Warning), m => m.Contains("Partial") && m.Contains("type loading issues"));
    }

    [Fact]
    public void Without_performance_optimizations_the_custom_cache_is_not_used()
    {
        var cache = new MemoryAssemblyScanCache();

        new ServiceCollection().AddAutoServices(o =>
        {
            o.EnablePerformanceOptimizations = false;
            o.CustomCache = cache;
        }, Fixture.Basic);

        Assert.Equal(0, cache.GetStatistics().TotalRequests);
    }

    [Fact]
    public void Custom_cache_replaces_the_default_cache()
    {
        var cache = new MemoryAssemblyScanCache();

        var first = new ServiceCollection().AddAutoServices(Discover.ReflectionScan(o => o.CustomCache = cache), Fixture.Basic);
        var second = new ServiceCollection().AddAutoServices(Discover.ReflectionScan(o => o.CustomCache = cache), Fixture.Basic);

        var statistics = cache.GetStatistics();
        Assert.Equal((2L, 1L, 1L), (statistics.TotalRequests, statistics.CacheHits, statistics.CacheMisses));
        Assert.Equal(first.Select(Describe), second.Select(Describe));
    }

    [Fact]
    public void Cache_entries_that_are_not_candidates_are_ignored()
    {
        var cache = new MemoryAssemblyScanCache();
        cache.CacheResults(Fixture.Basic, [typeof(PlainHelper), typeof(string), typeof(SingletonClock)]);

        var services = new ServiceCollection().AddAutoServices(Discover.ReflectionScan(o => o.CustomCache = cache), Fixture.Basic);

        Assert.Equal(typeof(ISingletonClock), Assert.Single(services).ServiceType);
    }

    private static string Describe(ServiceDescriptor d) =>
        $"{d.ServiceType.FullName}|{d.ServiceKey}|{(d.IsKeyedService ? d.KeyedImplementationType : d.ImplementationType)?.FullName ?? "factory"}|{d.Lifetime}";

    /// <summary>An assembly whose <see cref="GetTypes"/> throws the given exception.</summary>
    private sealed class FakeAssembly(string name, Exception error) : Assembly
    {
        public override string FullName => name;

        public override AssemblyName GetName(bool copiedName) => new(name);

        public override Type[] GetTypes() => throw error;
    }
}

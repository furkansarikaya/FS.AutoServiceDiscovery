using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Architecture.Conventions;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Performance;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Decorators;
using FS.AutoServiceDiscovery.Extensions.Tests.Plugins;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Performance;

/// <summary><see cref="OptimizedDiscoveryService"/>: the discovery pipeline without registration.</summary>
public sealed class OptimizedDiscoveryServiceTests
{
    private static ServiceProvider Build(Action<AutoDiscoveryInfrastructureOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAutoDiscoveryInfrastructure(configure);
        return services.BuildStrict();
    }

    [Fact]
    public async Task Reports_what_AddAutoServices_would_register()
    {
        using var provider = Build();
        var sut = provider.GetRequiredService<IOptimizedDiscoveryService>();

        var task = sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions());
        var result = await task;

        Assert.True(task.IsCompletedSuccessfully);
        Assert.True(result.IsSuccessful);
        Assert.Null(result.Exception);
        var clock = Assert.Single(result.AllDiscoveredServices, s => s.ImplementationType == typeof(SingletonClock));
        Assert.Equal(typeof(ISingletonClock), clock.ServiceType);
        Assert.Equal(ServiceLifetime.Singleton, clock.Lifetime);
        Assert.Equal(2, result.AllDiscoveredServices.Count(s => s.ImplementationType == typeof(DocumentStore)));
        Assert.Contains(result.AllDiscoveredServices, s => s.ServiceType == typeof(IPaymentGateway) && Equals(s.ServiceKey, "stripe"));
        Assert.DoesNotContain(result.AllDiscoveredServices, s => s.ImplementationType == typeof(PlainHelper));
    }

    [Fact]
    public async Task Options_filter_the_results()
    {
        using var provider = Build();
        var sut = provider.GetRequiredService<IOptimizedDiscoveryService>();

        var result = await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { Profile = "Production", IsTestEnvironment = true });

        Assert.Equal(typeof(SmtpEmailSender), Assert.Single(result.AllDiscoveredServices, s => s.ServiceType == typeof(IEmailSender)).ImplementationType);
        Assert.DoesNotContain(result.AllDiscoveredServices, s => s.ServiceType == typeof(IExternalApiClient));
    }

    [Fact]
    public async Task Decorators_are_reported_as_decorators()
    {
        using var provider = Build();
        var sut = provider.GetRequiredService<IOptimizedDiscoveryService>();

        var result = await sut.DiscoverServicesAsync([Fixture.Decorators], new AutoServiceOptions());

        var decorator = Assert.Single(result.AllDiscoveredServices, s => s.ImplementationType == typeof(LoggingMessageSender));
        Assert.True(decorator.IsDecorator);
        Assert.Equal(typeof(IMessageSender), decorator.DecoratedServiceType);
        Assert.Equal(1, decorator.Order);
    }

    [Fact]
    public async Task Uses_the_container_cache_and_reports_cached_and_scanned_assemblies()
    {
        using var provider = Build(o => o.EnablePerformanceMetrics = true);
        var sut = provider.GetRequiredService<IOptimizedDiscoveryService>();
        var cache = provider.GetRequiredService<IAssemblyScanCache>();

        var first = await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { UseGeneratedManifests = false });
        var second = await sut.DiscoverServicesAsync([Fixture.Basic, Fixture.Generics], new AutoServiceOptions { UseGeneratedManifests = false });

        Assert.Equal([Fixture.Basic], first.ProcessedAssemblies);
        Assert.Empty(first.CachedAssemblies);
        Assert.Equal([Fixture.Basic], second.CachedAssemblies);
        Assert.Equal([Fixture.Generics], second.ProcessedAssemblies);
        Assert.Equal(50, second.CacheHitRatio);
        Assert.Equal(1, cache.GetStatistics().CacheHits);
        Assert.Equal(first.AllDiscoveredServices.Count, second.AllDiscoveredServices.Count(s => s.ImplementationType.Assembly == Fixture.Basic));

        var metrics = sut.GetPerformanceStatistics();
        Assert.Equal(["FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic", "FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Generics"],
            metrics.AssemblyMetrics.Select(m => m.AssemblyName).Order());
        Assert.Equal(first.AllDiscoveredServices.Count + second.AllDiscoveredServices.Count, metrics.TotalServiceRegistrations);
    }

    [Fact]
    public async Task Without_performance_optimizations_nothing_is_cached()
    {
        using var provider = Build();
        var sut = provider.GetRequiredService<IOptimizedDiscoveryService>();
        var options = new AutoServiceOptions { EnablePerformanceOptimizations = false };

        await sut.DiscoverServicesAsync([Fixture.Basic], options);
        var second = await sut.DiscoverServicesAsync([Fixture.Basic], options);

        Assert.Empty(second.CachedAssemblies);
        Assert.Equal(0, provider.GetRequiredService<IAssemblyScanCache>().GetStatistics().TotalRequests);
    }

    [Fact]
    public async Task Naming_conventions_of_the_container_are_consulted()
    {
        using var provider = Build(o => o.AddNamingConvention(new FirstInterfaceConvention()));
        var sut = provider.GetRequiredService<IOptimizedDiscoveryService>();

        var result = await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions());

        Assert.Equal(typeof(IFirstAmbiguous), Assert.Single(result.AllDiscoveredServices, s => s.ImplementationType == typeof(AmbiguousService)).ServiceType);
    }

    [Fact]
    public async Task Plugins_registered_with_the_coordinator_add_their_services()
    {
        var metrics = new PerformanceMetricsCollector();
        var coordinator = new PluginCoordinator(metrics, NullLogger<PluginCoordinator>.Instance);
        coordinator.RegisterPlugin(new TestPlugin("p") { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>()] });
        var sut = Create(coordinator: coordinator, metrics: metrics);

        var result = await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions());

        Assert.NotNull(result.PluginExecutionResult);
        Assert.Contains(result.AllDiscoveredServices, s => s.ImplementationType == typeof(PluginServiceA));
        Assert.Contains(result.AllDiscoveredServices, s => s.ImplementationType == typeof(SingletonClock));
    }

    [Fact]
    public async Task Failure_is_reported_in_the_result_and_logged()
    {
        var logs = new CapturingLoggerFactory();
        var sut = Create(logger: logs.CreateLogger<OptimizedDiscoveryService>());

        var result = await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { MaxDegreeOfParallelism = 0 });

        Assert.False(result.IsSuccessful);
        Assert.IsType<ArgumentOutOfRangeException>(result.Exception);
        Assert.Equal(result.Exception!.Message, result.ErrorMessage);
        Assert.Single(logs.MessagesAt(LogLevel.Error));
    }

    [Fact]
    public async Task Logging_follows_EnableLogging()
    {
        var logs = new CapturingLoggerFactory();
        var sut = Create(logger: logs.CreateLogger<OptimizedDiscoveryService>());

        await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { EnableLogging = false });
        Assert.Empty(logs.Entries);

        await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions());
        Assert.Contains(logs.MessagesAt(LogLevel.Information), m => m.Contains("Optimized discovery completed"));
    }

    [Fact]
    public async Task Scan_cache_lookups_are_recorded_in_the_metrics_collector()
    {
        var clock = TestClock.Create();
        var metrics = new PerformanceMetricsCollector(clock);
        var sut = Create(cache: new MemoryAssemblyScanCache(), metrics: metrics);

        await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { TimeProvider = clock, UseGeneratedManifests = false });
        await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { TimeProvider = clock, UseGeneratedManifests = false });
        await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { TimeProvider = clock, EnablePerformanceOptimizations = false, UseGeneratedManifests = false });
        // A generated manifest is read without a cache lookup.
        await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { TimeProvider = clock });

        var lookups = Assert.Single(sut.GetPerformanceStatistics().CacheMetrics);
        Assert.Equal(OptimizedDiscoveryService.CacheLookupOperation, lookups.OperationType);
        Assert.Equal(2, lookups.OperationCount);
        Assert.Equal(50, lookups.HitRate);
        Assert.Equal(0, lookups.AverageOperationTimeMs);
        Assert.Equal(3, Assert.Single(sut.GetPerformanceStatistics().AssemblyMetrics).ScanCount); // the miss, the uncached scan and the manifest
    }

    [Fact]
    public async Task Reset_clears_the_cache_and_the_metrics()
    {
        var cache = new MemoryAssemblyScanCache();
        var metrics = new PerformanceMetricsCollector();
        var sut = Create(cache: cache, metrics: metrics);
        await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions());

        sut.Reset();

        Assert.Equal(0, cache.GetStatistics().CachedAssembliesCount);
        Assert.Empty(sut.GetPerformanceStatistics().AssemblyMetrics);
        Assert.Equal(0, sut.GetPerformanceStatistics().TotalServiceRegistrations);
    }

    [Fact]
    public async Task Arguments_are_required()
    {
        var sut = Create();
        var metrics = new NoOpPerformanceMetricsCollector();
        var coordinator = new PluginCoordinator(metrics, NullLogger<PluginCoordinator>.Instance);
        var resolver = new NamingConventionResolver([]);
        var cache = new MemoryAssemblyScanCache();
        var logger = NullLogger<OptimizedDiscoveryService>.Instance;

        await Assert.ThrowsAsync<ArgumentNullException>(() => sut.DiscoverServicesAsync(null!, new AutoServiceOptions()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => sut.DiscoverServicesAsync([Fixture.Basic], null!));
        Assert.Throws<ArgumentNullException>(() => new OptimizedDiscoveryService(null!, coordinator, resolver, metrics, logger));
        Assert.Throws<ArgumentNullException>(() => new OptimizedDiscoveryService(cache, null!, resolver, metrics, logger));
        Assert.Throws<ArgumentNullException>(() => new OptimizedDiscoveryService(cache, coordinator, null!, metrics, logger));
        Assert.Throws<ArgumentNullException>(() => new OptimizedDiscoveryService(cache, coordinator, resolver, null!, logger));
        Assert.Throws<ArgumentNullException>(() => new OptimizedDiscoveryService(cache, coordinator, resolver, metrics, null!));
    }

    private static OptimizedDiscoveryService Create(IAssemblyScanCache? cache = null, IPluginCoordinator? coordinator = null,
        IPerformanceMetricsCollector? metrics = null, ILogger<OptimizedDiscoveryService>? logger = null)
    {
        metrics ??= new NoOpPerformanceMetricsCollector();
        return new OptimizedDiscoveryService(
            cache ?? new MemoryAssemblyScanCache(),
            coordinator ?? new PluginCoordinator(metrics, NullLogger<PluginCoordinator>.Instance),
            new NamingConventionResolver([new StandardInterfacePrefixConvention()]),
            metrics,
            logger ?? NullLogger<OptimizedDiscoveryService>.Instance);
    }

    private sealed class FirstInterfaceConvention : INamingConvention
    {
        public string Name => "first interface";

        public int Priority => 1;

        public bool CanApplyTo(Type implementationType) => implementationType == typeof(AmbiguousService);

        public Type? ResolveServiceType(Type implementationType, IEnumerable<Type> availableInterfaces) => availableInterfaces.First();
    }
}

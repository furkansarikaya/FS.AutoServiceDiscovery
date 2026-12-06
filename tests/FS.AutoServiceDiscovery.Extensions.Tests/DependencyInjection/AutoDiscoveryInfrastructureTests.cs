using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Architecture.Conventions;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Performance;
using FS.AutoServiceDiscovery.Extensions.Tests.Plugins;

namespace FS.AutoServiceDiscovery.Extensions.Tests.DependencyInjection;

/// <summary><c>AddAutoDiscoveryInfrastructure</c> and its companion registration helpers.</summary>
public sealed class AutoDiscoveryInfrastructureTests
{
    private static ServiceProvider Build(Action<AutoDiscoveryInfrastructureOptions>? configure = null, Action<IServiceCollection>? more = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAutoDiscoveryInfrastructure(configure);
        more?.Invoke(services);
        return services.BuildStrict();
    }

    [Fact]
    public void Registers_the_core_components()
    {
        using var provider = Build();

        Assert.IsType<AutoDiscoveryInfrastructureOptions>(provider.GetRequiredService<AutoDiscoveryInfrastructureOptions>());
        Assert.IsType<MemoryAssemblyScanCache>(provider.GetRequiredService<IAssemblyScanCache>());
        Assert.Same(provider.GetRequiredService<IAssemblyScanCache>(), provider.GetRequiredService<IAssemblyScanCache>());
        Assert.IsType<OptimizedTypeScanner>(provider.GetRequiredService<OptimizedTypeScanner>());
        Assert.IsType<NoOpPerformanceMetricsCollector>(provider.GetRequiredService<IPerformanceMetricsCollector>());
        Assert.IsType<PluginCoordinator>(provider.GetRequiredService<IPluginCoordinator>());
        Assert.IsType<OptimizedDiscoveryService>(provider.GetRequiredService<IOptimizedDiscoveryService>());
        Assert.IsType<NamingConventionResolver>(provider.GetRequiredService<INamingConventionResolver>());
        Assert.IsType<StandardInterfacePrefixConvention>(Assert.Single(provider.GetServices<INamingConvention>()));
        Assert.Empty(provider.GetServices<IServiceDiscoveryPlugin>());
    }

    [Fact]
    public void Cache_statistics_and_metrics_summary_are_read_from_the_registered_components()
    {
        using var provider = Build();
        var cache = provider.GetRequiredService<IAssemblyScanCache>();
        cache.TryGetCachedResults(Fixture.Basic, out _);

        Assert.Equal(1, provider.GetRequiredService<CacheStatistics>().CacheMisses);
        Assert.Empty(provider.GetRequiredService<PerformanceMetricsSummary>().AssemblyMetrics);
    }

    [Fact]
    public void Default_cache_configuration_is_the_production_preset()
    {
        using var provider = Build();

        var configuration = provider.GetRequiredService<CacheConfiguration>();

        Assert.Equal(CacheConfiguration.ForProduction().MaxCachedAssemblies, configuration.MaxCachedAssemblies);
        Assert.Equal(CacheConfiguration.ForProduction().MaxCacheAge, configuration.MaxCacheAge);
    }

    [Fact]
    public void Given_cache_configuration_is_registered()
    {
        var configuration = CacheConfiguration.ForTesting();

        using var provider = Build(o => o.CacheConfiguration = configuration);

        Assert.Same(configuration, provider.GetRequiredService<CacheConfiguration>());
    }

    [Fact]
    public void EnablePerformanceMetrics_registers_the_real_collector()
    {
        using var provider = Build(o => o.EnablePerformanceMetrics = true);

        var collector = provider.GetRequiredService<IPerformanceMetricsCollector>();
        collector.RecordAssemblyScan("A", TimeSpan.FromMilliseconds(1), 2, true);

        Assert.IsType<PerformanceMetricsCollector>(collector);
        Assert.Equal(2, Assert.Single(provider.GetRequiredService<PerformanceMetricsSummary>().AssemblyMetrics).TotalServicesFound);
    }

    [Fact]
    public void Custom_conventions_and_plugins_are_registered_next_to_the_defaults()
    {
        var conventionInstance = new SuffixConvention("Instance");
        var pluginInstance = new TestPlugin("instance");

        using var provider = Build(o => o
            .AddNamingConvention<SuffixConvention>()
            .AddNamingConvention(conventionInstance)
            .AddPlugin<PluginDiscoveryTests.StaticPlugin>()
            .AddPlugin(pluginInstance));

        var conventions = provider.GetServices<INamingConvention>().ToList();
        Assert.Equal(3, conventions.Count);
        Assert.IsType<StandardInterfacePrefixConvention>(conventions[0]);
        Assert.Contains(conventionInstance, conventions);

        var plugins = provider.GetServices<IServiceDiscoveryPlugin>().ToList();
        Assert.Equal(2, plugins.Count);
        Assert.Contains(plugins, p => p is PluginDiscoveryTests.StaticPlugin);
        Assert.Contains(pluginInstance, plugins);

        Assert.Equal(3, provider.GetRequiredService<INamingConventionResolver>().GetRegisteredConventions().Count());
    }

    [Fact]
    public void Calling_twice_does_not_duplicate_the_singletons()
    {
        var services = new ServiceCollection();

        services.AddAutoDiscoveryInfrastructure();
        services.AddAutoDiscoveryInfrastructure();

        Assert.Single(services.For<IAssemblyScanCache>());
        Assert.Single(services.For<IPerformanceMetricsCollector>());
        Assert.Single(services.For<IPluginCoordinator>());
        Assert.Single(services.For<INamingConventionResolver>());
    }

    [Fact]
    public void Companion_helpers_add_conventions_and_plugins()
    {
        using var provider = Build(more: s => s
            .AddNamingConvention<SuffixConvention>()
            .AddServiceDiscoveryPlugin<PluginDiscoveryTests.StaticPlugin>());

        Assert.Equal(2, provider.GetServices<INamingConvention>().Count());
        Assert.IsType<PluginDiscoveryTests.StaticPlugin>(Assert.Single(provider.GetServices<IServiceDiscoveryPlugin>()));
    }

    [Fact]
    public void UseAssemblyScanCache_replaces_the_cache()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAutoDiscoveryInfrastructure();

        services.UseAssemblyScanCache<CountingCache>();

        Assert.Equal(typeof(CountingCache), Assert.Single(services.For<IAssemblyScanCache>()).ImplementationType);
        using var provider = services.BuildStrict();
        Assert.IsType<CountingCache>(provider.GetRequiredService<IAssemblyScanCache>());
    }

    [Fact]
    public void UseAssemblyScanCache_without_infrastructure_just_registers_the_cache()
    {
        var services = new ServiceCollection();

        services.UseAssemblyScanCache<CountingCache>();

        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services.For<IAssemblyScanCache>()).Lifetime);
    }

    [Fact]
    public void UseCacheConfiguration_registers_the_configuration()
    {
        var configuration = CacheConfiguration.ForDevelopment();
        var services = new ServiceCollection();

        services.UseCacheConfiguration(configuration);

        using var provider = services.BuildStrict();
        Assert.Same(configuration, provider.GetRequiredService<CacheConfiguration>());
    }

    [Fact]
    public void EnablePerformanceMonitoring_swaps_the_no_op_collector()
    {
        var services = new ServiceCollection();
        services.AddAutoDiscoveryInfrastructure();

        services.EnablePerformanceMonitoring();

        Assert.Equal(typeof(PerformanceMetricsCollector), Assert.Single(services.For<IPerformanceMetricsCollector>()).ImplementationType);
        Assert.Single(new ServiceCollection().EnablePerformanceMonitoring().For<IPerformanceMetricsCollector>());
    }

    [Fact]
    public void Cache_configuration_presets()
    {
        var development = CacheConfiguration.ForDevelopment();
        var production = CacheConfiguration.ForProduction();
        var testing = CacheConfiguration.ForTesting();
        var defaults = new CacheConfiguration();

        Assert.Equal((20, TimeSpan.FromMinutes(10), true, false),
            (development.MaxCachedAssemblies, development.MaxCacheAge, development.EnableDetailedLogging, development.EnablePreloading));
        Assert.Equal((100, TimeSpan.FromHours(4), false, true),
            (production.MaxCachedAssemblies, production.MaxCacheAge, production.EnableDetailedLogging, production.EnablePreloading));
        Assert.Equal((10, TimeSpan.FromMinutes(1), false, false),
            (testing.MaxCachedAssemblies, testing.MaxCacheAge, testing.EnableDetailedLogging, testing.EnablePreloading));
        Assert.Equal((50, TimeSpan.FromHours(1), false, false),
            (defaults.MaxCachedAssemblies, defaults.MaxCacheAge, defaults.EnableDetailedLogging, defaults.EnablePreloading));
        Assert.Empty(defaults.PreloadPatterns);
    }

    public sealed class SuffixConvention(string suffix) : INamingConvention
    {
        public SuffixConvention() : this("Default")
        {
        }

        public string Name => $"Suffix {suffix}";

        public int Priority => 50;

        public bool CanApplyTo(Type implementationType) => true;

        public Type? ResolveServiceType(Type implementationType, IEnumerable<Type> availableInterfaces) => null;
    }

    public sealed class CountingCache : IAssemblyScanCache
    {
        public bool TryGetCachedResults(Assembly assembly, out IEnumerable<ServiceRegistrationInfo>? cachedResults)
        {
            cachedResults = null;
            return false;
        }

        public void CacheResults(Assembly assembly, IEnumerable<ServiceRegistrationInfo> results)
        {
        }

        public void ClearCache()
        {
        }

        public CacheStatistics GetStatistics() => new();
    }
}

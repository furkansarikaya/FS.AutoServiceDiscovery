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
    public void Coordinator_receives_the_plugins_added_through_the_options()
    {
        var instance = new TestPlugin("instance", 1);

        using var provider = Build(o => o.AddPlugin<PluginDiscoveryTests.StaticPlugin>().AddPlugin(instance));

        var registered = provider.GetRequiredService<IPluginCoordinator>().GetRegisteredPlugins().ToList();
        Assert.Equal(["instance", "static"], registered.Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Coordinator_receives_the_plugins_added_with_AddServiceDiscoveryPlugin()
    {
        using var provider = Build(more: s => s.AddServiceDiscoveryPlugin<PluginDiscoveryTests.StaticPlugin>());

        Assert.Equal("static", Assert.Single(provider.GetRequiredService<IPluginCoordinator>().GetRegisteredPlugins()).Name);
    }

    [Fact]
    public async Task Optimized_discovery_runs_the_plugins_registered_in_the_container()
    {
        var plugin = new TestPlugin("instance") { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>(ServiceLifetime.Singleton)] };
        using var provider = Build(o => o.AddPlugin(plugin));

        var result = await provider.GetRequiredService<IOptimizedDiscoveryService>()
            .DiscoverServicesAsync([Fixture.Scopes], new AutoServiceOptions { UseGeneratedManifests = false });

        Assert.True(result.IsSuccessful);
        Assert.Contains(result.AllDiscoveredServices, i => i.ImplementationType == typeof(PluginServiceA));
        Assert.Equal(["instance"], result.PluginExecutionResult!.PluginResults.Select(r => r.PluginName));
        Assert.Contains("Discover:FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Scopes", plugin.Calls);
    }

    [Fact]
    public void Duplicate_plugin_names_are_rejected_when_the_coordinator_is_created()
    {
        using var provider = Build(o => o.AddPlugin(new TestPlugin("same")).AddPlugin(new TestPlugin("same")));

        var ex = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IPluginCoordinator>());

        Assert.Contains("A plugin with name 'same' is already registered", ex.Message);
    }

    [Fact]
    public void Stateful_components_are_singletons_and_snapshots_and_conventions_stay_transient()
    {
        var services = new ServiceCollection();
        services.AddAutoDiscoveryInfrastructure();

        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services.For<IPluginCoordinator>()).Lifetime);
        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services.For<IOptimizedDiscoveryService>()).Lifetime);
        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services.For<INamingConventionResolver>()).Lifetime);
        Assert.Equal(ServiceLifetime.Transient, Assert.Single(services.For<INamingConvention>()).Lifetime);
        Assert.Equal(ServiceLifetime.Transient, Assert.Single(services.For<CacheStatistics>()).Lifetime);
    }

    [Fact]
    public void A_plugin_registered_on_the_coordinator_is_seen_by_every_resolution_and_by_the_discovery_service()
    {
        using var provider = Build();
        provider.GetRequiredService<IPluginCoordinator>().RegisterPlugin(new TestPlugin("late", 3));

        Assert.Same(provider.GetRequiredService<IPluginCoordinator>(), provider.GetRequiredService<IPluginCoordinator>());
        Assert.Equal("late", Assert.Single(provider.GetRequiredService<IPluginCoordinator>().GetRegisteredPlugins()).Name);
        Assert.Same(provider.GetRequiredService<IOptimizedDiscoveryService>(), provider.GetRequiredService<IOptimizedDiscoveryService>());

        using var scope = provider.CreateScope();
        Assert.Equal("late", Assert.Single(scope.ServiceProvider.GetRequiredService<IPluginCoordinator>().GetRegisteredPlugins()).Name);
    }

    [Fact]
    public async Task Coordinator_statistics_accumulate_across_resolutions_and_discovery_runs_the_registered_plugin()
    {
        var plugin = new TestPlugin("late") { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>(ServiceLifetime.Singleton)] };
        using var provider = Build();
        provider.GetRequiredService<IPluginCoordinator>().RegisterPlugin(plugin);
        var options = new AutoServiceOptions { UseGeneratedManifests = false };

        var first = await provider.GetRequiredService<IOptimizedDiscoveryService>().DiscoverServicesAsync([Fixture.Scopes], options);
        var second = await provider.GetRequiredService<IOptimizedDiscoveryService>().DiscoverServicesAsync([Fixture.Scopes], options);

        Assert.Equal(["late"], first.PluginExecutionResult!.PluginResults.Select(r => r.PluginName));
        Assert.Equal(["late"], second.PluginExecutionResult!.PluginResults.Select(r => r.PluginName));
        Assert.Equal(2, provider.GetRequiredService<IPluginCoordinator>().GetStatistics().TotalExecutions);
    }

    [Fact]
    public void The_convention_resolver_is_shared_and_conventions_are_captured_once()
    {
        using var provider = Build(o => o.AddNamingConvention<SuffixConvention>());

        var resolver = provider.GetRequiredService<INamingConventionResolver>();

        Assert.Same(resolver, provider.GetRequiredService<INamingConventionResolver>());
        Assert.Equal(2, resolver.GetRegisteredConventions().Count());
        Assert.NotSame(provider.GetServices<INamingConvention>().Last(), provider.GetServices<INamingConvention>().Last());
    }

    [Fact]
    public void A_coordinator_registered_first_is_not_replaced()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTransient<IPluginCoordinator, CustomCoordinator>();
        services.AddAutoDiscoveryInfrastructure();

        using var provider = services.BuildStrict();

        Assert.Equal(ServiceLifetime.Transient, Assert.Single(services.For<IPluginCoordinator>()).Lifetime);
        Assert.IsType<CustomCoordinator>(provider.GetRequiredService<IPluginCoordinator>());
    }

    private sealed class CustomCoordinator : IPluginCoordinator
    {
        public PluginExecutionResult ExecutePlugins(IEnumerable<System.Reflection.Assembly> assemblies, AutoServiceOptions options) => new();

        public void RegisterPlugin(IServiceDiscoveryPlugin plugin)
        {
        }

        public bool UnregisterPlugin(string pluginName) => false;

        public IEnumerable<PluginInfo> GetRegisteredPlugins() => [];

        public PluginCoordinatorStatistics GetStatistics() => new();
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
    public void EnablePerformanceMonitoring_swaps_the_no_op_collector()
    {
        var services = new ServiceCollection();
        services.AddAutoDiscoveryInfrastructure();

        services.EnablePerformanceMonitoring();

        Assert.Equal(typeof(PerformanceMetricsCollector), Assert.Single(services.For<IPerformanceMetricsCollector>()).ImplementationType);
        Assert.Single(new ServiceCollection().EnablePerformanceMonitoring().For<IPerformanceMetricsCollector>());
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
        public bool TryGetCachedResults(Assembly assembly, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IReadOnlyList<Type>? candidateTypes)
        {
            candidateTypes = null;
            return false;
        }

        public void CacheResults(Assembly assembly, IReadOnlyList<Type> candidateTypes)
        {
        }

        public void ClearCache()
        {
        }

        public CacheStatistics GetStatistics() => new();
    }
}

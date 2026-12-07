using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Architecture.Conventions;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.Configuration.FluentConfiguration;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Performance;
using FS.AutoServiceDiscovery.Extensions.Tests.Plugins;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Time;

/// <summary>
/// Every time the library reports comes from an injected <see cref="TimeProvider"/>: the options' provider during
/// discovery, the constructor's provider in DI-constructed components. Durations are therefore exact.
/// </summary>
public sealed class InjectedTimeTests
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(250);

    [Fact]
    public void Options_default_to_the_system_clock_and_reject_null()
    {
        var options = new AutoServiceOptions();

        Assert.Same(TimeProvider.System, options.TimeProvider);
        Assert.Throws<ArgumentNullException>(() => options.TimeProvider = null!);
    }

    [Fact]
    public void Discovery_logs_the_duration_measured_with_the_options_clock()
    {
        var clock = TestClock.Create();
        var logs = new CapturingLoggerFactory();

        new ServiceCollection().AddAutoServicesWithCustomOptimizations(new ClockAdvancingCache(clock, Step), Discover.ReflectionScan(o =>
        {
            o.LoggerFactory = logs;
            o.TimeProvider = clock;
        }), Fixture.Basic);

        Assert.Contains(logs.MessagesAt(LogLevel.Information), m => m.StartsWith("Service discovery completed in 250.0ms", StringComparison.Ordinal));
    }

    [Fact]
    public void Fluent_configuration_stamps_its_context_and_passes_the_clock_to_discovery()
    {
        var created = TestClock.Create();
        var discovery = TestClock.Create();

        var configuration = new FluentAutoServiceConfiguration(created);
        created.Advance(TimeSpan.FromHours(1));
        configuration.FromAssemblies(Fixture.Basic).WithTimeProvider(discovery);

        Assert.Equal(TestClock.Start.UtcDateTime, configuration.Context.CreatedAt);
        Assert.Same(discovery, configuration.BuildOptions().TimeProvider);
        Assert.Same(TimeProvider.System, new FluentAutoServiceConfiguration().FromAssemblies(Fixture.Basic).BuildOptions().TimeProvider);
        Assert.Throws<ArgumentNullException>(() => configuration.WithTimeProvider(null!));
        Assert.Equal(default, new ConfigurationContext().CreatedAt);
    }

    [Fact]
    public void Fluent_builder_passes_the_clock_to_discovery()
    {
        var clock = TestClock.Create();
        var logs = new CapturingLoggerFactory();
        var convention = new AdvancingConvention(clock, Step);

        new ServiceCollection().ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithLoggerFactory(logs)
            .WithTimeProvider(clock)
            .WithNamingConvention(convention)
            .Apply();

        // The only time that passes is the fluent naming convention's.
        Assert.True(convention.Calls > 0);
        var expected = (Step * convention.Calls).TotalMilliseconds.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains(logs.MessagesAt(LogLevel.Information), m => m.StartsWith($"Service discovery completed in {expected}ms", StringComparison.Ordinal));
    }

    [Fact]
    public void Naming_convention_execution_time_comes_from_the_resolver_clock()
    {
        var clock = TestClock.Create();
        var resolver = new NamingConventionResolver([new AdvancingConvention(clock, Step)], clock);

        resolver.ResolveServiceType(typeof(PluginServiceA), [typeof(IPluginService)]);

        Assert.Equal(Step, resolver.GetStatistics().ConventionMetrics["advancing"].TotalExecutionTime);
    }

    [Fact]
    public void Plugin_coordinator_times_come_from_its_clock()
    {
        var clock = TestClock.Create();
        var metrics = new PerformanceMetricsCollector(clock);
        var coordinator = new PluginCoordinator(metrics, NullLogger<PluginCoordinator>.Instance, clock);
        clock.Advance(TimeSpan.FromMinutes(1));
        coordinator.RegisterPlugin(new TestPlugin("slow")
        {
            Discover = (_, _) =>
            {
                clock.Advance(Step);
                return [];
            }
        });
        coordinator.RegisterPlugin(new TestPlugin("failing") { Discover = (_, _) => { clock.Advance(Step * 2); throw new InvalidOperationException("boom"); } });
        coordinator.RegisterPlugin(new TestPlugin("idle") { CanProcess = _ => false });

        var result = coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());
        clock.Advance(TimeSpan.FromMinutes(1));
        var statistics = coordinator.GetStatistics();

        Assert.Equal(Step, result.PluginResults.Single(p => p.PluginName == "slow").ExecutionTime);
        Assert.Equal(Step * 2, result.PluginResults.Single(p => p.PluginName == "failing").ExecutionTime);
        Assert.Equal(TimeSpan.Zero, result.PluginResults.Single(p => p.PluginName == "idle").ExecutionTime);
        Assert.Equal(Step * 3, result.TotalExecutionTime);
        Assert.All(coordinator.GetRegisteredPlugins(), p => Assert.Equal(TestClock.Start.UtcDateTime.AddMinutes(1), p.RegistrationTime));
        Assert.Equal(TestClock.Start.UtcDateTime, statistics.StatisticsStartTime);
        Assert.Equal(TimeSpan.FromMinutes(2) + Step * 3, statistics.StatisticsCollectionDuration);
        Assert.Equal(statistics.StatisticsCollectionDuration, statistics.CreateSnapshot().StatisticsCollectionDuration);
        Assert.Equal(250, metrics.GetMetricsSummary().PluginMetrics.Single(p => p.PluginName == "slow").AverageExecutionTimeMs);
    }

    [Fact]
    public void Performance_collectors_read_their_clock()
    {
        var clock = TestClock.Create();
        var collector = new PerformanceMetricsCollector(clock);
        clock.Advance(TimeSpan.FromMinutes(1));
        collector.RecordAssemblyScan("A", Step, 1, true);
        clock.Advance(TimeSpan.FromMinutes(1));

        var summary = collector.GetMetricsSummary();

        Assert.Equal(TestClock.Start.UtcDateTime, summary.CollectionStartTime);
        Assert.Equal(TestClock.Start.UtcDateTime.AddMinutes(2), summary.CollectionEndTime);
        Assert.Equal(TestClock.Start.UtcDateTime.AddMinutes(1), Assert.Single(summary.AssemblyMetrics).LastScanTime);

        collector.ResetMetrics();
        Assert.Equal(TestClock.Start.UtcDateTime.AddMinutes(2), collector.GetMetricsSummary().CollectionStartTime);

        var empty = new NoOpPerformanceMetricsCollector(clock).GetMetricsSummary();
        Assert.Equal(TestClock.Start.UtcDateTime.AddMinutes(2), empty.CollectionStartTime);
        Assert.Equal(empty.CollectionStartTime, empty.CollectionEndTime);
    }

    [Fact]
    public async Task Optimized_discovery_result_times_come_from_the_service_clock()
    {
        var clock = TestClock.Create();
        var sut = new OptimizedDiscoveryService(new ClockAdvancingCache(clock, Step), new PluginCoordinator(new NoOpPerformanceMetricsCollector(),
                NullLogger<PluginCoordinator>.Instance), new NamingConventionResolver([]), new NoOpPerformanceMetricsCollector(),
            NullLogger<OptimizedDiscoveryService>.Instance, clock);

        var result = await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { TimeProvider = clock, UseGeneratedManifests = false });

        Assert.True(result.IsSuccessful);
        Assert.Equal(TestClock.Start.UtcDateTime, result.StartTime);
        Assert.Equal(Step, result.TotalExecutionTime);

        var failed = await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { MaxDegreeOfParallelism = 0 });
        Assert.False(failed.IsSuccessful);
        Assert.Equal(TimeSpan.Zero, failed.TotalExecutionTime);
    }

    [Fact]
    public void Container_built_components_use_a_registered_time_provider()
    {
        var clock = TestClock.Create();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(clock);
        services.AddAutoDiscoveryInfrastructure(o => o.EnablePerformanceMetrics = true);
        using var provider = services.BuildStrict();
        var coordinator = provider.GetRequiredService<IPluginCoordinator>(); // singleton: created now, on first resolution
        clock.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(TestClock.Start.UtcDateTime, coordinator.GetStatistics().StatisticsStartTime);
        Assert.Equal(TestClock.Start.UtcDateTime.AddMinutes(5), provider.GetRequiredService<IPerformanceMetricsCollector>().GetMetricsSummary().CollectionEndTime);
    }

    [Fact]
    public void Container_built_components_work_without_a_registered_time_provider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAutoDiscoveryInfrastructure();
        using var provider = services.BuildStrict();

        Assert.NotNull(provider.GetRequiredService<IOptimizedDiscoveryService>());
        Assert.NotNull(provider.GetRequiredService<INamingConventionResolver>());
        Assert.NotEqual(default, provider.GetRequiredService<IPluginCoordinator>().GetStatistics().StatisticsStartTime);
    }

    /// <summary>Resolves the first interface and takes exactly <paramref name="cost"/> on the fake clock.</summary>
    private sealed class AdvancingConvention(FakeTimeProvider clock, TimeSpan cost) : INamingConvention
    {
        public string Name => "advancing";

        public int Priority => 1;

        public bool CanApplyTo(Type implementationType) => true;

        public int Calls { get; private set; }

        public Type? ResolveServiceType(Type implementationType, IEnumerable<Type> availableInterfaces)
        {
            Calls++;
            clock.Advance(cost);
            return availableInterfaces.FirstOrDefault();
        }
    }
}

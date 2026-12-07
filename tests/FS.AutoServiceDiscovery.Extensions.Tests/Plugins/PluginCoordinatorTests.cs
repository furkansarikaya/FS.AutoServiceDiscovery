using System.Reflection;
using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Performance;
using FS.AutoServiceDiscovery.Extensions.Tests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Plugins;

public sealed class PluginCoordinatorTests
{
    private readonly PerformanceMetricsCollector _metrics = new();
    private readonly PluginCoordinator _coordinator;

    public PluginCoordinatorTests()
    {
        _coordinator = new PluginCoordinator(_metrics, NullLogger<PluginCoordinator>.Instance);
    }

    [Fact]
    public void Constructor_rejects_null_dependencies()
    {
        Assert.Throws<ArgumentNullException>(() => new PluginCoordinator(null!, NullLogger<PluginCoordinator>.Instance));
        Assert.Throws<ArgumentNullException>(() => new PluginCoordinator(_metrics, null!));
    }

    [Fact]
    public void Constructor_registers_the_plugins_it_is_given()
    {
        var coordinator = new PluginCoordinator(_metrics, NullLogger<PluginCoordinator>.Instance, plugins: [new TestPlugin("a"), new TestPlugin("b", 2)]);

        Assert.Equal(["a", "b"], coordinator.GetRegisteredPlugins().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(2, coordinator.GetStatistics().RegisteredPluginsCount);
    }

    [Fact]
    public void Constructor_applies_the_registration_rules_to_the_plugins_it_is_given()
    {
        Assert.Throws<ArgumentException>(() =>
            new PluginCoordinator(_metrics, NullLogger<PluginCoordinator>.Instance, plugins: [new TestPlugin(" ")]));
        Assert.Throws<InvalidOperationException>(() =>
            new PluginCoordinator(_metrics, NullLogger<PluginCoordinator>.Instance, plugins: [new TestPlugin("a"), new TestPlugin("a")]));
    }

    [Fact]
    public void RegisterPlugin_lists_the_plugin()
    {
        _coordinator.RegisterPlugin(new TestPlugin("alpha", 5));

        var info = Assert.Single(_coordinator.GetRegisteredPlugins());
        Assert.Equal("alpha", info.Name);
        Assert.Equal(5, info.Priority);
        Assert.Equal(typeof(TestPlugin).FullName, info.TypeName);
        Assert.Equal(1, _coordinator.GetStatistics().RegisteredPluginsCount);
    }

    [Fact]
    public void RegisterPlugin_rejects_null_unnamed_and_duplicate_plugins()
    {
        _coordinator.RegisterPlugin(new TestPlugin("alpha"));

        Assert.Throws<ArgumentNullException>(() => _coordinator.RegisterPlugin(null!));
        Assert.Throws<ArgumentException>(() => _coordinator.RegisterPlugin(new TestPlugin(" ")));
        var ex = Assert.Throws<InvalidOperationException>(() => _coordinator.RegisterPlugin(new TestPlugin("alpha")));
        Assert.Contains("alpha", ex.Message);
    }

    [Fact]
    public void UnregisterPlugin_removes_by_name()
    {
        _coordinator.RegisterPlugin(new TestPlugin("alpha"));
        _coordinator.RegisterPlugin(new TestPlugin("beta"));

        Assert.True(_coordinator.UnregisterPlugin("alpha"));
        Assert.False(_coordinator.UnregisterPlugin("alpha"));
        Assert.False(_coordinator.UnregisterPlugin(" "));
        Assert.Equal("beta", Assert.Single(_coordinator.GetRegisteredPlugins()).Name);
        Assert.Equal(1, _coordinator.GetStatistics().RegisteredPluginsCount);
    }

    [Fact]
    public void ExecutePlugins_runs_plugins_by_priority_and_collects_valid_services()
    {
        var order = new List<string>();
        var late = new TestPlugin("late", 10)
        {
            Discover = (_, _) => { order.Add("late"); return [TestPlugin.Info<IPluginService, PluginServiceB>()]; }
        };
        var early = new TestPlugin("early", 1)
        {
            Discover = (_, _) => { order.Add("early"); return [TestPlugin.Info<IPluginService, PluginServiceA>()]; }
        };
        _coordinator.RegisterPlugin(late);
        _coordinator.RegisterPlugin(early);

        var result = _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());

        Assert.Equal(["early", "late"], order);
        Assert.True(result.IsSuccessful);
        Assert.False(result.HasErrors);
        Assert.Equal([typeof(PluginServiceA), typeof(PluginServiceB)], result.AllDiscoveredServices.Select(s => s.ImplementationType));
        Assert.Equal(["early", "late"], result.PluginResults.Select(r => r.PluginName));
        Assert.Equal([1, 2], result.PluginResults.Select(r => r.ExecutionOrder));
        Assert.All(result.PluginResults, r => Assert.True(r.IsSuccessful));
        // Each plugin validates against what the earlier plugins already contributed.
        Assert.Equal([0], early.PreviouslyDiscoveredCounts);
        Assert.Equal([1], late.PreviouslyDiscoveredCounts);
    }

    [Fact]
    public void ExecutePlugins_passes_only_assemblies_the_plugin_can_process()
    {
        var plugin = new TestPlugin("picky") { CanProcess = a => a == Fixture.Generics };
        _coordinator.RegisterPlugin(plugin);

        _coordinator.ExecutePlugins([Fixture.Basic, Fixture.Generics], new AutoServiceOptions());

        Assert.Equal(["Discover:FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Generics"],
            plugin.Calls.Where(c => c.StartsWith("Discover", StringComparison.Ordinal)));
    }

    [Fact]
    public void ExecutePlugins_skips_discovery_for_a_plugin_without_relevant_assemblies()
    {
        var plugin = new TestPlugin("none") { CanProcess = _ => false };
        _coordinator.RegisterPlugin(plugin);

        var result = _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());

        Assert.DoesNotContain(plugin.Calls, c => c.StartsWith("Discover", StringComparison.Ordinal));
        Assert.Empty(plugin.PreviouslyDiscoveredCounts);
        var pluginResult = Assert.Single(result.PluginResults);
        Assert.True(pluginResult.ValidationResult.IsValid);
        Assert.Empty(result.AllDiscoveredServices);
        Assert.False(result.HasErrors);
    }

    [Fact]
    public void ExecutePlugins_drops_services_of_a_plugin_whose_validation_fails()
    {
        _coordinator.RegisterPlugin(new TestPlugin("bad", 1)
        {
            Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>()],
            Validate = (_, _) => PluginValidationResult.Failure("nope")
        });
        _coordinator.RegisterPlugin(new TestPlugin("good", 2)
        {
            Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceB>()]
        });

        var result = _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());

        Assert.False(result.IsSuccessful);
        Assert.True(result.HasErrors);
        Assert.Equal([typeof(PluginServiceB)], result.AllDiscoveredServices.Select(s => s.ImplementationType));
        var bad = result.PluginResults[0];
        Assert.False(bad.IsSuccessful);
        Assert.Equal(["nope"], bad.ValidationResult.Errors);
        Assert.Single(bad.DiscoveredServices);
        Assert.True(result.PluginResults[1].IsSuccessful);
    }

    [Fact]
    public void ExecutePlugins_isolates_a_plugin_that_throws()
    {
        _coordinator.RegisterPlugin(new TestPlugin("throws", 1) { Discover = (_, _) => throw new InvalidOperationException("kaboom") });
        _coordinator.RegisterPlugin(new TestPlugin("fine", 2) { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>()] });

        var result = _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions { EnableLogging = false });

        Assert.True(result.HasErrors);
        Assert.False(result.IsSuccessful);
        var failed = result.PluginResults[0];
        Assert.False(failed.IsSuccessful);
        Assert.Equal(["Plugin execution failed: kaboom"], failed.ValidationResult.Errors);
        Assert.Single(result.AllDiscoveredServices);
    }

    [Fact]
    public void ExecutePlugins_records_plugin_metrics()
    {
        _coordinator.RegisterPlugin(new TestPlugin("ok", 1) { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>(), TestPlugin.Info<IPluginService, PluginServiceB>()] });
        _coordinator.RegisterPlugin(new TestPlugin("throws", 2) { Discover = (_, _) => throw new InvalidOperationException("x") });

        _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());

        var plugins = _metrics.GetMetricsSummary().PluginMetrics.ToDictionary(p => p.PluginName);
        Assert.Equal(1, plugins["ok"].ExecutionCount);
        Assert.Equal(2, plugins["ok"].TotalServicesDiscovered);
        Assert.Equal(100, plugins["ok"].SuccessRate);
        Assert.Equal(0, plugins["throws"].SuccessRate);
        Assert.Equal(1, plugins["throws"].AverageErrorsPerExecution);
    }

    [Fact]
    public void Statistics_accumulate_across_executions()
    {
        _coordinator.RegisterPlugin(new TestPlugin("a", 1) { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>()] });
        _coordinator.RegisterPlugin(new TestPlugin("b", 2) { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceB>()] });

        _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());
        _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());
        _coordinator.RegisterPlugin(new TestPlugin("c", 3) { Validate = (_, _) => PluginValidationResult.Failure("x") });
        _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());

        var statistics = _coordinator.GetStatistics();
        Assert.Equal(3, statistics.RegisteredPluginsCount);
        Assert.Equal(3, statistics.TotalExecutions);
        Assert.Equal(2, statistics.SuccessfulExecutions);
        Assert.Equal(7, statistics.TotalPluginsExecuted);
        Assert.Equal(6, statistics.TotalServicesDiscovered);
        Assert.Equal(200.0 / 3, statistics.SuccessRate, 10);
        Assert.Equal(7.0 / 3, statistics.AveragePluginsPerExecution, 10);
        Assert.Equal(2.0, statistics.AverageServicesPerExecution, 10);
    }

    [Fact]
    public void ExecutePlugins_without_plugins_succeeds_with_nothing()
    {
        var result = _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());

        Assert.True(result.IsSuccessful);
        Assert.Empty(result.PluginResults);
        Assert.Empty(result.AllDiscoveredServices);
        Assert.Equal(0, result.Statistics.SuccessRate);
        Assert.Equal(0, result.Statistics.AveragePluginExecutionTimeMs);
    }

    [Fact]
    public void Execution_statistics_summarize_the_plugin_results()
    {
        var result = new PluginExecutionResult();
        result.PluginResults.Add(new PluginExecutionResult.PluginResult { PluginName = "a", IsSuccessful = true, ExecutionTime = TimeSpan.FromMilliseconds(10) });
        result.PluginResults.Add(new PluginExecutionResult.PluginResult { PluginName = "b", IsSuccessful = false, ExecutionTime = TimeSpan.FromMilliseconds(30) });
        result.PluginResults.Add(new PluginExecutionResult.PluginResult { PluginName = "c", IsSuccessful = true });
        result.AllDiscoveredServices.Add(TestPlugin.Info<IPluginService, PluginServiceA>());
        result.TotalExecutionTime = TimeSpan.FromMilliseconds(1234.9);

        var statistics = result.Statistics;

        Assert.Equal(3, statistics.TotalPluginsExecuted);
        Assert.Equal(2, statistics.SuccessfulPlugins);
        Assert.Equal(1, statistics.FailedPlugins);
        Assert.Equal(1, statistics.TotalServicesDiscovered);
        Assert.Equal(1234, statistics.TotalExecutionTimeMs);
        Assert.Equal(40.0 / 3, statistics.AveragePluginExecutionTimeMs, 10);
        Assert.Equal(200.0 / 3, statistics.SuccessRate, 10);
    }

    [Fact]
    public void Coordinator_statistics_snapshot_copies_the_counters()
    {
        var statistics = new PluginCoordinatorStatistics
        {
            RegisteredPluginsCount = 2,
            TotalExecutions = 4,
            SuccessfulExecutions = 3,
            TotalPluginsExecuted = 8,
            TotalServicesDiscovered = 12,
            StatisticsStartTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        };

        var snapshot = statistics.CreateSnapshot();

        Assert.NotSame(statistics, snapshot);
        Assert.Equal((2, 4L, 3L, 8L, 12L), (snapshot.RegisteredPluginsCount, snapshot.TotalExecutions, snapshot.SuccessfulExecutions,
            snapshot.TotalPluginsExecuted, snapshot.TotalServicesDiscovered));
        Assert.Equal(statistics.StatisticsStartTime, snapshot.StatisticsStartTime);
        Assert.Equal(75, snapshot.SuccessRate);
        Assert.Equal(2, snapshot.AveragePluginsPerExecution);
        Assert.Equal(3, snapshot.AverageServicesPerExecution);
        Assert.Equal(0, new PluginCoordinatorStatistics().SuccessRate);
        Assert.Equal(0, new PluginCoordinatorStatistics().AveragePluginsPerExecution);
        Assert.Equal(0, new PluginCoordinatorStatistics().AverageServicesPerExecution);
    }

    [Fact]
    public void PluginInfo_defaults()
    {
        var info = new PluginInfo();

        Assert.Equal(string.Empty, info.Name);
        Assert.Equal(string.Empty, info.TypeName);
        Assert.Null(info.LastExecutionTime);
        Assert.Null(info.Version);
    }

    [Fact]
    public void PluginInfo_has_no_members_that_were_never_filled()
    {
        var members = typeof(PluginInfo).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal);

        Assert.Equal(["LastExecutionTime", "Name", "Priority", "RegistrationTime", "TypeName", "Version"], members);
    }

    [Fact]
    public void GetRegisteredPlugins_reports_the_version_of_the_plugin_assembly()
    {
        _coordinator.RegisterPlugin(new TestPlugin("alpha"));
        var assembly = typeof(TestPlugin).Assembly;

        var info = Assert.Single(_coordinator.GetRegisteredPlugins());

        Assert.False(string.IsNullOrEmpty(info.Version));
        Assert.Equal(assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion, info.Version);
    }

    [Fact]
    public void LastExecutionTime_is_null_until_the_plugin_has_run_successfully_and_then_follows_the_clock()
    {
        var clock = TestClock.Create();
        var coordinator = new PluginCoordinator(_metrics, NullLogger<PluginCoordinator>.Instance, clock);
        coordinator.RegisterPlugin(new TestPlugin("ok", 1));
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Null(Assert.Single(coordinator.GetRegisteredPlugins()).LastExecutionTime);

        coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());
        var first = Assert.Single(coordinator.GetRegisteredPlugins());
        clock.Advance(TimeSpan.FromMinutes(3));
        coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());
        var second = Assert.Single(coordinator.GetRegisteredPlugins());

        Assert.Equal(TestClock.Start.UtcDateTime.AddMinutes(2), first.LastExecutionTime);
        Assert.Equal(TestClock.Start.UtcDateTime, first.RegistrationTime);
        Assert.Equal(TestClock.Start.UtcDateTime.AddMinutes(5), second.LastExecutionTime);
        Assert.Equal(DateTimeKind.Utc, second.LastExecutionTime!.Value.Kind);
    }

    [Fact]
    public void LastExecutionTime_is_not_updated_by_a_failed_or_invalid_run()
    {
        var clock = TestClock.Create();
        var coordinator = new PluginCoordinator(_metrics, NullLogger<PluginCoordinator>.Instance, clock);
        coordinator.RegisterPlugin(new TestPlugin("throws", 1) { Discover = (_, _) => throw new InvalidOperationException("boom") });
        coordinator.RegisterPlugin(new TestPlugin("invalid", 2) { Validate = (_, _) => PluginValidationResult.Failure("no") });
        coordinator.RegisterPlugin(new TestPlugin("ok", 3));
        clock.Advance(TimeSpan.FromMinutes(1));

        coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());

        var byName = coordinator.GetRegisteredPlugins().ToDictionary(p => p.Name);
        Assert.Null(byName["throws"].LastExecutionTime);
        Assert.Null(byName["invalid"].LastExecutionTime);
        Assert.Equal(TestClock.Start.UtcDateTime.AddMinutes(1), byName["ok"].LastExecutionTime);
    }

    // ── Ordering, results and statistics ──

    [Fact]
    public void Plugins_with_equal_priority_run_in_name_order()
    {
        var order = new List<string>();
        foreach (var name in new[] { "delta", "charlie", "alpha", "echo", "bravo" })
            _coordinator.RegisterPlugin(new TestPlugin(name, 5) { Discover = (_, _) => { order.Add(name); return []; } });
        _coordinator.RegisterPlugin(new TestPlugin("zulu", 1) { Discover = (_, _) => { order.Add("zulu"); return []; } });

        var result = _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());

        Assert.Equal(["zulu", "alpha", "bravo", "charlie", "delta", "echo"], order);
        Assert.Equal(order, result.PluginResults.OrderBy(r => r.ExecutionOrder).Select(r => r.PluginName));
    }

    [Fact]
    public void Plugin_without_relevant_assemblies_is_successful()
    {
        _coordinator.RegisterPlugin(new TestPlugin("picky") { CanProcess = _ => false });

        var result = _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());

        var pluginResult = Assert.Single(result.PluginResults);
        Assert.True(pluginResult.IsSuccessful);
        Assert.True(result.IsSuccessful);
        Assert.Equal(0, result.Statistics.FailedPlugins);
    }

    [Fact]
    public void Every_plugin_result_has_an_execution_time()
    {
        _coordinator.RegisterPlugin(new TestPlugin("ok") { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>()] });
        _coordinator.RegisterPlugin(new TestPlugin("picky") { CanProcess = _ => false });
        _coordinator.RegisterPlugin(new TestPlugin("broken") { Discover = (_, _) => throw new InvalidOperationException("boom") });
        _coordinator.RegisterPlugin(new TestPlugin("invalid") { Validate = (_, _) => PluginValidationResult.Failure("no") });

        var result = _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());

        Assert.Equal(4, result.PluginResults.Count);
        Assert.All(result.PluginResults, r => Assert.NotNull(r.ExecutionTime));
    }

    [Fact]
    public void Statistics_are_exact_under_concurrent_execution()
    {
        _coordinator.RegisterPlugin(new PluginDiscoveryTests.StaticPlugin());
        const int executions = 2_000;

        Parallel.For(0, executions, new ParallelOptions { MaxDegreeOfParallelism = 8 },
            _ => _coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions { EnableLogging = false }));

        var statistics = _coordinator.GetStatistics();
        Assert.Equal(executions, statistics.TotalExecutions);
        Assert.Equal(executions, statistics.SuccessfulExecutions);
        Assert.Equal(executions, statistics.TotalPluginsExecuted);
        Assert.Equal(executions, statistics.TotalServicesDiscovered);
    }

    [Fact]
    public void Concurrent_registration_of_the_same_name_lets_exactly_one_win()
    {
        var failures = 0;

        Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            try
            {
                _coordinator.RegisterPlugin(new TestPlugin("same", i));
            }
            catch (InvalidOperationException)
            {
                Interlocked.Increment(ref failures);
            }
        });

        Assert.Equal(63, failures);
        Assert.Single(_coordinator.GetRegisteredPlugins());
        Assert.Equal(1, _coordinator.GetStatistics().RegisteredPluginsCount);
    }
}

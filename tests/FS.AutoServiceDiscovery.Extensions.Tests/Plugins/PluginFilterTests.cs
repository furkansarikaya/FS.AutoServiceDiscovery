using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Architecture.Conventions;
using FS.AutoServiceDiscovery.Extensions.Attributes;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.Performance;
using FS.AutoServiceDiscovery.Extensions.Reporting;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Conditional.Types;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Plugins;

/// <summary>
/// What a plugin returns goes through the same candidate filter as attribute-discovered classes: type filters, profile,
/// <c>IgnoreInTests</c> and conditions, with the same skip reasons.
/// </summary>
public sealed class PluginFilterTests
{
    private static Assembly NoAttributedTypes => typeof(PluginFilterTests).Assembly;

    private static ServiceRegistrationInfo Info<TImplementation>(Action<ServiceRegistrationInfo>? configure = null)
        where TImplementation : IPluginService
    {
        var info = TestPlugin.Info<IPluginService, TImplementation>();
        configure?.Invoke(info);
        return info;
    }

    private static TestPlugin PluginOf(params ServiceRegistrationInfo[] infos) => new("p") { Discover = (_, _) => infos };

    private static (ServiceCollection Services, DiscoveryReport Report) Register(TestPlugin plugin, Action<AutoServiceOptions>? configure = null)
    {
        var services = new ServiceCollection();
        var reports = new List<DiscoveryReport>();
        services.AddAutoServicesWithPlugin(plugin, o =>
        {
            configure?.Invoke(o);
            o.OnDiscoveryCompleted = reports.Add;
        }, NoAttributedTypes);
        return (services, Assert.Single(reports));
    }

    private static void AssertSkipped<TImplementation>(DiscoveryReport report, DiscoverySkipReason reason) =>
        Assert.Equal(reason, Assert.Single(report.Skipped, s => s.Type == typeof(TImplementation)).Reason);

    [Fact]
    public void A_profile_that_is_not_active_skips_the_plugin_service()
    {
        var plugin = PluginOf(Info<PluginServiceA>(i => i.Profile = "Production"), Info<PluginServiceB>(i => i.Profile = "Development"),
            Info<PluginServiceC>());

        var (services, report) = Register(plugin, o => o.Profile = "development");

        Assert.Equal([typeof(PluginServiceB), typeof(PluginServiceC)], services.For<IPluginService>().Select(d => d.ImplementationType));
        AssertSkipped<PluginServiceA>(report, DiscoverySkipReason.ProfileMismatch);
        Assert.DoesNotContain(report.Services, s => s.ImplementationType == typeof(PluginServiceA));
    }

    [Fact]
    public void IgnoreInTests_skips_the_plugin_service_only_in_a_test_environment()
    {
        var plugin = PluginOf(Info<PluginServiceA>(i => i.IgnoreInTests = true), Info<PluginServiceB>());

        var (production, _) = Register(plugin);
        var (testing, report) = Register(plugin, o => o.IsTestEnvironment = true);

        Assert.Equal(2, production.For<IPluginService>().Count());
        Assert.Equal(typeof(PluginServiceB), Assert.Single(testing.For<IPluginService>()).ImplementationType);
        AssertSkipped<PluginServiceA>(report, DiscoverySkipReason.TestExcluded);
    }

    [Fact]
    public void Conditions_decide_whether_the_plugin_service_is_registered()
    {
        var plugin = PluginOf(
            Info<PluginServiceA>(i => i.ConditionalAttributes = [new ConditionalServiceAttribute("Feature", "on")]),
            Info<PluginServiceB>(i => i.ConditionalAttributes = [new ConditionalServiceAttribute("Feature", "off")]));

        var (services, report) = Register(plugin, o => o.Configuration = TestConfiguration.From(("Feature", "ON")));

        Assert.Equal(typeof(PluginServiceA), Assert.Single(services.For<IPluginService>()).ImplementationType);
        AssertSkipped<PluginServiceB>(report, DiscoverySkipReason.ConditionFailed);
    }

    [Fact]
    public void A_condition_that_cannot_be_evaluated_skips_the_plugin_service_and_logs_a_warning()
    {
        var logs = new CapturingLoggerFactory();
        var plugin = PluginOf(Info<PluginServiceA>(i => i.ConditionalAttributes = [new ConditionalServiceAttribute(typeof(NotACondition))]));

        var (services, report) = Register(plugin, o => o.LoggerFactory = logs);

        Assert.Empty(services.For<IPluginService>());
        AssertSkipped<PluginServiceA>(report, DiscoverySkipReason.ConditionFailed);
        var warning = Assert.Single(logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains(nameof(PluginServiceA)));
        Assert.IsType<InvalidOperationException>(warning.Exception);
    }

    [Fact]
    public void Type_filters_apply_to_the_implementation_type_of_plugin_services()
    {
        var plugin = PluginOf(Info<PluginServiceA>(), Info<PluginServiceB>(), Info<PluginServiceC>());

        var (excluded, excludedReport) = Register(plugin, o => o.TypeExcludeFilters.Add(t => t == typeof(PluginServiceA)));
        var (included, includedReport) = Register(plugin, o => o.TypeIncludeFilters.Add(t => t == typeof(PluginServiceA)));

        Assert.Equal([typeof(PluginServiceB), typeof(PluginServiceC)], excluded.For<IPluginService>().Select(d => d.ImplementationType));
        AssertSkipped<PluginServiceA>(excludedReport, DiscoverySkipReason.TypeExcluded);
        Assert.Equal(typeof(PluginServiceA), Assert.Single(included.For<IPluginService>()).ImplementationType);
        AssertSkipped<PluginServiceB>(includedReport, DiscoverySkipReason.TypeNotIncluded);
        AssertSkipped<PluginServiceC>(includedReport, DiscoverySkipReason.TypeNotIncluded);
    }

    [Fact]
    public void Plugin_decorators_are_filtered_too()
    {
        var decorator = Info<PluginServiceB>(i =>
        {
            i.IsDecorator = true;
            i.DecoratedServiceType = typeof(IPluginService);
            i.Profile = "Production";
        });

        var (services, report) = Register(PluginOf(Info<PluginServiceA>(), decorator), o => o.Profile = "Development");

        Assert.Equal(typeof(PluginServiceA), Assert.Single(services.For<IPluginService>()).ImplementationType);
        Assert.Empty(report.Decorators);
        AssertSkipped<PluginServiceB>(report, DiscoverySkipReason.ProfileMismatch);
    }

    [Fact]
    public void Skipped_plugin_services_are_counted_and_not_shown_to_later_plugins()
    {
        var first = new TestPlugin("first", 1)
        {
            Discover = (_, _) => [Info<PluginServiceA>(i => i.Profile = "Production"), Info<PluginServiceB>()]
        };
        var second = new TestPlugin("second", 2) { Discover = (_, _) => [Info<PluginServiceC>()] };
        var reports = new List<DiscoveryReport>();

        new ServiceCollection().AddAutoServicesWithPlugins([first, second], o =>
        {
            o.Profile = "Development";
            o.OnDiscoveryCompleted = reports.Add;
        }, NoAttributedTypes);

        Assert.Single(Assert.Single(reports).Skipped);
        Assert.Equal([1], second.PreviouslyDiscoveredCounts);
    }

    [Fact]
    public async Task Optimized_discovery_filters_the_coordinator_plugins_the_same_way()
    {
        var reports = new List<DiscoveryReport>();
        var metrics = new NoOpPerformanceMetricsCollector();
        var coordinator = new PluginCoordinator(metrics, NullLogger<PluginCoordinator>.Instance,
            plugins: [PluginOf(Info<PluginServiceA>(i => i.Profile = "Production"), Info<PluginServiceB>(i => i.IgnoreInTests = true), Info<PluginServiceC>())]);
        var sut = new OptimizedDiscoveryService(new MemoryAssemblyScanCache(), coordinator,
            new NamingConventionResolver([new StandardInterfacePrefixConvention()]), metrics, NullLogger<OptimizedDiscoveryService>.Instance);

        var result = await sut.DiscoverServicesAsync([NoAttributedTypes],
            new AutoServiceOptions { Profile = "Development", IsTestEnvironment = true, OnDiscoveryCompleted = reports.Add });

        Assert.Equal([typeof(PluginServiceC)], result.AllDiscoveredServices.Select(i => i.ImplementationType));
        var report = Assert.Single(reports);
        Assert.Equal(typeof(PluginServiceC), Assert.Single(report.Services).ImplementationType);
        AssertSkipped<PluginServiceA>(report, DiscoverySkipReason.ProfileMismatch);
        AssertSkipped<PluginServiceB>(report, DiscoverySkipReason.TestExcluded);
    }
}

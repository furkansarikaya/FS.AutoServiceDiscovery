using FS.AutoServiceDiscovery.Extensions.Architecture;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Plugins;

/// <summary><c>AddAutoServicesWithPlugins</c> / <c>AddAutoServicesWithPlugin</c>.</summary>
public sealed class PluginDiscoveryTests
{
    [Fact]
    public void Registers_what_the_plugins_discover_ordered_by_service_order()
    {
        var services = new ServiceCollection();
        var plugins = new[]
        {
            new TestPlugin("second", 2) { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceB>(ServiceLifetime.Scoped, order: 1)] },
            new TestPlugin("first", 1) { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>(ServiceLifetime.Singleton, order: 5)] }
        };

        var returned = services.AddAutoServicesWithPlugins(plugins, null, Fixture.Basic);

        Assert.Same(services, returned);
        Assert.Equal([(typeof(PluginServiceB), ServiceLifetime.Scoped), (typeof(PluginServiceA), ServiceLifetime.Singleton)],
            services.Select(d => (d.ImplementationType!, d.Lifetime)));
    }

    [Fact]
    public void Plugins_run_in_priority_order_and_see_earlier_results()
    {
        var order = new List<string>();
        var low = new TestPlugin("low", 10) { Discover = (_, _) => { order.Add("low"); return [TestPlugin.Info<IPluginService, PluginServiceB>()]; } };
        var high = new TestPlugin("high", 1) { Discover = (_, _) => { order.Add("high"); return [TestPlugin.Info<IPluginService, PluginServiceA>()]; } };

        new ServiceCollection().AddAutoServicesWithPlugins([low, high], null, Fixture.Basic);

        Assert.Equal(["high", "low"], order);
        Assert.Equal([0], high.PreviouslyDiscoveredCounts);
        Assert.Equal([1], low.PreviouslyDiscoveredCounts);
    }

    [Fact]
    public void Each_assembly_the_plugin_accepts_is_passed_with_the_options()
    {
        AutoServiceOptions? seen = null;
        var plugin = new TestPlugin("p")
        {
            CanProcess = a => a != Fixture.Scopes,
            Discover = (_, options) => { seen = options; return []; }
        };

        new ServiceCollection().AddAutoServicesWithPlugin(plugin, o => o.Profile = "Qa", Fixture.Basic, Fixture.Scopes, Fixture.Generics);

        Assert.Equal(
            ["Discover:FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic", "Discover:FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Generics"],
            plugin.Calls.Where(c => c.StartsWith("Discover", StringComparison.Ordinal)));
        Assert.Equal("Qa", seen!.Profile);
    }

    [Fact]
    public void Failed_validation_throws_and_registers_nothing()
    {
        var services = new ServiceCollection();
        var plugin = new TestPlugin("strict")
        {
            Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>()],
            Validate = (_, _) => PluginValidationResult.Failure("missing dependency")
        };

        var ex = Assert.Throws<InvalidOperationException>(() => services.AddAutoServicesWithPlugin(plugin, null, Fixture.Basic));

        Assert.Equal("Plugin 'strict' validation failed: missing dependency", ex.Message);
        Assert.Empty(services);
    }

    [Fact]
    public void Plugin_exception_is_wrapped()
    {
        var services = new ServiceCollection();
        var plugin = new TestPlugin("broken") { Discover = (_, _) => throw new FormatException("bad format") };

        var ex = Assert.Throws<InvalidOperationException>(() =>
            services.AddAutoServicesWithPlugin(plugin, o => o.EnableLogging = false, Fixture.Basic));

        Assert.Contains("Plugin 'broken' encountered an error during discovery: bad format", ex.Message);
        Assert.IsType<FormatException>(ex.InnerException);
        Assert.Empty(services);
    }

    [Fact]
    public void Plugin_exception_is_logged_when_logging_is_enabled()
    {
        var logs = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(logs);
        var plugin = new TestPlugin("broken") { Discover = (_, _) => throw new FormatException("bad format") };

        Assert.Throws<InvalidOperationException>(() => services.AddAutoServicesWithPlugin(plugin, null, Fixture.Basic));

        var error = Assert.Single(logs.Entries, e => e.Level == LogLevel.Error);
        Assert.IsType<FormatException>(error.Exception);
        Assert.Contains("broken", error.Message);
    }

    [Fact]
    public void Validation_messages_are_logged_through_a_registered_logger_factory_instance()
    {
        var logs = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(logs);
        var plugin = new TestPlugin("chatty")
        {
            Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>()],
            Validate = (_, _) => PluginValidationResult.SuccessWithWarnings("watch out").AddInformation("fyi")
        };

        services.AddAutoServicesWithPlugin(plugin, null, Fixture.Basic);

        Assert.Contains(logs.MessagesAt(LogLevel.Warning), m => m.Contains("watch out"));
        Assert.Contains(logs.MessagesAt(LogLevel.Information), m => m.Contains("fyi"));
        Assert.All(logs.Entries, e => Assert.Equal("FS.AutoServiceDiscovery.Plugins", e.Category));
        Assert.Single(services.For<IPluginService>());
    }

    [Fact]
    public void Disabled_logging_logs_nothing()
    {
        var logs = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(logs);
        var plugin = new TestPlugin("quiet") { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>()] };

        services.AddAutoServicesWithPlugin(plugin, o => o.EnableLogging = false, Fixture.Basic);

        Assert.Empty(logs.Entries);
        Assert.Single(services.For<IPluginService>());
    }

    [Fact]
    public void Generic_overload_resolves_the_plugin_and_registers_its_services()
    {
        var services = new ServiceCollection();

        services.AddAutoServicesWithPlugin<StaticPlugin>(null, Fixture.Basic);

        Assert.Equal(typeof(PluginServiceC), Assert.Single(services.For<IPluginService>()).ImplementationType);
    }

    public sealed class StaticPlugin : IServiceDiscoveryPlugin
    {
        public string Name => "static";

        public int Priority => 0;

        public bool CanProcessAssembly(Assembly assembly) => true;

        public IEnumerable<ServiceRegistrationInfo> DiscoverServices(Assembly assembly, AutoServiceOptions options) =>
            [TestPlugin.Info<IPluginService, PluginServiceC>()];

        public PluginValidationResult ValidateDiscoveredServices(IEnumerable<ServiceRegistrationInfo> discoveredServices,
            IEnumerable<ServiceRegistrationInfo> allServices, AutoServiceOptions options) => PluginValidationResult.Success();
    }
}

public sealed class PluginValidationResultTests
{
    [Fact]
    public void Factories_set_validity_and_messages()
    {
        var success = PluginValidationResult.Success();
        var failure = PluginValidationResult.Failure("e");
        var warnings = PluginValidationResult.SuccessWithWarnings("w1", "w2");

        Assert.True(success.IsValid);
        Assert.False(success.HasMessages);
        Assert.False(failure.IsValid);
        Assert.Equal(["e"], failure.Errors);
        Assert.True(warnings.IsValid);
        Assert.Equal(["w1", "w2"], warnings.Warnings);
        Assert.Equal(2, warnings.TotalIssueCount);
    }

    [Fact]
    public void Adding_messages_updates_validity_and_counts()
    {
        var result = PluginValidationResult.Success().AddInformation("i");
        Assert.True(result.HasMessages);
        Assert.Equal(0, result.TotalIssueCount);

        result.AddWarning("w");
        Assert.True(result.IsValid);

        result.AddError("e");
        Assert.False(result.IsValid);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.Equal(["i"], result.Information);
    }
}

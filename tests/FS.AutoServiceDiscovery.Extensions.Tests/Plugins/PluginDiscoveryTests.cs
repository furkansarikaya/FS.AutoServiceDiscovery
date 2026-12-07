using FS.AutoServiceDiscovery.Extensions.Architecture;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Plugins;

/// <summary>
/// <c>AddAutoServicesWithPlugins</c> / <c>AddAutoServicesWithPlugin</c>. Attribute discovery runs too, so tests that
/// look at exactly what the plugins register scan <see cref="NoAttributedTypes"/> (the test assembly declares no
/// discovery attributes).
/// </summary>
public sealed class PluginDiscoveryTests
{
    private static Assembly NoAttributedTypes => typeof(PluginDiscoveryTests).Assembly;

    [Fact]
    public void Registers_what_the_plugins_discover_ordered_by_service_order()
    {
        var services = new ServiceCollection();
        var plugins = new[]
        {
            new TestPlugin("second", 2) { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceB>(ServiceLifetime.Scoped, order: 1)] },
            new TestPlugin("first", 1) { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>(ServiceLifetime.Singleton, order: 5)] }
        };

        var returned = services.AddAutoServicesWithPlugins(plugins, null, NoAttributedTypes);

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

        new ServiceCollection().AddAutoServicesWithPlugins([low, high], null, NoAttributedTypes);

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
        Assert.All(logs.Entries.Where(e => e.Message.Contains("chatty")), e => Assert.Equal("FS.AutoServiceDiscovery.Plugins", e.Category));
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
    public void Generic_overload_creates_the_plugin_and_registers_its_services()
    {
        var services = new ServiceCollection();

        services.AddAutoServicesWithPlugin<StaticPlugin>(null, Fixture.Basic);

        Assert.Equal(typeof(PluginServiceC), Assert.Single(services.For<IPluginService>()).ImplementationType);
    }

    [Fact]
    public void Generic_overload_does_not_register_the_plugin_or_touch_existing_registrations()
    {
        var factoryCalls = 0;
        var services = new ServiceCollection();
        services.AddSingleton<IDisposable>(_ => { factoryCalls++; return new MemoryStream(); });
        var before = services.ToArray();

        services.AddAutoServicesWithPlugin<StaticPlugin>(o => o.EnableScopeValidation = true, NoAttributedTypes);

        Assert.Empty(services.For<StaticPlugin>());
        Assert.Equal(before, services.Take(before.Length));
        Assert.Equal(0, factoryCalls);
    }

    // ── Plugins go through the same pipeline as attribute discovery ──

    [Fact]
    public void Attribute_discovery_runs_next_to_the_plugins()
    {
        var services = new ServiceCollection();
        var plugin = new TestPlugin("p") { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>()] };

        services.AddAutoServicesWithPlugin(plugin, null, Fixture.Basic);

        Assert.Single(services.For<Fixtures.Basic.ISingletonClock>());
        Assert.Equal(typeof(PluginServiceA), Assert.Single(services.For<IPluginService>()).ImplementationType);
    }

    [Fact]
    public void Plugins_see_the_attribute_discovered_services_and_decorators_when_validating()
    {
        IReadOnlyList<ServiceRegistrationInfo>? seen = null;
        var plugin = new TestPlugin("p") { Validate = (_, all) => { seen = all; return PluginValidationResult.Success(); } };

        new ServiceCollection().AddAutoServicesWithPlugin(plugin, null, Fixture.Decorators);

        Assert.Contains(seen!, i => i.ImplementationType == typeof(Fixtures.Decorators.MessageSender) && !i.IsDecorator);
        Assert.Contains(seen!, i => i.ImplementationType == typeof(Fixtures.Decorators.LoggingMessageSender) && i.IsDecorator);
    }

    [Fact]
    public void Plugin_service_key_registers_a_keyed_service()
    {
        var info = TestPlugin.Info<IPluginService, PluginServiceA>();
        info.ServiceKey = "a";
        var services = new ServiceCollection();

        services.AddAutoServicesWithPlugin(new TestPlugin("p") { Discover = (_, _) => [info] }, null, NoAttributedTypes);

        var descriptor = Assert.Single(services.For<IPluginService>());
        Assert.True(descriptor.IsKeyedService);
        Assert.Equal("a", descriptor.ServiceKey);
        using var provider = services.BuildStrict();
        Assert.IsType<PluginServiceA>(provider.GetRequiredKeyedService<IPluginService>("a"));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Plugin_registrations_honor_TryAdd(bool perRegistration, bool byDefault)
    {
        var info = TestPlugin.Info<IPluginService, PluginServiceA>();
        info.UseTryAdd = perRegistration;
        var existing = new PluginServiceC();
        var services = new ServiceCollection();
        services.AddSingleton<IPluginService>(existing);

        services.AddAutoServicesWithPlugin(new TestPlugin("p") { Discover = (_, _) => [info] }, o => o.UseTryAddByDefault = byDefault,
            NoAttributedTypes);

        Assert.Same(existing, Assert.Single(services.For<IPluginService>()).ImplementationInstance);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Plugin_decorators_wrap_the_registered_service(bool setsDecoratedServiceType)
    {
        var decorator = new ServiceRegistrationInfo
        {
            ServiceType = typeof(IPluginService), ImplementationType = typeof(PluginDecorator), IsDecorator = true,
            DecoratedServiceType = setsDecoratedServiceType ? typeof(IPluginService) : null
        };
        var plugin = new TestPlugin("p") { Discover = (_, _) => [decorator, TestPlugin.Info<IPluginService, PluginServiceA>()] };
        var services = new ServiceCollection();

        services.AddAutoServicesWithPlugin(plugin, null, NoAttributedTypes);

        using var provider = services.BuildStrict();
        var resolved = Assert.IsType<PluginDecorator>(provider.GetRequiredService<IPluginService>());
        Assert.IsType<PluginServiceA>(resolved.Inner);
    }

    [Fact]
    public void Scope_validation_covers_plugin_registrations()
    {
        var plugin = new TestPlugin("p")
        {
            Discover = (_, _) =>
            [
                TestPlugin.Info<Fixtures.Scopes.IRequestContext, Fixtures.Scopes.RequestContext>(ServiceLifetime.Scoped),
                TestPlugin.Info<Fixtures.Scopes.IReportCache, Fixtures.Scopes.ReportCache>(ServiceLifetime.Singleton)
            ]
        };

        var ex = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAutoServicesWithPlugin(plugin, o =>
        {
            o.EnableScopeValidation = true;
            o.ThrowOnScopeViolation = true;
        }, NoAttributedTypes));

        Assert.Contains(nameof(Fixtures.Scopes.ReportCache), ex.Message);
    }

    [Fact]
    public void Plugin_InvalidOperationException_is_wrapped_like_any_other_exception()
    {
        var plugin = new TestPlugin("broken") { Discover = (_, _) => throw new InvalidOperationException("inner") };

        var ex = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddAutoServicesWithPlugin(plugin, null, NoAttributedTypes));

        Assert.Equal("Plugin 'broken' encountered an error during discovery: inner", ex.Message);
        Assert.Equal("inner", Assert.IsType<InvalidOperationException>(ex.InnerException).Message);
    }

    [Fact]
    public void Plugin_validation_exception_is_wrapped()
    {
        var plugin = new TestPlugin("p") { Validate = (_, _) => throw new ArgumentException("bad input") };

        var ex = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddAutoServicesWithPlugin(plugin, null, NoAttributedTypes));

        Assert.IsType<ArgumentException>(ex.InnerException);
    }

    [Fact]
    public void Discovered_services_are_enumerated_once()
    {
        var enumerations = 0;

        IEnumerable<ServiceRegistrationInfo> Lazy()
        {
            enumerations++;
            yield return TestPlugin.Info<IPluginService, PluginServiceA>();
        }

        var logs = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(logs);

        services.AddAutoServicesWithPlugin(new TestPlugin("p") { Discover = (_, _) => Lazy() }, null, NoAttributedTypes);

        Assert.Equal(1, enumerations);
        Assert.Single(services.For<IPluginService>());
    }

    [Fact]
    public void Plugins_with_equal_priority_run_in_name_order()
    {
        var order = new List<string>();
        TestPlugin Plugin(string name) => new(name, 5) { Discover = (_, _) => { order.Add(name); return []; } };

        new ServiceCollection().AddAutoServicesWithPlugins([Plugin("charlie"), Plugin("alpha"), Plugin("bravo")], null, NoAttributedTypes);

        Assert.Equal(["alpha", "bravo", "charlie"], order);
    }

    public sealed class PluginDecorator(IPluginService inner) : IPluginService
    {
        public IPluginService Inner => inner;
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

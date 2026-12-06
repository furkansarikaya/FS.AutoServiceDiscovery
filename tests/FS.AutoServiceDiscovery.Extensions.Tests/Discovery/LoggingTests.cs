using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Tests.Plugins;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary>
/// Where discovery logs go: <c>AutoServiceOptions.LoggerFactory</c>, else an <see cref="ILoggerFactory"/> instance
/// registered in the collection, else nowhere. <c>EnableLogging = false</c> silences all of it.
/// </summary>
public sealed class LoggingTests
{
    private const string Completed = "Service discovery completed";

    [Fact]
    public void Options_logger_factory_receives_the_discovery_log()
    {
        var logs = new CapturingLoggerFactory();

        new ServiceCollection().AddAutoServices(o => o.LoggerFactory = logs, Fixture.Basic);

        var entry = Assert.Single(logs.Entries, e => e.Message.StartsWith(Completed, StringComparison.Ordinal));
        Assert.Equal("FS.AutoServiceDiscovery", entry.Category);
    }

    [Fact]
    public void Options_logger_factory_wins_over_a_registered_instance()
    {
        var options = new CapturingLoggerFactory();
        var registered = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(registered);

        services.AddAutoServices(o => o.LoggerFactory = options, Fixture.Basic);

        Assert.NotEmpty(options.Entries);
        Assert.Empty(registered.Entries);
    }

    [Fact]
    public void Registered_logger_factory_instance_is_the_fallback()
    {
        var registered = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(registered);

        services.AddAutoServices(Fixture.Basic);

        Assert.Contains(registered.Entries, e => e.Message.StartsWith(Completed, StringComparison.Ordinal));
    }

    [Fact]
    public void Logger_factory_registered_by_type_is_not_built()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var loggingDescriptors = services.ToArray();

        services.AddAutoServices(Fixture.Basic);

        Assert.Equal(loggingDescriptors, services.Take(loggingDescriptors.Length));
        Assert.Single(services.For<Fixtures.Basic.ISingletonClock>());
    }

    [Fact]
    public void EnableLogging_false_silences_the_options_logger_factory()
    {
        var logs = new CapturingLoggerFactory();
        var plugin = new TestPlugin("p");

        new ServiceCollection().AddAutoServicesWithPlugin(plugin, o =>
        {
            o.LoggerFactory = logs;
            o.EnableLogging = false;
            o.EnableScopeValidation = true;
        }, Fixture.Basic, Fixture.Scopes);

        Assert.Empty(logs.Entries);
    }

    [Fact]
    public void Plugin_and_scope_messages_use_the_options_logger_factory()
    {
        var logs = new CapturingLoggerFactory();

        new ServiceCollection().AddAutoServicesWithPlugin(new TestPlugin("p"), o =>
        {
            o.LoggerFactory = logs;
            o.EnableScopeValidation = true;
        }, Fixture.Scopes);

        Assert.Contains(logs.Entries, e => e.Category == "FS.AutoServiceDiscovery.Plugins");
        Assert.Contains(logs.MessagesAt(LogLevel.Error), m => m.StartsWith("Scope Violation:", StringComparison.Ordinal));
    }

    [Fact]
    public void Fluent_WithLoggerFactory_sets_the_logger_factory()
    {
        var logs = new CapturingLoggerFactory();

        new ServiceCollection().ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithLoggerFactory(logs).Apply();

        Assert.Contains(logs.Entries, e => e.Message.StartsWith(Completed, StringComparison.Ordinal));
    }

    [Fact]
    public void Fluent_WithLogging_false_silences_WithLoggerFactory()
    {
        var logs = new CapturingLoggerFactory();

        new ServiceCollection().ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithLoggerFactory(logs).WithLogging(false).Apply();

        Assert.Empty(logs.Entries);
    }

    [Fact]
    public void Fluent_WithLoggerFactory_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().ConfigureAutoServices().WithLoggerFactory(null!));
    }

    [Fact]
    public void Messages_carry_stable_event_ids()
    {
        var logs = new CapturingLoggerFactory();

        new ServiceCollection().AddAutoServices(o => { o.LoggerFactory = logs; o.EnableScopeValidation = true; }, Fixture.Scopes);

        Assert.Equal(101, Assert.Single(logs.Entries, e => e.Message.StartsWith(Completed, StringComparison.Ordinal)).EventId);
        Assert.All(logs.Entries.Where(e => e.Message.StartsWith("Scope Violation:", StringComparison.Ordinal)), e => Assert.Equal(501, e.EventId));
        Assert.All(logs.Entries.Where(e => e.Message.StartsWith("Registered:", StringComparison.Ordinal)), e => Assert.Equal(300, e.EventId));
        Assert.All(logs.Entries, e => Assert.InRange(e.EventId, 100, 699));
    }
}

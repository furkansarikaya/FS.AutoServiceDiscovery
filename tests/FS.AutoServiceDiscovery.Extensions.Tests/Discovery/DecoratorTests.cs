using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Decorators;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary>[DecoratorService] types.</summary>
public sealed class DecoratorTests
{
    [Theory, BothPaths]
    public void Decorators_wrap_the_service_in_ascending_order(DiscoveryPath path)
    {
        using var provider = Discover.Scan(path, Fixture.Decorators).BuildStrict();
        using var scope = provider.CreateScope();

        var sender = scope.ServiceProvider.GetRequiredService<IMessageSender>();

        Assert.Equal("retry(log(hi))", sender.Send("hi"));
        var outer = Assert.IsType<RetryingMessageSender>(sender);
        var middle = Assert.IsType<LoggingMessageSender>(outer.Inner);
        Assert.IsType<MessageSender>(middle.Inner);
    }

    [Theory, BothPaths]
    public void Decorated_service_keeps_a_single_registration_with_the_original_lifetime(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Decorators);

        var descriptor = Assert.Single(services.For<IMessageSender>());
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
        Assert.NotNull(descriptor.ImplementationFactory);

        using var provider = services.BuildStrict();
        using var scope1 = provider.CreateScope();
        using var scope2 = provider.CreateScope();
        Assert.Same(scope1.ServiceProvider.GetRequiredService<IMessageSender>(), scope1.ServiceProvider.GetRequiredService<IMessageSender>());
        Assert.NotSame(scope1.ServiceProvider.GetRequiredService<IMessageSender>(), scope2.ServiceProvider.GetRequiredService<IMessageSender>());
    }

    [Theory, BothPaths]
    public void Decorator_types_are_not_registered_as_services_themselves(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Decorators);

        Assert.Empty(services.For<RetryingMessageSender>());
        Assert.Empty(services.For<LoggingMessageSender>());
        Assert.Empty(services.For<NotAGreeterDecorator>());
    }

    [Theory, BothPaths]
    public void Decorator_gets_its_other_dependencies_from_the_container(DiscoveryPath path)
    {
        using var provider = Discover.Scan(path, Fixture.Decorators).BuildStrict();

        var calculator = provider.GetRequiredService<IPriceCalculator>();

        Assert.IsType<DiscountingPriceCalculator>(calculator);
        Assert.Equal(75m, calculator.Calculate(100m));
    }

    [Theory]
    [InlineData(DiscoveryPath.Standard, null, "cached(query)")]
    [InlineData(DiscoveryPath.Optimized, null, "cached(query)")]
    [InlineData(DiscoveryPath.Standard, "Production", "cached(query)")]
    [InlineData(DiscoveryPath.Optimized, "production", "cached(query)")]
    [InlineData(DiscoveryPath.Standard, "Development", "query")]
    [InlineData(DiscoveryPath.Optimized, "Development", "query")]
    public void Decorator_profile_must_match_the_active_profile(DiscoveryPath path, string? profile, string expected)
    {
        using var provider = Discover.Scan(path, Fixture.Decorators, o => o.Profile = profile).BuildStrict();

        Assert.Equal(expected, provider.GetRequiredService<IQueryService>().Run());
    }

    [Theory, BothPaths]
    public void Decorator_that_does_not_implement_the_service_is_skipped_with_a_warning(DiscoveryPath path)
    {
        var logs = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(logs);

        services.AddAutoServices(path, Fixture.Decorators);

        Assert.Equal(typeof(Greeter), Assert.Single(services.For<IGreeter>()).ImplementationType);
        Assert.Contains(logs.MessagesAt(LogLevel.Warning), m => m.Contains(nameof(NotAGreeterDecorator)));
    }

    [Theory, BothPaths]
    public void Decorator_without_a_registered_service_is_skipped_with_a_warning(DiscoveryPath path)
    {
        var logs = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(logs);

        services.AddAutoServices(path, Fixture.Decorators);

        Assert.Empty(services.For<IExternalClock>());
        Assert.Contains(logs.MessagesAt(LogLevel.Warning), m => m.Contains(nameof(TracingClock)) && m.Contains(nameof(IExternalClock)));
    }

    [Theory, BothPaths]
    public void Decorator_wraps_the_non_keyed_registration_and_leaves_keyed_ones_alone(DiscoveryPath path)
    {
        var plain = new ManualClock();
        var keyed = new ManualClock();
        var services = new ServiceCollection();
        services.AddSingleton<IExternalClock>(plain);
        services.AddKeyedSingleton<IExternalClock>("utc", keyed);

        services.AddAutoServices(path, Fixture.Decorators);

        var descriptors = services.For<IExternalClock>().ToList();
        Assert.Equal(2, descriptors.Count);
        Assert.Same(keyed, Assert.Single(descriptors, d => d.IsKeyedService).KeyedImplementationInstance);
        using var provider = services.BuildStrict();
        Assert.Same(plain, Assert.IsType<TracingClock>(provider.GetRequiredService<IExternalClock>()).Inner);
        Assert.Same(keyed, provider.GetRequiredKeyedService<IExternalClock>("utc"));
    }

    [Theory, BothPaths]
    public void Decorator_with_only_a_keyed_registration_is_skipped(DiscoveryPath path)
    {
        var keyed = new ManualClock();
        var services = new ServiceCollection();
        services.AddKeyedSingleton<IExternalClock>("utc", keyed);

        services.AddAutoServices(path, Fixture.Decorators);

        var descriptor = Assert.Single(services.For<IExternalClock>());
        Assert.True(descriptor.IsKeyedService);
        Assert.Same(keyed, descriptor.KeyedImplementationInstance);
    }

    [Theory, BothPaths]
    public void Decorator_wraps_a_registration_made_before_discovery_by_instance(DiscoveryPath path)
    {
        var clock = new ManualClock();
        var services = new ServiceCollection();
        services.AddSingleton<IExternalClock>(clock);

        services.AddAutoServices(path, Fixture.Decorators);

        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services.For<IExternalClock>()).Lifetime);
        using var provider = services.BuildStrict();
        var resolved = Assert.IsType<TracingClock>(provider.GetRequiredService<IExternalClock>());
        Assert.Same(clock, resolved.Inner);
        Assert.Equal("traced(manual)", resolved.Describe());
    }

    [Theory, BothPaths]
    public void Decorator_wraps_a_registration_made_before_discovery_by_factory(DiscoveryPath path)
    {
        var services = new ServiceCollection();
        services.AddTransient<IExternalClock>(_ => new ManualClock());

        services.AddAutoServices(path, Fixture.Decorators);

        Assert.Equal(ServiceLifetime.Transient, Assert.Single(services.For<IExternalClock>()).Lifetime);
        using var provider = services.BuildStrict();
        var resolved = Assert.IsType<TracingClock>(provider.GetRequiredService<IExternalClock>());
        Assert.IsType<ManualClock>(resolved.Inner);
    }

    [Theory, BothPaths]
    public void Decorator_wraps_a_registration_made_before_discovery_by_type(DiscoveryPath path)
    {
        var services = new ServiceCollection();
        services.AddScoped<IExternalClock, ManualClock>();

        services.AddAutoServices(path, Fixture.Decorators);

        using var provider = services.BuildStrict();
        using var scope = provider.CreateScope();
        var resolved = Assert.IsType<TracingClock>(scope.ServiceProvider.GetRequiredService<IExternalClock>());
        Assert.IsType<ManualClock>(resolved.Inner);
    }

    [Theory, BothPaths]
    public void Type_filters_apply_to_decorators(DiscoveryPath path)
    {
        using var provider = Discover.Scan(path, Fixture.Decorators, o => o.TypeExcludeFilters.Add(t => t == typeof(RetryingMessageSender)))
            .BuildStrict();
        using var scope = provider.CreateScope();

        Assert.Equal("log(hi)", scope.ServiceProvider.GetRequiredService<IMessageSender>().Send("hi"));
    }

    private sealed class ManualClock : IExternalClock
    {
        public string Describe() => "manual";
    }
}

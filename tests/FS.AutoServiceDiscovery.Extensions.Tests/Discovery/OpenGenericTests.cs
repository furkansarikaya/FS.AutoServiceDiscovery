using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Generics;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary>[OpenGenericRegistration] types.</summary>
public sealed class OpenGenericTests
{
    [Theory, BothPaths]
    public void Registers_against_the_open_interface_named_after_the_class(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Generics);

        var descriptor = Assert.Single(services.For(typeof(IRepository<>)));
        Assert.Equal(typeof(Repository<>), descriptor.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);

        using var provider = services.BuildStrict();
        using var scope = provider.CreateScope();
        Assert.IsType<Repository<Customer>>(scope.ServiceProvider.GetRequiredService<IRepository<Customer>>());
        Assert.IsType<Repository<Order>>(scope.ServiceProvider.GetRequiredService<IRepository<Order>>());
    }

    [Theory, BothPaths]
    public void Explicit_open_service_type_wins(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Generics);

        var descriptor = Assert.Single(services.For(typeof(IReadStore<>)));
        Assert.Equal(typeof(InMemoryStore<>), descriptor.ImplementationType);
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        Assert.Empty(services.For(typeof(IWriteStore<>)));
    }

    [Theory, BothPaths]
    public void Single_generic_interface_is_used_when_the_name_does_not_match(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Generics);

        Assert.Equal(typeof(DataAnnotationsChecker<>), Assert.Single(services.For(typeof(IValidator<>))).ImplementationType);
    }

    [Theory, BothPaths]
    public void Supports_several_type_parameters(DiscoveryPath path)
    {
        using var provider = Discover.Scan(path, Fixture.Generics).BuildStrict();

        Assert.IsType<Mapper<Customer, Order>>(provider.GetRequiredService<IMapper<Customer, Order>>());
    }

    [Theory, BothPaths]
    public void Skips_the_type_when_no_service_type_can_be_determined(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Generics);

        Assert.False(services.RegistersImplementation(typeof(UnresolvableHandler<>)));
        Assert.Empty(services.For(typeof(IHandlerA<>)));
        Assert.Empty(services.For(typeof(IHandlerB<>)));
    }

    [Theory, BothPaths]
    public void Open_generic_without_the_attribute_and_non_generic_with_it_are_ignored(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Generics);

        Assert.False(services.RegistersImplementation(typeof(UnattributedRepository<>)));
        Assert.False(services.RegistersImplementation(typeof(NotGeneric)));
        Assert.Empty(services.For<INotGeneric>());
    }

    [Theory, BothPaths]
    public void UseTryAdd_keeps_an_existing_open_generic_registration(DiscoveryPath path)
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IEventBus<>), typeof(ManualEventBus<>));

        services.AddAutoServices(path, Fixture.Generics);

        Assert.Equal(typeof(ManualEventBus<>), Assert.Single(services.For(typeof(IEventBus<>))).ImplementationType);
    }

    [Theory, BothPaths]
    public void UseTryAdd_registers_when_nothing_is_registered(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Generics);

        Assert.Equal(typeof(EventBus<>), Assert.Single(services.For(typeof(IEventBus<>))).ImplementationType);
    }

    [Theory]
    [InlineData(DiscoveryPath.Standard, null, true)]
    [InlineData(DiscoveryPath.Optimized, null, true)]
    [InlineData(DiscoveryPath.Standard, "production", true)]
    [InlineData(DiscoveryPath.Optimized, "production", true)]
    [InlineData(DiscoveryPath.Standard, "Development", false)]
    [InlineData(DiscoveryPath.Optimized, "Development", false)]
    public void Profile_applies_to_open_generics(DiscoveryPath path, string? profile, bool registered)
    {
        var services = Discover.Scan(path, Fixture.Generics, o => o.Profile = profile);

        Assert.Equal(registered ? 1 : 0, services.For(typeof(IAuditedRepository<>)).Count);
        Assert.Single(services.For(typeof(IRepository<>)));
    }

    [Theory, BothPaths]
    public void Type_filters_apply_to_open_generics(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Generics, o => o.TypeExcludeFilters.Add(t => t == typeof(Repository<>)));

        Assert.Empty(services.For(typeof(IRepository<>)));
        Assert.Single(services.For(typeof(IReadStore<>)));
    }

    private sealed class ManualEventBus<T> : IEventBus<T>;
}

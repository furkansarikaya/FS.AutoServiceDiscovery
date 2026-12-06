using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary>Lifetimes and how the service type of a [ServiceRegistration] type is chosen.</summary>
public sealed class ServiceResolutionTests
{
    [Theory, BothPaths]
    public void Registers_each_lifetime_from_the_attribute(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services.For<ISingletonClock>()).Lifetime);
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services.For<IScopedUnitOfWork>()).Lifetime);
        Assert.Equal(ServiceLifetime.Transient, Assert.Single(services.For<ITransientIdGenerator>()).Lifetime);
    }

    [Theory, BothPaths]
    public void Resolved_instances_follow_the_lifetime(DiscoveryPath path)
    {
        using var provider = Discover.Scan(path, Fixture.Basic).BuildStrict();
        using var scope1 = provider.CreateScope();
        using var scope2 = provider.CreateScope();

        Assert.Same(scope1.ServiceProvider.GetRequiredService<ISingletonClock>(),
            scope2.ServiceProvider.GetRequiredService<ISingletonClock>());

        Assert.Same(scope1.ServiceProvider.GetRequiredService<IScopedUnitOfWork>(),
            scope1.ServiceProvider.GetRequiredService<IScopedUnitOfWork>());
        Assert.NotSame(scope1.ServiceProvider.GetRequiredService<IScopedUnitOfWork>(),
            scope2.ServiceProvider.GetRequiredService<IScopedUnitOfWork>());

        Assert.NotSame(scope1.ServiceProvider.GetRequiredService<ITransientIdGenerator>(),
            scope1.ServiceProvider.GetRequiredService<ITransientIdGenerator>());
    }

    [Theory, BothPaths]
    public void Explicit_service_type_wins(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(ExplicitSink), Assert.Single(services.For<IExportSink>()).ImplementationType);
        Assert.Empty(services.For<IAuditSink>());
        Assert.Empty(services.For<ExplicitSink>());
    }

    [Theory, BothPaths]
    public void Interface_named_after_the_class_wins_over_other_interfaces(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(ConventionService), Assert.Single(services.For<IConventionService>()).ImplementationType);
        Assert.Empty(services.For<ISecondaryContract>());
    }

    [Theory, BothPaths]
    public void Single_interface_is_used_when_no_interface_matches_the_class_name(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(SingleInterfaceService), Assert.Single(services.For<IOnlyContract>()).ImplementationType);
    }

    [Theory, BothPaths]
    public void System_interfaces_do_not_count_when_picking_the_single_interface(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(DisposableResource), Assert.Single(services.For<IResourceOwner>()).ImplementationType);
        Assert.Empty(services.For<IDisposable>());
    }

    [Theory, BothPaths]
    public void Class_without_interfaces_is_registered_as_itself(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(SelfRegisteredService), Assert.Single(services.For<SelfRegisteredService>()).ImplementationType);
    }

    [Theory, BothPaths]
    public void Class_with_several_unrelated_interfaces_is_registered_as_itself(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(AmbiguousService), Assert.Single(services.For<AmbiguousService>()).ImplementationType);
        Assert.Empty(services.For<IFirstAmbiguous>());
        Assert.Empty(services.For<ISecondAmbiguous>());
    }

    [Theory, BothPaths]
    public void Types_without_the_attribute_and_abstract_types_are_not_registered(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.False(services.RegistersImplementation(typeof(PlainHelper)));
        Assert.False(services.RegistersImplementation(typeof(AbstractBaseService)));
        Assert.Empty(services.For<IPlainHelper>());
        Assert.Empty(services.For<IAbstractBase>());
    }

    [Theory, BothPaths]
    public void Service_types_registers_the_class_once_per_listed_type(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        var reader = Assert.Single(services.For<IDocumentReader>());
        var writer = Assert.Single(services.For<IDocumentWriter>());
        Assert.Equal(typeof(DocumentStore), reader.ImplementationType);
        Assert.Equal(typeof(DocumentStore), writer.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, reader.Lifetime);
        Assert.Equal(ServiceLifetime.Scoped, writer.Lifetime);
        Assert.Empty(services.For<DocumentStore>());

        using var provider = services.BuildStrict();
        using var scope = provider.CreateScope();
        Assert.IsType<DocumentStore>(scope.ServiceProvider.GetRequiredService<IDocumentReader>());
        Assert.IsType<DocumentStore>(scope.ServiceProvider.GetRequiredService<IDocumentWriter>());
    }

    [Theory, BothPaths]
    public void Scanning_returns_the_same_collection_and_appends_to_existing_registrations(DiscoveryPath path)
    {
        IServiceCollection services = new ServiceCollection();
        var existing = ServiceDescriptor.Singleton(typeof(string), "existing");
        services.Add(existing);

        var returned = services.AddAutoServices(path, Fixture.Basic);

        Assert.Same(services, returned);
        Assert.Same(existing, services[0]);
        Assert.True(services.Count > 1);
    }

    [Theory, BothPaths]
    public void Scanning_the_same_assembly_twice_registers_everything_twice(DiscoveryPath path)
    {
        var services = new ServiceCollection();
        services.AddAutoServices(path, Fixture.Basic);
        services.AddAutoServices(path, Fixture.Basic);

        Assert.Equal(2, services.For<ISingletonClock>().Count);
        Assert.Equal(2, services.For<IScopedUnitOfWork>().Count);
    }

    [Fact]
    public void Assemblies_only_overload_uses_default_options()
    {
        var services = new ServiceCollection();

        var returned = services.AddAutoServices(Fixture.Basic, Fixture.Generics);

        Assert.Same(services, returned);
        Assert.Single(services.For<ISingletonClock>());
        Assert.Single(services.For(typeof(Fixtures.Generics.IRepository<>)));
        Assert.Equal(2, services.For<IEmailSender>().Count);
        Assert.Single(services.For<IExternalApiClient>());
    }

    [Fact]
    public void Both_paths_register_the_same_descriptors_for_the_basic_fixture()
    {
        static string[] Describe(IServiceCollection services) => services
            .Select(d => $"{d.ServiceType.FullName}|{d.ServiceKey}|{(d.IsKeyedService ? d.KeyedImplementationType : d.ImplementationType)?.FullName}|{d.Lifetime}")
            .ToArray();

        var standard = Describe(Discover.Scan(DiscoveryPath.Standard, Fixture.Basic));
        var optimized = Describe(Discover.Scan(DiscoveryPath.Optimized, Fixture.Basic));

        Assert.Equal(standard, optimized);
    }
}

using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Unification;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Decorators;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Generics;
using Microsoft.Extensions.Logging;
using Systems.Contracts;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary>
/// Rules the two former discovery implementations disagreed on. Each scenario runs with and without the scan cache,
/// so both pin the one behavior of the unified pipeline.
/// </summary>
public sealed class UnificationTests
{
    // ── Attribute inheritance ──

    [Theory, BothPaths]
    public void Registration_attribute_is_not_inherited_by_subclasses(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(BaseNotifier), Assert.Single(services.For<IBaseNotifier>()).ImplementationType);
        Assert.False(services.RegistersImplementation(typeof(InheritedNotifier)));
    }

    [Theory, BothPaths]
    public void Subclass_with_its_own_attribute_is_registered_with_its_own_settings(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        var descriptor = Assert.Single(services.For<IDerivedNotifier>());
        Assert.Equal(typeof(DerivedNotifier), descriptor.ImplementationType);
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
    }

    // ── Nested types ──

    [Theory, BothPaths]
    public void Non_public_nested_types_are_registered(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        var descriptor = Assert.Single(services.For<NestedHost.INestedWorker>());
        Assert.Equal("PrivateWorker", descriptor.ImplementationType!.Name);
        Assert.True(descriptor.ImplementationType.IsNestedPrivate);

        using var provider = services.BuildStrict();
        using var scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<NestedHost.INestedWorker>());
    }

    // ── Interface filter ──

    [Theory, BothPaths]
    public void Interface_without_a_namespace_is_a_user_interface(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(GlobalContractService), Assert.Single(services.For<IGlobalContract>()).ImplementationType);
        Assert.Empty(services.For<GlobalContractService>());
    }

    [Theory, BothPaths]
    public void Namespace_that_only_starts_with_System_is_a_user_namespace(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(SystemsContractService), Assert.Single(services.For<ISystemsContract>()).ImplementationType);
    }

    [Theory, BothPaths]
    public void Microsoft_interfaces_do_not_count_when_picking_the_single_interface(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(FrameworkAwareService), Assert.Single(services.For<IOwnContract>()).ImplementationType);
        Assert.Empty(services.For<IServiceProviderIsService>());
    }

    [Theory, BothPaths]
    public void Interface_named_after_the_class_is_looked_up_among_user_interfaces_only(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(Disposable), Assert.Single(services.For<IResourceHandle>()).ImplementationType);
        Assert.Empty(services.For<IDisposable>());
    }

    // ── Open generics ──

    [Theory, BothPaths]
    public void UseTryAddByDefault_applies_to_open_generics(DiscoveryPath path)
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(ManualRepository<>));

        services.AddAutoServices(path, Fixture.Generics, o => o.UseTryAddByDefault = true);

        Assert.Equal(typeof(ManualRepository<>), Assert.Single(services.For(typeof(IRepository<>))).ImplementationType);
    }

    [Theory]
    [InlineData(DiscoveryPath.Standard, null, false)]
    [InlineData(DiscoveryPath.Optimized, null, false)]
    [InlineData(DiscoveryPath.Standard, "on", true)]
    [InlineData(DiscoveryPath.Optimized, "on", true)]
    [InlineData(DiscoveryPath.Standard, "off", false)]
    [InlineData(DiscoveryPath.Optimized, "off", false)]
    public void Conditions_apply_to_open_generics(DiscoveryPath path, string? value, bool registered)
    {
        var services = Discover.Scan(path, Fixture.Generics, o => o.Configuration = TestConfiguration.From(("Features:Store", value)));

        Assert.Equal(registered ? 1 : 0, services.For(typeof(IFeatureStore<>)).Count);
    }

    [Theory, BothPaths]
    public void Service_registration_on_a_generic_type_definition_is_skipped_with_a_warning(DiscoveryPath path)
    {
        var logs = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(logs);

        services.AddAutoServices(path, Fixture.Generics);

        Assert.False(services.RegistersImplementation(typeof(Misattributed<>)));
        Assert.DoesNotContain(services, d => d.ServiceType.IsGenericType && d.ServiceType.GetGenericTypeDefinition() == typeof(IMisattributed<>));
        Assert.Contains(logs.MessagesAt(LogLevel.Warning), m => m.Contains("Misattributed") && m.Contains("OpenGenericRegistration"));
    }

    // ── Decorators ──

    [Theory]
    [InlineData(DiscoveryPath.Standard, null, "news")]
    [InlineData(DiscoveryPath.Optimized, null, "news")]
    [InlineData(DiscoveryPath.Standard, "on", "NEWS")]
    [InlineData(DiscoveryPath.Optimized, "on", "NEWS")]
    public void Conditions_apply_to_decorators(DiscoveryPath path, string? value, string expected)
    {
        using var provider = Discover.Scan(path, Fixture.Decorators, o => o.Configuration = TestConfiguration.From(("Decorators:Shout", value)))
            .BuildStrict();

        Assert.Equal(expected, provider.GetRequiredService<IAnnouncer>().Announce());
    }

    private sealed class ManualRepository<T> : IRepository<T>;
}

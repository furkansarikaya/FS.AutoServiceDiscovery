using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Architecture.Conventions;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using FS.AutoServiceDiscovery.Extensions.Tests.Plugins;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Fluent;

/// <summary>Fluent options that change what is registered: naming conventions, plugins, default lifetime.</summary>
public sealed class FluentOptionTests
{
    [Fact]
    public void Without_a_naming_convention_an_ambiguous_class_registers_as_itself()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic).Apply();

        Assert.Single(services.For<AmbiguousService>());
        Assert.Empty(services.For<IFirstAmbiguous>());
    }

    [Fact]
    public void Naming_convention_instance_resolves_the_service_type()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithNamingConvention(new FirstInterfaceConvention()).Apply();

        Assert.Equal(typeof(AmbiguousService), Assert.Single(services.For<IFirstAmbiguous>()).ImplementationType);
        Assert.Empty(services.For<AmbiguousService>());
    }

    [Fact]
    public void Naming_convention_type_is_instantiated_and_resolves_the_service_type()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithNamingConvention<FirstInterfaceConvention>().Apply();

        Assert.Equal(typeof(AmbiguousService), Assert.Single(services.For<IFirstAmbiguous>()).ImplementationType);
    }

    [Fact]
    public void Naming_conventions_run_in_priority_order()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithNamingConvention<FirstInterfaceConvention>()
            .WithNamingConvention(new SecondInterfaceConvention())
            .Apply();

        Assert.Single(services.For<ISecondAmbiguous>());
        Assert.Empty(services.For<IFirstAmbiguous>());
    }

    [Fact]
    public void Plugin_instance_registers_its_services_next_to_attribute_services()
    {
        var services = new ServiceCollection();
        var plugin = new TestPlugin("p") { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>()] };

        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithPlugin(plugin).Apply();

        Assert.Equal(typeof(PluginServiceA), Assert.Single(services.For<IPluginService>()).ImplementationType);
        Assert.Single(services.For<ISingletonClock>());
    }

    [Fact]
    public void Plugin_type_is_instantiated_and_registers_its_services()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithPlugin<PluginDiscoveryTests.StaticPlugin>().Apply();

        Assert.Equal(typeof(PluginServiceC), Assert.Single(services.For<IPluginService>()).ImplementationType);
    }

    [Fact]
    public void Plugins_do_not_run_when_a_condition_is_not_satisfied()
    {
        var plugin = new TestPlugin("p");

        new ServiceCollection().ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithPlugin(plugin).When(_ => false).Apply();

        Assert.Empty(plugin.Calls);
    }

    public sealed class FirstInterfaceConvention : INamingConvention
    {
        public string Name => "first";

        public int Priority => 2;

        public bool CanApplyTo(Type implementationType) => implementationType == typeof(AmbiguousService);

        public Type? ResolveServiceType(Type implementationType, IEnumerable<Type> availableInterfaces) => typeof(IFirstAmbiguous);
    }

    private sealed class SecondInterfaceConvention : INamingConvention
    {
        public string Name => "second";

        public int Priority => 1;

        public bool CanApplyTo(Type implementationType) => implementationType == typeof(AmbiguousService);

        public Type? ResolveServiceType(Type implementationType, IEnumerable<Type> availableInterfaces) => typeof(ISecondAmbiguous);
    }
}

/// <summary>Attributes declared without a lifetime use <c>AutoServiceOptions.DefaultLifetime</c>.</summary>
public sealed class DefaultLifetimeTests
{
    [Fact]
    public void Default_lifetime_is_scoped()
    {
        var services = new ServiceCollection().AddAutoServices(Fixture.Generics);

        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services.For<Fixtures.Generics.IDefaultLifetimeService>()).Lifetime);
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services.For(typeof(Fixtures.Generics.IDefaultLifetimeHandler<>))).Lifetime);
    }

    [Theory]
    [InlineData(ServiceLifetime.Singleton)]
    [InlineData(ServiceLifetime.Transient)]
    public void Option_sets_the_lifetime_of_attributes_without_one(ServiceLifetime lifetime)
    {
        var services = new ServiceCollection().AddAutoServices(o => o.DefaultLifetime = lifetime, Fixture.Generics);

        Assert.Equal(lifetime, Assert.Single(services.For<Fixtures.Generics.IDefaultLifetimeService>()).Lifetime);
        Assert.Equal(lifetime, Assert.Single(services.For(typeof(Fixtures.Generics.IDefaultLifetimeHandler<>))).Lifetime);
    }

    [Fact]
    public void Fluent_WithDefaultLifetime_sets_the_default_and_keeps_explicit_lifetimes()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices().FromAssemblies(Fixture.Generics).WithDefaultLifetime(ServiceLifetime.Singleton).Apply();

        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services.For<Fixtures.Generics.IDefaultLifetimeService>()).Lifetime);
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services.For(typeof(Fixtures.Generics.IRepository<>))).Lifetime);
    }

    [Fact]
    public void Attribute_reports_whether_a_lifetime_was_declared()
    {
        Assert.Null(new Attributes.ServiceRegistrationAttribute().Lifetime);
        Assert.Equal(ServiceLifetime.Transient, new Attributes.ServiceRegistrationAttribute(ServiceLifetime.Transient).Lifetime);
        Assert.Null(new Attributes.OpenGenericRegistrationAttribute().Lifetime);
        Assert.Equal(ServiceLifetime.Singleton, new Attributes.OpenGenericRegistrationAttribute(ServiceLifetime.Singleton).Lifetime);
    }
}

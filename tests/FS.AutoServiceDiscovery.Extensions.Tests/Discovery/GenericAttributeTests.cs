using FS.AutoServiceDiscovery.Extensions.Discovery;
using FS.AutoServiceDiscovery.Extensions.Reporting;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.GenericAttributes;
using FS.AutoServiceDiscovery.Extensions.Tests.Telemetry;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary>
/// <c>[ServiceRegistration&lt;T&gt;]</c>, <c>[DecoratorService&lt;T&gt;]</c> and <c>[ConditionalService&lt;T&gt;]</c>: sugar over the
/// plain attributes, handled by the one pipeline, so both discovery paths support them.
/// </summary>
public sealed class GenericAttributeTests
{
    [Theory, BothPaths]
    public void Type_argument_is_the_service_type_and_the_lifetime_is_kept(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.GenericAttributes);

        var descriptor = Assert.Single(services.For<ISecondContract>());
        Assert.Equal(typeof(TypedSingleton), descriptor.ImplementationType);
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        Assert.Empty(services.For<IFirstContract>());
    }

    [Theory, BothPaths]
    public void Parameterless_form_uses_the_default_lifetime(DiscoveryPath path)
    {
        var scoped = Discover.Scan(path, Fixture.GenericAttributes);
        var transient = Discover.Scan(path, Fixture.GenericAttributes, o => o.DefaultLifetime = ServiceLifetime.Transient);

        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(scoped.For<IDefaultLifetimeContract>()).Lifetime);
        Assert.Equal(ServiceLifetime.Transient, Assert.Single(transient.For<IDefaultLifetimeContract>()).Lifetime);
    }

    [Theory, BothPaths]
    public void Inherited_properties_work(DiscoveryPath path)
    {
        var blue = Discover.Scan(path, Fixture.GenericAttributes, o => o.Profile = "Blue");
        var red = Discover.Scan(path, Fixture.GenericAttributes, o => o.Profile = "Red");
        var test = Discover.Scan(path, Fixture.GenericAttributes, o => o.IsTestEnvironment = true);
        var plain = Discover.Scan(path, Fixture.GenericAttributes);

        Assert.Single(blue.For<IOrderedContract>());
        Assert.Empty(red.For<IOrderedContract>());
        Assert.Empty(test.For<ITestOnlyContract>());
        Assert.Single(plain.For<ITestOnlyContract>());
    }

    [Theory, BothPaths]
    public void Keyed_registrations_work(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.GenericAttributes);

        Assert.Equal(["primary", "secondary"], services.For<IKeyedContract>().Select(d => (string)d.ServiceKey!).Order());
        using var provider = services.BuildStrict();
        using var scope = provider.CreateScope();
        Assert.IsType<PrimaryKeyed>(scope.ServiceProvider.GetRequiredKeyedService<IKeyedContract>("primary"));
        Assert.IsType<SecondaryKeyed>(scope.ServiceProvider.GetRequiredKeyedService<IKeyedContract>("secondary"));
    }

    [Theory, BothPaths]
    public void TryAdd_and_order_work(DiscoveryPath path)
    {
        var services = new ServiceCollection();
        services.AddScoped<IOrderedContract, PropertiesService>();

        services.AddAutoServices(path, Fixture.GenericAttributes);

        Assert.Single(services.For<IOrderedContract>());
    }

    [Theory, BothPaths]
    public void ServiceTypes_wins_over_the_type_argument(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.GenericAttributes);

        Assert.Single(services.For<IMultiA>());
        Assert.Single(services.For<IMultiB>());
        using var provider = services.BuildStrict();
        Assert.Same(provider.GetRequiredService<IMultiA>(), provider.GetRequiredService<IMultiB>());
    }

    [Theory, BothPaths]
    public void A_base_class_works_as_the_service_type(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.GenericAttributes);

        Assert.Equal(typeof(DerivedContract), Assert.Single(services.For<ContractBase>()).ImplementationType);
    }

    [Theory, BothPaths]
    public void Everything_registered_resolves(DiscoveryPath path)
    {
        using var provider = Discover.Scan(path, Fixture.GenericAttributes).BuildStrict();
        using var scope = provider.CreateScope();

        Assert.IsType<TypedSingleton>(scope.ServiceProvider.GetRequiredService<ISecondContract>());
        Assert.IsType<DefaultLifetimeService>(scope.ServiceProvider.GetRequiredService<IDefaultLifetimeContract>());
        Assert.IsType<DerivedContract>(scope.ServiceProvider.GetRequiredService<ContractBase>());
    }

    [Theory, BothPaths]
    public void A_class_that_does_not_implement_its_explicit_service_type_is_skipped(DiscoveryPath path)
    {
        var logs = new CapturingLoggerFactory();
        var services = Discover.Scan(path, Fixture.GenericAttributes, o => o.LoggerFactory = logs);

        Assert.False(services.RegistersImplementation(typeof(NotImplementingTypeArgument)));
        Assert.False(services.RegistersImplementation(typeof(NotImplementingExplicit)));
        Assert.False(services.RegistersImplementation(typeof(PartlyListed)));
        Assert.Empty(services.For<IListedA>());
        Assert.Contains(logs.Entries, e => e.EventId == 107 && e.Level == LogLevel.Warning && e.Message.Contains(nameof(NotImplementingTypeArgument)));
    }

    [Theory, BothPaths]
    public void A_class_with_both_attribute_forms_is_skipped_with_a_warning(DiscoveryPath path)
    {
        var logs = new CapturingLoggerFactory();
        var services = Discover.Scan(path, Fixture.GenericAttributes, o => o.LoggerFactory = logs);

        Assert.False(services.RegistersImplementation(typeof(BothForms)));
        Assert.False(services.RegistersImplementation(typeof(BothDecoratorForms)));
        Assert.Equal(2, logs.Entries.Count(e => e.EventId == 106 && e.Level == LogLevel.Warning));
    }

    [Fact]
    public void Skips_are_counted_with_their_reasons()
    {
        using var capture = new TelemetryCapture();

        new ServiceCollection().AddAutoServices(o => o.MeterFactory = capture.Meters, Fixture.GenericAttributes);

        var reasons = capture.MeasurementsOf("fs.auto_service_discovery.services.skipped")
            .GroupBy(m => (string)m.Tags["fs.auto_service_discovery.skip.reason"]!)
            .ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(3, reasons["invalid_service_type"]); // NotImplementingTypeArgument, NotImplementingExplicit, PartlyListed
        Assert.Equal(2, reasons["ambiguous_attribute"]);
        Assert.Equal(1, reasons["invalid_decorator"]);
        Assert.Equal(2, reasons["condition_failed"]); // GatedByOneOfTwo, MixedConditions
        Assert.False(reasons.ContainsKey("profile_mismatch"));
    }

    [Theory, BothPaths]
    public void Generic_decorators_wrap_the_service(DiscoveryPath path)
    {
        using var provider = Discover.Scan(path, Fixture.GenericAttributes).BuildStrict();
        using var scope = provider.CreateScope();

        Assert.Equal("HELLO!", scope.ServiceProvider.GetRequiredService<IGreeter>().Greet());
    }

    [Theory, BothPaths]
    public void Generic_decorator_profile_and_invalid_decorators(DiscoveryPath path)
    {
        using var provider = Discover.Scan(path, Fixture.GenericAttributes, o => o.Profile = "Other").BuildStrict();
        using var scope = provider.CreateScope();

        // ProfiledGreeter (Profile = "Never") is not applied, the invalid decorator never is.
        Assert.Equal("HELLO", scope.ServiceProvider.GetRequiredService<IGreeter>().Greet());
    }

    [Theory, BothPaths]
    public void Generic_conditions_gate_the_registration(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.GenericAttributes);

        Assert.Single(services.For<IGatedContract>());
        Assert.Empty(services.For<IBlockedContract>());
        Assert.False(services.RegistersImplementation(typeof(MixedConditions)));
    }

    [Fact]
    public void Service_type_of_the_generic_form_is_fixed()
    {
        var attribute = new ServiceRegistrationAttribute<IFirstContract>();

        Assert.Equal(typeof(IFirstContract), ((ServiceRegistrationAttribute)attribute).ServiceType);
#pragma warning disable CS0619 // The property is an error to use on the generic form; this test pins that.
        Assert.Throws<InvalidOperationException>(() => attribute.ServiceType = typeof(ISecondContract));
        Assert.Equal(typeof(IFirstContract), attribute.ServiceType);
#pragma warning restore CS0619
        var property = typeof(ServiceRegistrationAttribute<>).GetProperty(nameof(ServiceRegistrationAttribute.ServiceType))!;
        Assert.True(((ObsoleteAttribute)Attribute.GetCustomAttribute(property, typeof(ObsoleteAttribute))!).IsError);
    }

    [Fact]
    public void Generic_forms_derive_from_the_plain_attributes_with_matching_usage()
    {
        foreach (var (generic, plain) in new[]
                 {
                     (typeof(ServiceRegistrationAttribute<>), typeof(ServiceRegistrationAttribute)),
                     (typeof(DecoratorServiceAttribute<>), typeof(DecoratorServiceAttribute)),
                     (typeof(ConditionalServiceAttribute<>), typeof(ConditionalServiceAttribute))
                 })
        {
            Assert.Equal(plain, generic.BaseType);
            var genericUsage = (AttributeUsageAttribute)Attribute.GetCustomAttribute(generic, typeof(AttributeUsageAttribute))!;
            var plainUsage = (AttributeUsageAttribute)Attribute.GetCustomAttribute(plain, typeof(AttributeUsageAttribute))!;
            Assert.Equal(plainUsage.AllowMultiple, genericUsage.AllowMultiple);
            Assert.Equal(plainUsage.Inherited, genericUsage.Inherited);
            Assert.Equal(plainUsage.ValidOn, genericUsage.ValidOn);
        }
    }

    [Fact]
    public void Metadata_exposes_the_generic_forms_through_the_plain_properties()
    {
        var registration = TypeMetadata.For(typeof(TypedSingleton));
        var decorator = TypeMetadata.For(typeof(ShoutingGreeter));
        var condition = TypeMetadata.For(typeof(GatedOpen));

        Assert.False(registration.IsAmbiguous);
        Assert.Equal(typeof(ISecondContract), registration.Registration!.ServiceType);
        Assert.Equal(typeof(IGreeter), decorator.Decorator!.DecoratedServiceType);
        Assert.Equal(typeof(AlwaysTrue), Assert.Single(condition.Conditions).ConditionType);
        Assert.True(TypeMetadata.For(typeof(BothForms)).IsAmbiguous);
        Assert.True(TypeMetadata.For(typeof(BothDecoratorForms)).IsAmbiguous);
    }

    [Fact]
    public void Skip_reason_tags_are_distinct_and_every_member_has_one()
    {
        var tags = Enum.GetValues<DiscoverySkipReason>().Select(r => r.ToTag()).ToArray();

        Assert.Equal(tags.Length, tags.Distinct().Count());
        Assert.All(tags, tag => Assert.Matches("^[a-z_]+$", tag));
        Assert.Throws<ArgumentOutOfRangeException>(() => ((DiscoverySkipReason)999).ToTag());
    }
}

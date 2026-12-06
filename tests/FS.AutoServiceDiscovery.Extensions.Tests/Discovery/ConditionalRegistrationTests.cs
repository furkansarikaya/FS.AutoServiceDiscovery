using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Conditional;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary>[ConditionalService(key, value)] on [ServiceRegistration] types.</summary>
public sealed class ConditionalRegistrationTests
{
    [Theory]
    [InlineData(DiscoveryPath.Standard, "Redis", typeof(RedisCacheProvider))]
    [InlineData(DiscoveryPath.Optimized, "Redis", typeof(RedisCacheProvider))]
    [InlineData(DiscoveryPath.Standard, "memory", typeof(MemoryCacheProvider))]
    [InlineData(DiscoveryPath.Optimized, "MEMORY", typeof(MemoryCacheProvider))]
    public void Registers_only_the_service_whose_condition_matches_case_insensitively(DiscoveryPath path, string value, Type expected)
    {
        var configuration = TestConfiguration.From(("Cache:Provider", value));

        var services = Discover.Scan(path, Fixture.Conditional, o => o.Configuration = configuration);

        Assert.Equal(expected, Assert.Single(services.For<ICacheProvider>()).ImplementationType);
    }

    [Theory, BothPaths]
    public void Skips_the_service_when_the_value_differs(DiscoveryPath path)
    {
        var configuration = TestConfiguration.From(("Cache:Provider", "Sql"));

        var services = Discover.Scan(path, Fixture.Conditional, o => o.Configuration = configuration);

        Assert.Empty(services.For<ICacheProvider>());
    }

    [Theory, BothPaths]
    public void Skips_the_service_when_the_key_is_missing(DiscoveryPath path)
    {
        var configuration = TestConfiguration.From(("Unrelated", "x"));

        var services = Discover.Scan(path, Fixture.Conditional, o => o.Configuration = configuration);

        Assert.Empty(services.For<ICacheProvider>());
        Assert.Empty(services.For<IPremiumFeature>());
    }

    [Theory, BothPaths]
    public void Skips_conditional_services_when_no_configuration_is_given(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Conditional);

        Assert.Empty(services.For<ICacheProvider>());
        Assert.Empty(services.For<IPremiumFeature>());
        Assert.Single(services.For<IAlwaysOn>());
    }

    [Theory]
    [InlineData(DiscoveryPath.Standard, "true", "true", true)]
    [InlineData(DiscoveryPath.Optimized, "true", "true", true)]
    [InlineData(DiscoveryPath.Standard, "true", "false", false)]
    [InlineData(DiscoveryPath.Optimized, "true", "false", false)]
    [InlineData(DiscoveryPath.Standard, "false", "true", false)]
    [InlineData(DiscoveryPath.Optimized, "false", "true", false)]
    public void Every_condition_must_hold(DiscoveryPath path, string premium, string billing, bool registered)
    {
        var configuration = TestConfiguration.From(("Features:Premium", premium), ("Billing:Enabled", billing));

        var services = Discover.Scan(path, Fixture.Conditional, o => o.Configuration = configuration);

        Assert.Equal(registered ? 1 : 0, services.For<IPremiumFeature>().Count);
    }

    [Theory, BothPaths]
    public void Services_without_conditions_are_always_registered(DiscoveryPath path)
    {
        var configuration = TestConfiguration.From(("Cache:Provider", "Redis"));

        var services = Discover.Scan(path, Fixture.Conditional, o => o.Configuration = configuration);

        Assert.Single(services.For<IAlwaysOn>());
    }
}

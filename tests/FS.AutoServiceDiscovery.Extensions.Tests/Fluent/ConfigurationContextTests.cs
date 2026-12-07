using System.Globalization;
using FS.AutoServiceDiscovery.Extensions.Configuration.FluentConfiguration;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Fluent;

public sealed class ConfigurationContextTests
{
    private static ConfigurationContext With(params (string Key, string? Value)[] values) =>
        new() { Configuration = TestConfiguration.From(values) };

    [Fact]
    public void GetConfigurationValue_converts_common_types_with_the_invariant_culture()
    {
        var context = With(("s", "text"), ("i", "42"), ("b", "True"), ("d", "1.5"), ("m", "2.25"), ("t", "2026-01-02T03:04:05Z"));

        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("tr-TR"); // decimal comma: parsing must not depend on it
        try
        {
            Assert.Equal("text", context.GetConfigurationValue<string>("s"));
            Assert.Equal(42, context.GetConfigurationValue<int>("i"));
            Assert.True(context.GetConfigurationValue<bool>("b"));
            Assert.Equal(1.5, context.GetConfigurationValue<double>("d"));
            Assert.Equal(2.25m, context.GetConfigurationValue<decimal>("m"));
            Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), context.GetConfigurationValue<DateTime>("t"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void GetConfigurationValue_returns_the_default_when_missing_empty_unparsable_or_unsupported()
    {
        var context = With(("empty", ""), ("bad", "not-a-number"), ("guid", "0f8fad5b-d9cb-469f-a165-70867728950e"));

        Assert.Equal(7, context.GetConfigurationValue("missing", 7));
        Assert.Equal(7, context.GetConfigurationValue("empty", 7));
        Assert.Equal(7, context.GetConfigurationValue("bad", 7));
        Assert.Equal(Guid.Empty, context.GetConfigurationValue("guid", Guid.Empty));
        Assert.Equal(0, context.GetConfigurationValue<int>("missing"));
    }

    [Fact]
    public void GetConfigurationValue_without_configuration_returns_the_default()
    {
        var context = new ConfigurationContext();

        Assert.Equal("fallback", context.GetConfigurationValue("any", "fallback"));
        Assert.False(context.HasConfigurationValue("any"));
    }

    [Fact]
    public void HasConfigurationValue_is_true_only_for_non_empty_values()
    {
        var context = With(("set", "x"), ("empty", ""));

        Assert.True(context.HasConfigurationValue("set"));
        Assert.False(context.HasConfigurationValue("empty"));
        Assert.False(context.HasConfigurationValue("missing"));
    }

    [Fact]
    public void Properties_round_trip_and_convert()
    {
        var context = new ConfigurationContext();
        context.SetProperty("count", 3);
        context.SetProperty("text", "12");
        context.SetProperty("word", "abc");
        context.SetProperty("count", 4);

        Assert.Equal(4, context.GetProperty<int>("count"));
        Assert.Equal(12, context.GetProperty<int>("text"));
        Assert.Equal(-1, context.GetProperty("word", -1));
        Assert.Equal("none", context.GetProperty("missing", "none"));
    }

    [Fact]
    public void CreateSnapshot_copies_values_and_detaches_properties()
    {
        var services = new ServiceCollection();
        var context = new ConfigurationContext
        {
            Configuration = TestConfiguration.From(),
            ServiceCollection = services,
            Environment = "Staging",
            IsTestEnvironment = true,
            ActiveProfile = "p"
        };
        context.SetProperty("a", 1);

        var snapshot = context.CreateSnapshot();
        context.SetProperty("b", 2);

        Assert.Same(context.Configuration, snapshot.Configuration);
        Assert.Same(services, snapshot.ServiceCollection);
        Assert.Equal("Staging", snapshot.Environment);
        Assert.True(snapshot.IsTestEnvironment);
        Assert.Equal("p", snapshot.ActiveProfile);
        Assert.Equal(context.CreatedAt, snapshot.CreatedAt);
        Assert.Equal(["a"], snapshot.AdditionalProperties.Keys);
    }

    [Fact]
    public void IsValid_requires_a_service_collection_or_a_configuration()
    {
        Assert.False(new ConfigurationContext().IsValid());
        Assert.True(new ConfigurationContext { ServiceCollection = new ServiceCollection() }.IsValid());
        Assert.True(new ConfigurationContext { Configuration = TestConfiguration.From() }.IsValid());
    }

    [Fact]
    public void ToString_lists_the_populated_values()
    {
        Assert.Equal("ConfigurationContext[]", new ConfigurationContext().ToString());

        IServiceCollection services = new ServiceCollection();
        services.AddSingleton("x");
        var context = new ConfigurationContext
        {
            Environment = "Staging",
            ActiveProfile = "p",
            IsTestEnvironment = true,
            Configuration = TestConfiguration.From(),
            ServiceCollection = services
        };
        context.SetProperty("a", 1);

        Assert.Equal(
            "ConfigurationContext[Environment=Staging, Profile=p, TestEnvironment=true, Configuration=Available, ServiceCollection=1 services, AdditionalProperties=1]",
            context.ToString());
    }
}

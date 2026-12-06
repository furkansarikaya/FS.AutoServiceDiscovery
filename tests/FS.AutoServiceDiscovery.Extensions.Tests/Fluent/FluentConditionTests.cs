using FS.AutoServiceDiscovery.Extensions.Configuration.FluentConfiguration;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Performance;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Fluent;

/// <summary>
/// <c>When(...)</c> conditions gate the whole discovery: all must be true (AND), otherwise nothing is registered.
/// </summary>
public sealed class FluentConditionTests
{
    [Fact]
    public void False_condition_registers_nothing()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic).When(_ => false).Apply();

        Assert.Empty(services);
    }

    [Fact]
    public void True_conditions_register_normally()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic).When(_ => true).When(_ => true).Apply();

        Assert.Single(services.For<ISingletonClock>());
    }

    [Fact]
    public void Conditions_are_combined_with_AND()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic).When(_ => true).When(_ => false).When(_ => true).Apply();

        Assert.Empty(services);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("false", false)]
    [InlineData(null, false)]
    public void Configuration_value_condition_compares_case_insensitively(string? value, bool registered)
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithConfiguration(TestConfiguration.From(("Features:AutoDiscovery", value)))
            .When("Features:AutoDiscovery", "true")
            .Apply();

        Assert.Equal(registered, services.For<ISingletonClock>().Any());
    }

    [Fact]
    public void Conditions_see_the_final_configuration_context()
    {
        var services = new ServiceCollection();
        ConfigurationContext? seen = null;

        services.ConfigureAutoServices()
            .When(ctx => { seen = ctx; return ctx.ActiveProfile == "Production" && ctx.IsTestEnvironment; })
            .FromAssemblies(Fixture.Basic)
            .WithProfile("Production")
            .ForTestEnvironment()
            .Apply();

        Assert.NotNull(seen);
        Assert.Same(services, seen.ServiceCollection);
        Assert.Single(services.For<ISingletonClock>());
    }

    [Fact]
    public void Skipped_discovery_is_logged()
    {
        var logs = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(logs);

        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic).When(_ => false).Apply();

        Assert.Single(services);
        Assert.Contains(logs.MessagesAt(LogLevel.Information), m => m.Contains("When(") && m.Contains("not satisfied"));
    }

    [Fact]
    public async Task Options_built_from_an_unsatisfied_configuration_discover_nothing()
    {
        var options = new FluentAutoServiceConfiguration().FromAssemblies(Fixture.Basic).When(_ => false).BuildOptions();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAutoDiscoveryInfrastructure();
        using var provider = services.BuildStrict();

        var result = await provider.GetRequiredService<IOptimizedDiscoveryService>().DiscoverServicesAsync([Fixture.Basic], options);

        Assert.True(result.IsSuccessful);
        Assert.Empty(result.AllDiscoveredServices);
    }
}

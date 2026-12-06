using Microsoft.Extensions.Configuration;
using FS.AutoServiceDiscovery.Extensions.Configuration.FluentConfiguration;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Conditional.Types;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Fluent;

/// <summary>
/// <c>ConfigurationContext.Environment</c> and the environment conditions see. The process environment is never touched
/// (tests run in parallel): variables are read through the internal <c>EnvironmentVariableReader</c> seam.
/// </summary>
public sealed class EnvironmentTests
{
    private static Func<string, string?> Variables(params (string Name, string Value)[] variables) =>
        name => variables.Where(v => v.Name == name).Select(v => v.Value).FirstOrDefault();

    private static FluentAutoServiceConfiguration Fluent(params (string Name, string Value)[] variables) =>
        new() { EnvironmentVariableReader = Variables(variables) };

    [Theory]
    [InlineData("Staging", "Development", "Staging")]
    [InlineData(null, "Development", "Development")]
    [InlineData(null, null, "Production")]
    public void The_context_environment_comes_from_the_environment_variables(string? aspNetCore, string? dotNet, string expected)
    {
        var variables = new List<(string, string)>();
        if (aspNetCore is not null)
            variables.Add(("ASPNETCORE_ENVIRONMENT", aspNetCore));
        if (dotNet is not null)
            variables.Add(("DOTNET_ENVIRONMENT", dotNet));

        var configuration = Fluent([.. variables]);

        Assert.Equal(expected, configuration.Context.Environment);
    }

    [Fact]
    public void Without_variables_a_test_environment_is_called_Testing()
    {
        var configuration = Fluent();

        Assert.Equal("Production", configuration.Context.Environment);
        configuration.ForTestEnvironment();
        Assert.Equal("Testing", configuration.Context.Environment);
        configuration.ForTestEnvironment(false);
        Assert.Equal("Production", configuration.Context.Environment);
    }

    [Fact]
    public void WithEnvironment_overrides_the_variables()
    {
        var configuration = Fluent(("ASPNETCORE_ENVIRONMENT", "Development"));
        configuration.FromAssemblies(Fixture.Basic);

        var returned = configuration.WithEnvironment("Staging");

        Assert.Same(configuration, returned);
        Assert.Equal("Staging", configuration.Context.Environment);
        Assert.Equal("Staging", configuration.BuildOptions().EnvironmentName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void WithEnvironment_rejects_a_blank_name(string? name)
    {
        Assert.ThrowsAny<ArgumentException>(() => new FluentAutoServiceConfiguration().WithEnvironment(name!));
    }

    [Fact]
    public void When_conditions_see_the_environment()
    {
        var staging = Fluent(("DOTNET_ENVIRONMENT", "Staging")).FromAssemblies(Fixture.Basic).When(ctx => ctx.Environment == "Staging");
        var other = Fluent(("DOTNET_ENVIRONMENT", "Development")).FromAssemblies(Fixture.Basic).When(ctx => ctx.Environment == "Staging");
        var overridden = Fluent(("DOTNET_ENVIRONMENT", "Development")).FromAssemblies(Fixture.Basic).WithEnvironment("Staging").When(ctx => ctx.Environment == "Staging");

        Assert.False(staging.BuildOptions().SkipDiscovery);
        Assert.True(other.BuildOptions().SkipDiscovery);
        Assert.False(overridden.BuildOptions().SkipDiscovery);
    }

    [Fact]
    public void Fluent_apply_with_WithEnvironment_gates_discovery()
    {
        var staging = new ServiceCollection();
        var production = new ServiceCollection();

        staging.ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithEnvironment("Staging").When(ctx => ctx.Environment == "Staging").Apply();
        production.ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithEnvironment("Production").When(ctx => ctx.Environment == "Staging").Apply();

        Assert.NotEmpty(staging);
        Assert.Empty(production);
    }

    [Fact]
    public void The_environment_reaches_conditional_attributes()
    {
        var configuration = TestConfiguration.From(("FeatureFlags:Beta", "true"));

        var viaVariable = Registers(configuration, o => o.EnvironmentVariableReader = Variables(("ASPNETCORE_ENVIRONMENT", "Staging")));
        var viaOption = Registers(configuration, o => o.EnvironmentName = "Staging");
        var overridden = Registers(configuration,
            o => { o.EnvironmentName = "Production"; o.EnvironmentVariableReader = Variables(("ASPNETCORE_ENVIRONMENT", "Staging")); });
        var other = Registers(configuration, o => o.EnvironmentVariableReader = Variables(("ASPNETCORE_ENVIRONMENT", "Development")));

        Assert.True(viaVariable);
        Assert.True(viaOption);
        Assert.False(overridden);
        Assert.False(other);
    }

    [Fact]
    public void Fluent_environment_reaches_conditional_attributes()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices().FromAssemblies(Fixture.Conditional)
            .WithConfiguration(TestConfiguration.From(("FeatureFlags:Beta", "true")))
            .WithEnvironment("Staging")
            .Apply();

        Assert.Single(services.For<IBetaDashboard>());
    }

    [Fact]
    public void The_test_environment_name_is_used_for_conditions_without_variables()
    {
        var services = new ServiceCollection().AddAutoServices(o =>
        {
            o.IsTestEnvironment = true;
            o.EnvironmentVariableReader = Variables();
            o.Configuration = TestConfiguration.From(("FeatureFlags:Beta", "true"));
        }, Fixture.Conditional);

        Assert.Empty(services.For<IBetaDashboard>()); // "Testing" is not Staging
    }

    private static bool Registers(IConfiguration configuration, Action<AutoServiceOptions> configure)
    {
        var services = new ServiceCollection().AddAutoServices(o =>
        {
            o.Configuration = configuration;
            configure(o);
        }, Fixture.Conditional);
        return services.For<IBetaDashboard>().Any();
    }
}

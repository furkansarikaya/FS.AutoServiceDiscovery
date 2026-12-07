using FS.AutoServiceDiscovery.Extensions.Configuration.FluentConfiguration;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Reporting;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Reporting.Export;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Fluent;

/// <summary><see cref="FluentAutoServiceConfiguration"/> and the options it builds.</summary>
public sealed class FluentConfigurationTests
{
    [Fact]
    public void BuildOptions_carries_the_configured_values()
    {
        var configuration = TestConfiguration.From(("k", "v"));
        var sut = new FluentAutoServiceConfiguration();
        sut.FromAssemblies(Fixture.Basic)
            .WithProfile("Staging")
            .ForTestEnvironment()
            .WithConfiguration(configuration)
            .WithPerformanceOptimizations(false)
            .WithLogging(false)
            .ExcludeTypes(t => t == typeof(SingletonClock))
            .IncludeOnlyTypes(_ => true);

        var options = sut.BuildOptions();

        Assert.Equal("Staging", options.Profile);
        Assert.True(options.IsTestEnvironment);
        Assert.Same(configuration, options.Configuration);
        Assert.False(options.EnablePerformanceOptimizations);
        Assert.False(options.EnableLogging);
        Assert.True(Assert.Single(options.TypeExcludeFilters)(typeof(SingletonClock)));
        Assert.Single(options.TypeIncludeFilters);
    }

    [Fact]
    public void BuildOptions_defaults()
    {
        var sut = new FluentAutoServiceConfiguration();
        sut.FromAssemblies(Fixture.Basic);

        var options = sut.BuildOptions();

        Assert.Null(options.Profile);
        Assert.False(options.IsTestEnvironment);
        Assert.Null(options.Configuration);
        Assert.True(options.EnablePerformanceOptimizations);
        Assert.True(options.EnableLogging);
        Assert.Empty(options.TypeExcludeFilters);
        Assert.Empty(options.TypeIncludeFilters);
    }

    [Fact]
    public void BuildOptions_copies_the_filter_lists()
    {
        var sut = new FluentAutoServiceConfiguration();
        sut.FromAssemblies(Fixture.Basic);
        var first = sut.BuildOptions();

        sut.ExcludeTypes(_ => true);

        Assert.Empty(first.TypeExcludeFilters);
        Assert.Single(sut.BuildOptions().TypeExcludeFilters);
    }

    [Fact]
    public void BuildOptions_without_assemblies_fails_validation()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new FluentAutoServiceConfiguration().BuildOptions());

        Assert.Contains("No assemblies specified", ex.Message);
    }

    [Fact]
    public void Profile_resolver_is_evaluated_against_the_context()
    {
        var sut = new FluentAutoServiceConfiguration();
        sut.FromAssemblies(Fixture.Basic)
            .WithConfiguration(TestConfiguration.From(("Profile", "Qa")))
            .WithProfile(ctx => ctx.GetConfigurationValue<string>("Profile"));

        Assert.Equal("Qa", sut.BuildOptions().Profile);
        Assert.Equal("Qa", sut.Context.ActiveProfile);
    }

    [Fact]
    public void Context_tracks_assemblies_and_environment()
    {
        var configuration = TestConfiguration.From(("k", "v"));
        var sut = new FluentAutoServiceConfiguration();

        sut.FromAssemblies(Fixture.Basic, Fixture.Generics).ForTestEnvironment().WithConfiguration(configuration);

        Assert.Equal([Fixture.Basic, Fixture.Generics], sut.Assemblies);
        Assert.Equal(2, sut.Context.GetProperty<int>("AssemblyCount"));
        Assert.True(sut.Context.IsTestEnvironment);
        Assert.Same(configuration, sut.Context.Configuration);
    }

    [Fact]
    public void ExcludeNamespaces_filters_match_namespaces_case_insensitively()
    {
        var sut = new FluentAutoServiceConfiguration();
        sut.FromAssemblies(Fixture.Basic)
            .ExcludeNamespaces(typeof(ReportBuilder).Namespace!.ToLowerInvariant())
            .ExcludeNamespaces(typeof(ReportExporter).Namespace!.ToUpperInvariant() + "*");

        var filters = sut.BuildOptions().TypeExcludeFilters;

        bool Excluded(Type t) => filters.Any(f => f(t));
        Assert.True(Excluded(typeof(ReportBuilder)));
        Assert.True(Excluded(typeof(ReportExporter)));
        Assert.False(Excluded(typeof(SingletonClock)));
    }

    [Fact]
    public void Builder_methods_return_the_same_instance()
    {
        var sut = new FluentAutoServiceConfiguration();

        Assert.Same(sut, sut.FromAssemblies(Fixture.Basic));
        Assert.Same(sut, sut.WithProfile("p"));
        Assert.Same(sut, sut.WithProfile(_ => "p"));
        Assert.Same(sut, sut.ExcludeTypes(_ => false));
        Assert.Same(sut, sut.IncludeOnlyTypes(_ => true));
        Assert.Same(sut, sut.ExcludeNamespaces("x"));
        Assert.Same(sut, sut.WithPerformanceOptimizations());
        Assert.Same(sut, sut.WithLogging());
        Assert.Same(sut, sut.ForTestEnvironment());
        Assert.Same(sut, sut.WithConfiguration(TestConfiguration.From()));
        Assert.Same(sut, sut.WithValidation(_ => ConfigurationValidationResult.Success()));
        Assert.Same(sut, sut.FromCurrentDomain(_ => false));
    }

    [Fact]
    public void FromCurrentDomain_default_filter_skips_framework_and_dynamic_assemblies()
    {
        var sut = new FluentAutoServiceConfiguration();

        sut.FromCurrentDomain();

        Assert.Contains(Fixture.Basic, sut.Assemblies);
        Assert.DoesNotContain(sut.Assemblies, a => a.IsDynamic);
        Assert.DoesNotContain(sut.Assemblies, a => a.FullName!.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
                                                   || a.FullName!.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase));
    }
}

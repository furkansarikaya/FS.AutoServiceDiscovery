using FS.AutoServiceDiscovery.Extensions.Configuration.FluentConfiguration;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Reporting;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Reporting.Export;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Fluent;

/// <summary>Namespace wildcards, include/exclude interplay and the context validation rules see.</summary>
public sealed class FluentFilterTests
{
    private static readonly string BasicNamespace = typeof(ISingletonClock).Namespace!;

    [Fact]
    public void Wildcard_matches_whole_namespace_segments_only()
    {
        var services = new ServiceCollection();

        // "…Basic.Report*" must not exclude "…Basic.Reporting".
        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic).ExcludeNamespaces(BasicNamespace + ".Report*").Apply();

        Assert.Single(services.For<IReportBuilder>());
        Assert.Single(services.For<IReportExporter>());
    }

    [Theory]
    [InlineData("*")]
    [InlineData(".*")]
    public void Wildcard_matches_the_namespace_itself_and_its_children(string suffix)
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .ExcludeNamespaces(typeof(ReportBuilder).Namespace + suffix)
            .Apply();

        Assert.Empty(services.For<IReportBuilder>());
        Assert.Empty(services.For<IReportExporter>());
        Assert.Single(services.For<ISingletonClock>());
    }

    [Fact]
    public void Null_and_blank_namespace_entries_are_ignored()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .ExcludeNamespaces(null!, "", "   ", typeof(ReportBuilder).Namespace!)
            .Apply();

        Assert.Empty(services.For<IReportBuilder>());
        Assert.Single(services.For<IReportExporter>());
        Assert.Single(services.For<ISingletonClock>());
    }

    [Fact]
    public void Exclude_filters_win_over_include_filters()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .IncludeOnlyTypes(t => t == typeof(SingletonClock) || t == typeof(ReportBuilder))
            .ExcludeTypes(t => t == typeof(ReportBuilder))
            .Apply();

        Assert.Equal(typeof(ISingletonClock), Assert.Single(services).ServiceType);
    }

    [Fact]
    public void Include_and_exclude_warning_says_exclude_wins()
    {
        var sut = new FluentAutoServiceConfiguration();
        sut.FromAssemblies(Fixture.Basic).IncludeOnlyTypes(_ => true).ExcludeTypes(_ => false);

        var seen = sut.ValidateBasicConfiguration();

        var warning = Assert.Single(seen.Warnings, w => w.Contains("include and exclude", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("excluded even if", warning);
        Assert.DoesNotContain("Include filters take precedence", warning);
    }

    [Fact]
    public void Validation_rules_see_settings_made_after_the_last_context_refresh()
    {
        ConfigurationContext? seen = null;

        new FluentAutoServiceConfiguration()
            .WithValidation(ctx => { seen = ctx.CreateSnapshot(); return ConfigurationValidationResult.Success(); })
            .FromAssemblies(Fixture.Basic)
            .ExcludeTypes(_ => false)
            .When(_ => true)
            .BuildOptions();

        Assert.True(seen!.GetProperty<bool>("HasTypeFilters"));
        Assert.True(seen.GetProperty<bool>("HasConditions"));
        Assert.Equal(1, seen.GetProperty<int>("AssemblyCount"));
    }
}

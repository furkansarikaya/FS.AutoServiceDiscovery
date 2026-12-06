using FS.AutoServiceDiscovery.Extensions.Configuration.FluentConfiguration;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Reporting;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Reporting.Export;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Conditional;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Generics;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Scopes;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Fluent;

/// <summary><c>services.ConfigureAutoServices()...Apply()</c>.</summary>
public sealed class FluentBuilderTests
{
    public static TheoryData<bool> Optimizations => [true, false];

    [Theory, MemberData(nameof(Optimizations))]
    public void FromAssemblies_discovers_the_given_assemblies(bool optimized)
    {
        var services = new ServiceCollection();

        var returned = services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic, Fixture.Generics)
            .WithPerformanceOptimizations(optimized)
            .Apply();

        Assert.Same(services, returned);
        Assert.Single(services.For<ISingletonClock>());
        Assert.Single(services.For(typeof(IRepository<>)));
    }

    [Fact]
    public void FromAssemblies_ignores_duplicates_and_nulls()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic, null!, Fixture.Basic)
            .FromAssemblies(Fixture.Basic)
            .Apply();

        Assert.Single(services.For<ISingletonClock>());
    }

    [Fact]
    public void ConfigureAutoServicesFromAssemblies_is_a_shortcut_for_FromAssemblies()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServicesFromAssemblies(Fixture.Basic).Apply();

        Assert.Single(services.For<ISingletonClock>());
    }

    [Fact]
    public void ConfigureAutoServicesFromCurrentAssembly_scans_the_calling_assembly()
    {
        var scanned = new HashSet<Assembly>();
        var services = new ServiceCollection();

        services.ConfigureAutoServicesFromCurrentAssembly()
            .WithPerformanceOptimizations(false)
            .IncludeOnlyTypes(t =>
            {
                scanned.Add(t.Assembly);
                return false;
            })
            .Apply();

        Assert.Equal([typeof(FluentBuilderTests).Assembly], scanned);
        Assert.Empty(services);
    }

    [Fact]
    public void FromCurrentDomain_uses_the_given_assembly_filter()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromCurrentDomain(a => a == Fixture.Basic)
            .Apply();

        Assert.Single(services.For<ISingletonClock>());
        Assert.Empty(services.For(typeof(IRepository<>)));
    }

    [Theory, MemberData(nameof(Optimizations))]
    public void ExcludeNamespaces_without_wildcard_excludes_exactly_that_namespace(bool optimized)
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithPerformanceOptimizations(optimized)
            .ExcludeNamespaces(typeof(ReportBuilder).Namespace!.ToUpperInvariant())
            .Apply();

        Assert.Empty(services.For<IReportBuilder>());
        Assert.Single(services.For<IReportExporter>());
        Assert.Single(services.For<ISingletonClock>());
    }

    [Theory, MemberData(nameof(Optimizations))]
    public void ExcludeNamespaces_with_wildcard_excludes_the_namespace_and_its_children(bool optimized)
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithPerformanceOptimizations(optimized)
            .ExcludeNamespaces(typeof(ReportBuilder).Namespace + "*", "  ")
            .Apply();

        Assert.Empty(services.For<IReportBuilder>());
        Assert.Empty(services.For<IReportExporter>());
        Assert.Single(services.For<ISingletonClock>());
    }

    [Theory, MemberData(nameof(Optimizations))]
    public void ExcludeTypes_skips_matching_types(bool optimized)
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithPerformanceOptimizations(optimized)
            .ExcludeTypes(t => t == typeof(SingletonClock))
            .Apply();

        Assert.Empty(services.For<ISingletonClock>());
        Assert.Single(services.For<IScopedUnitOfWork>());
    }

    [Theory, MemberData(nameof(Optimizations))]
    public void IncludeOnlyTypes_keeps_only_matching_types(bool optimized)
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithPerformanceOptimizations(optimized)
            .IncludeOnlyTypes(t => t.Name.EndsWith("Step", StringComparison.Ordinal))
            .Apply();

        Assert.Equal(3, services.Count);
        Assert.All(services, d => Assert.Equal(typeof(IPipelineStep), d.ServiceType));
    }

    [Theory, MemberData(nameof(Optimizations))]
    public void WithProfile_filters_by_profile(bool optimized)
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithPerformanceOptimizations(optimized)
            .WithProfile("Production")
            .Apply();

        Assert.Equal(typeof(SmtpEmailSender), Assert.Single(services.For<IEmailSender>()).ImplementationType);
    }

    [Fact]
    public void WithProfile_resolver_reads_the_configuration()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithConfiguration(TestConfiguration.From(("App:Profile", "Development")))
            .WithProfile(ctx => ctx.Configuration!["App:Profile"]!)
            .Apply();

        Assert.Equal(typeof(ConsoleEmailSender), Assert.Single(services.For<IEmailSender>()).ImplementationType);
    }

    [Fact]
    public void Later_WithProfile_call_replaces_the_earlier_one()
    {
        var resolverWins = new ServiceCollection();
        resolverWins.ConfigureAutoServices().FromAssemblies(Fixture.Basic)
            .WithProfile("Production")
            .WithProfile(_ => "Development")
            .Apply();

        var staticWins = new ServiceCollection();
        staticWins.ConfigureAutoServices().FromAssemblies(Fixture.Basic)
            .WithProfile(_ => "Development")
            .WithProfile("Production")
            .Apply();

        Assert.Equal(typeof(ConsoleEmailSender), Assert.Single(resolverWins.For<IEmailSender>()).ImplementationType);
        Assert.Equal(typeof(SmtpEmailSender), Assert.Single(staticWins.For<IEmailSender>()).ImplementationType);
    }

    [Theory, MemberData(nameof(Optimizations))]
    public void WithConfiguration_feeds_conditional_services(bool optimized)
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Conditional)
            .WithPerformanceOptimizations(optimized)
            .WithConfiguration(TestConfiguration.From(("Cache:Provider", "Memory")))
            .Apply();

        Assert.Equal(typeof(MemoryCacheProvider), Assert.Single(services.For<ICacheProvider>()).ImplementationType);
    }

    [Theory, MemberData(nameof(Optimizations))]
    public void ForTestEnvironment_skips_IgnoreInTests_services(bool optimized)
    {
        var test = new ServiceCollection();
        test.ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithPerformanceOptimizations(optimized)
            .ForTestEnvironment()
            .Apply();

        var notTest = new ServiceCollection();
        notTest.ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithPerformanceOptimizations(optimized)
            .ForTestEnvironment()
            .ForTestEnvironment(false)
            .Apply();

        Assert.Empty(test.For<IExternalApiClient>());
        Assert.Single(notTest.For<IExternalApiClient>());
    }

    [Theory, MemberData(nameof(Optimizations))]
    public void WithTryAdd_keeps_existing_registrations(bool optimized)
    {
        var existing = new ManualMailer();
        var services = new ServiceCollection();
        services.AddSingleton<IOverridableMailer>(existing);

        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithPerformanceOptimizations(optimized)
            .WithTryAdd()
            .Apply();

        Assert.Same(existing, Assert.Single(services.For<IOverridableMailer>()).ImplementationInstance);
    }

    [Fact]
    public void WithTryAdd_false_adds_to_existing_registrations()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IOverridableMailer>(new ManualMailer());

        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic)
            .WithTryAdd()
            .WithTryAdd(false)
            .Apply();

        Assert.Equal(2, services.For<IOverridableMailer>().Count);
    }

    [Theory, MemberData(nameof(Optimizations))]
    public void WithScopeValidation_throwing_rejects_captive_dependencies(bool optimized)
    {
        var builder = new ServiceCollection().ConfigureAutoServices().FromAssemblies(Fixture.Scopes)
            .WithPerformanceOptimizations(optimized)
            .WithScopeValidation(throwOnViolation: true);

        var ex = Assert.Throws<InvalidOperationException>(() => builder.Apply());
        Assert.Contains(nameof(ReportCache), ex.Message);
    }

    [Fact]
    public void WithScopeValidation_without_throwing_registers_everything()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices().FromAssemblies(Fixture.Scopes)
            .WithScopeValidation()
            .Apply();

        Assert.Single(services.For<IReportCache>());
    }

    [Fact]
    public void WithLogging_does_not_change_what_is_registered()
    {
        var withLogging = new ServiceCollection();
        withLogging.ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithLogging().Apply();
        var withoutLogging = new ServiceCollection();
        withoutLogging.ConfigureAutoServices().FromAssemblies(Fixture.Basic).WithLogging(false).Apply();

        Assert.Equal(withLogging.Count, withoutLogging.Count);
    }

    // ── Validation ──

    [Fact]
    public void Failing_validation_rule_stops_Apply_with_a_report()
    {
        var services = new ServiceCollection();
        var builder = services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithValidation(_ => ConfigurationValidationResult.Failure("Profile is required", "ProfileRule"));

        var ex = Assert.Throws<InvalidOperationException>(() => builder.Apply());

        Assert.StartsWith("Configuration validation failed:", ex.Message);
        Assert.Contains("Profile is required", ex.Message);
        Assert.Empty(services);
    }

    [Fact]
    public void Validation_rule_that_throws_is_reported_as_an_error()
    {
        var builder = new ServiceCollection().ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithValidation(_ => throw new InvalidOperationException("boom"));

        var ex = Assert.Throws<InvalidOperationException>(() => builder.Apply());

        Assert.Contains("Validation rule failed with exception: boom", ex.Message);
    }

    [Fact]
    public void Passing_validation_rules_and_warnings_do_not_stop_Apply()
    {
        ConfigurationContext? seen = null;
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithProfile("Production")
            .ForTestEnvironment()
            .IncludeOnlyTypes(_ => true)
            .ExcludeTypes(_ => false)
            .WithValidation(ctx =>
            {
                seen = ctx;
                return ConfigurationValidationResult.SuccessWithWarnings(["just a warning"]);
            })
            .Apply();

        Assert.NotEmpty(services);
        Assert.NotNull(seen);
        Assert.Same(services, seen.ServiceCollection);
        Assert.Equal("Production", seen.ActiveProfile);
        Assert.True(seen.IsTestEnvironment);
        Assert.Equal(1, seen.GetProperty<int>("AssemblyCount"));
    }

    // ── FromAssemblyPaths ──

    [Fact]
    public void FromAssemblyPaths_loads_and_discovers_the_assembly()
    {
        var services = new ServiceCollection();

        services.ConfigureAutoServices()
            .FromAssemblyPaths(Fixture.Basic.Location, "", "   ")
            .Apply();

        Assert.Single(services.For<ISingletonClock>());
    }

    [Theory]
    [InlineData("assembly.txt")]
    [InlineData("assembly")]
    public void FromAssemblyPaths_rejects_paths_that_are_not_dll_or_exe(string path)
    {
        var builder = new ServiceCollection().ConfigureAutoServices();

        var ex = Assert.Throws<ArgumentException>(() => builder.FromAssemblyPaths(path));

        Assert.Equal("assemblyPaths", ex.ParamName);
    }

    [Fact]
    public void FromAssemblyPaths_rejects_missing_files()
    {
        var missing = Path.Combine(AppContext.BaseDirectory, $"missing-{Guid.NewGuid():N}.dll");
        var builder = new ServiceCollection().ConfigureAutoServices();

        var ex = Assert.Throws<FileNotFoundException>(() => builder.FromAssemblyPaths(missing));

        Assert.Equal(missing, ex.FileName);
    }

    [Fact]
    public void FromAssemblyPaths_wraps_load_failures()
    {
        var notAnAssembly = Path.Combine(Path.GetTempPath(), $"not-an-assembly-{Guid.NewGuid():N}.dll");
        File.WriteAllText(notAnAssembly, "not a PE file");
        try
        {
            var builder = new ServiceCollection().ConfigureAutoServices();

            var ex = Assert.Throws<InvalidOperationException>(() => builder.FromAssemblyPaths(notAnAssembly));

            Assert.Contains("Failed to load assembly", ex.Message);
            Assert.IsType<BadImageFormatException>(ex.InnerException);
        }
        finally
        {
            File.Delete(notAnAssembly);
        }
    }

    // ── Argument checks ──

    [Fact]
    public void Entry_points_reject_null_arguments()
    {
        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).ConfigureAutoServices());
        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).ConfigureAutoServicesFromAssemblies(Fixture.Basic));
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().ConfigureAutoServicesFromAssemblies(null!));
        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).ConfigureAutoServicesFromCurrentAssembly());

        var builder = new ServiceCollection().ConfigureAutoServices();
        Assert.Throws<ArgumentNullException>(() => builder.FromAssemblies(null!));
        Assert.Throws<ArgumentNullException>(() => builder.FromAssemblyPaths(null!));
        Assert.Throws<ArgumentNullException>(() => builder.ExcludeTypes(null!));
        Assert.Throws<ArgumentNullException>(() => builder.IncludeOnlyTypes(null!));
        Assert.Throws<ArgumentNullException>(() => builder.ExcludeNamespaces(null!));
        Assert.Throws<ArgumentNullException>(() => builder.WithProfile((Func<ConfigurationContext, string>)null!));
        Assert.Throws<ArgumentNullException>(() => builder.WithValidation(null!));
    }

    private sealed class ManualMailer : IOverridableMailer;
}

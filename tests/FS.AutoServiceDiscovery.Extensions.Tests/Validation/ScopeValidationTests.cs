using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Scopes;
using FS.AutoServiceDiscovery.Extensions.Validation;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Validation;

/// <summary><see cref="ScopeValidator"/> and the EnableScopeValidation / ThrowOnScopeViolation options.</summary>
public sealed class ScopeValidationTests
{
    // ── ScopeValidator ──

    [Fact]
    public void Singleton_depending_on_scoped_is_a_violation()
    {
        var services = new ServiceCollection();
        services.AddScoped<IRequestContext, RequestContext>();
        services.AddSingleton<IReportCache, ReportCache>();

        var result = ScopeValidator.ValidateScopes(services);

        Assert.False(result.IsValid);
        Assert.Empty(result.Warnings);
        var violation = Assert.Single(result.Violations);
        Assert.Equal(typeof(ReportCache), violation.ConsumerType);
        Assert.Equal(typeof(IRequestContext), violation.DependencyType);
        Assert.Equal(ServiceLifetime.Singleton, violation.ConsumerLifetime);
        Assert.Equal(ServiceLifetime.Scoped, violation.DependencyLifetime);
        Assert.Contains("Captive dependency", violation.Message);
        Assert.Contains(nameof(ReportCache), violation.Message);
        Assert.Contains(nameof(IRequestContext), violation.Message);
    }

    [Fact]
    public void Singleton_depending_on_transient_is_a_warning()
    {
        var services = new ServiceCollection();
        services.AddTransient<IFormatter, Formatter>();
        services.AddSingleton<IExporter, Exporter>();

        var result = ScopeValidator.ValidateScopes(services);

        Assert.True(result.IsValid);
        Assert.Empty(result.Violations);
        var warning = Assert.Single(result.Warnings);
        Assert.Equal(typeof(Exporter), warning.ConsumerType);
        Assert.Equal(typeof(IFormatter), warning.DependencyType);
        Assert.Equal(ServiceLifetime.Singleton, warning.ConsumerLifetime);
        Assert.Equal(ServiceLifetime.Transient, warning.DependencyLifetime);
        Assert.Contains(nameof(Exporter), warning.Message);
    }

    [Theory]
    [InlineData(ServiceLifetime.Singleton, ServiceLifetime.Singleton)]
    [InlineData(ServiceLifetime.Scoped, ServiceLifetime.Scoped)]
    [InlineData(ServiceLifetime.Scoped, ServiceLifetime.Singleton)]
    [InlineData(ServiceLifetime.Scoped, ServiceLifetime.Transient)]
    [InlineData(ServiceLifetime.Transient, ServiceLifetime.Scoped)]
    [InlineData(ServiceLifetime.Transient, ServiceLifetime.Singleton)]
    public void Other_lifetime_combinations_are_fine(ServiceLifetime consumer, ServiceLifetime dependency)
    {
        IServiceCollection services = new ServiceCollection();
        services.Add(new ServiceDescriptor(typeof(IRequestContext), typeof(RequestContext), dependency));
        services.Add(new ServiceDescriptor(typeof(IReportCache), typeof(ReportCache), consumer));

        var result = ScopeValidator.ValidateScopes(services);

        Assert.True(result.IsValid);
        Assert.Empty(result.Violations);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void The_last_registration_of_a_dependency_decides_its_lifetime()
    {
        var services = new ServiceCollection();
        services.AddScoped<IRequestContext, RequestContext>();
        services.AddSingleton<IRequestContext, RequestContext>();
        services.AddSingleton<IReportCache, ReportCache>();

        Assert.True(ScopeValidator.ValidateScopes(services).IsValid);
    }

    [Fact]
    public void Unregistered_dependencies_and_non_type_registrations_are_ignored()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IReportCache, ReportCache>();             // IRequestContext not registered
        services.AddSingleton<IExporter>(_ => new Exporter(new Formatter())); // factory: constructor unknown
        services.AddSingleton<ISettings>(new Settings());                // instance
        services.AddTransient<IFormatter, Formatter>();

        var result = ScopeValidator.ValidateScopes(services);

        Assert.True(result.IsValid);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Constructor_with_the_most_parameters_is_checked()
    {
        var services = new ServiceCollection();
        services.AddScoped<IRequestContext, RequestContext>();
        services.AddSingleton<TwoConstructors>();

        var violation = Assert.Single(ScopeValidator.ValidateScopes(services).Violations);
        Assert.Equal(typeof(TwoConstructors), violation.ConsumerType);
    }

    [Fact]
    public void Types_without_public_constructors_are_skipped()
    {
        var services = new ServiceCollection();
        services.AddScoped<IRequestContext, RequestContext>();
        services.AddSingleton(typeof(NoPublicConstructor), typeof(NoPublicConstructor));

        Assert.True(ScopeValidator.ValidateScopes(services).IsValid);
    }

    [Fact]
    public void Empty_collection_is_valid_and_null_is_rejected()
    {
        var result = ScopeValidator.ValidateScopes(new ServiceCollection());

        Assert.True(result.IsValid);
        Assert.Empty(result.Violations);
        Assert.Empty(result.Warnings);
        Assert.Throws<ArgumentNullException>(() => ScopeValidator.ValidateScopes(null!));
    }

    // ── During discovery ──

    [Theory, BothPaths]
    public void Scope_validation_is_off_by_default(DiscoveryPath path)
    {
        var logs = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<Microsoft.Extensions.Logging.ILoggerFactory>(logs);

        services.AddAutoServices(path, Fixture.Scopes, o => o.ThrowOnScopeViolation = true);

        Assert.Single(services.For<IReportCache>());
        Assert.DoesNotContain(logs.Entries, e => e.Message.StartsWith("Scope", StringComparison.Ordinal));
    }

    [Theory, BothPaths]
    public void Enabled_validation_logs_violations_and_warnings_without_throwing(DiscoveryPath path)
    {
        var logs = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<Microsoft.Extensions.Logging.ILoggerFactory>(logs);

        services.AddAutoServices(path, Fixture.Scopes, o => o.EnableScopeValidation = true);

        Assert.Single(services.For<IReportCache>());
        var violation = Assert.Single(logs.MessagesAt(LogLevel.Error));
        Assert.StartsWith("Scope Violation:", violation);
        Assert.Contains(nameof(ReportCache), violation);
        var warning = Assert.Single(logs.MessagesAt(LogLevel.Warning));
        Assert.StartsWith("Scope Warning:", warning);
        Assert.Contains(nameof(Exporter), warning);
    }

    [Theory, BothPaths]
    public void ThrowOnScopeViolation_throws_with_every_violation_listed(DiscoveryPath path)
    {
        var services = new ServiceCollection();

        var ex = Assert.Throws<InvalidOperationException>(() => services.AddAutoServices(path, Fixture.Scopes, o =>
        {
            o.EnableScopeValidation = true;
            o.ThrowOnScopeViolation = true;
        }));

        Assert.Contains("Scope validation failed with 1 violation(s)", ex.Message);
        Assert.Contains(nameof(ReportCache), ex.Message);
    }

    [Theory, BothPaths]
    public void ThrowOnScopeViolation_does_not_throw_for_warnings_only(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Scopes, o =>
        {
            o.EnableScopeValidation = true;
            o.ThrowOnScopeViolation = true;
            o.TypeExcludeFilters.Add(t => t == typeof(ReportCache));
        });

        Assert.Single(services.For<IExporter>());
    }

    [Theory, BothPaths]
    public void Validation_covers_registrations_made_before_discovery(DiscoveryPath path)
    {
        var services = new ServiceCollection();
        services.AddSingleton<CapturesScoped>();

        Assert.Throws<InvalidOperationException>(() => services.AddAutoServices(path, Fixture.Scopes, o =>
        {
            o.EnableScopeValidation = true;
            o.ThrowOnScopeViolation = true;
            o.TypeExcludeFilters.Add(t => t == typeof(ReportCache));
        }));
    }

    public sealed class TwoConstructors
    {
        public TwoConstructors()
        {
        }

        public TwoConstructors(IRequestContext context) => Context = context;

        public IRequestContext? Context { get; }
    }

    public sealed class NoPublicConstructor
    {
        private NoPublicConstructor()
        {
        }
    }

    public sealed class CapturesScoped(IRequestContext context)
    {
        public IRequestContext Context => context;
    }
}

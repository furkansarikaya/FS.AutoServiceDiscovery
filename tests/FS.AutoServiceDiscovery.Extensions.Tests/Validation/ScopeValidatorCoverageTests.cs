using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Decorators;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Generics;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Scopes;
using FS.AutoServiceDiscovery.Extensions.Validation;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Validation;

/// <summary>
/// What <see cref="ScopeValidator"/> sees: keyed services, decorated (factory) registrations, open generics and
/// <see cref="IEnumerable{T}"/> dependencies.
/// </summary>
public sealed class ScopeValidatorCoverageTests
{
    [Fact]
    public void Keyed_consumer_is_validated()
    {
        var services = new ServiceCollection();
        services.AddScoped<IRequestContext, RequestContext>();
        services.AddKeyedSingleton<IReportCache, ReportCache>("reports");

        var violation = Assert.Single(ScopeValidator.ValidateScopes(services).Violations);

        Assert.Equal(typeof(ReportCache), violation.ConsumerType);
    }

    [Fact]
    public void Keyed_registration_does_not_stand_for_the_non_keyed_dependency()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IRequestContext, RequestContext>();
        services.AddKeyedScoped<IRequestContext, RequestContext>("tenant");
        services.AddSingleton<IReportCache, ReportCache>();

        Assert.True(ScopeValidator.ValidateScopes(services).IsValid);
    }

    [Fact]
    public void FromKeyedServices_parameter_is_checked_against_the_keyed_registration()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IRequestContext, RequestContext>();
        services.AddKeyedScoped<IRequestContext, RequestContext>("tenant");
        services.AddSingleton<TenantReportCache>();

        var violation = Assert.Single(ScopeValidator.ValidateScopes(services).Violations);

        Assert.Equal(typeof(TenantReportCache), violation.ConsumerType);
        Assert.Equal(typeof(IRequestContext), violation.DependencyType);
    }

    [Fact]
    public void Decorator_of_a_decorated_registration_is_validated()
    {
        var services = new ServiceCollection().AddAutoServices(Fixture.Decorators);
        services.AddScoped<IDiscountPolicy, DiscountPolicy>();

        var violation = Assert.Single(ScopeValidator.ValidateScopes(services).Violations);

        Assert.Equal(typeof(DiscountingPriceCalculator), violation.ConsumerType);
        Assert.Equal(typeof(IDiscountPolicy), violation.DependencyType);
    }

    [Fact]
    public void Decorated_implementation_is_validated_with_the_registration_lifetime()
    {
        var services = new ServiceCollection();
        services.AddScoped<IRequestContext, RequestContext>();
        services.AddSingleton<IExternalClock, RequestClock>();

        services.AddAutoServices(Fixture.Decorators);

        var violation = Assert.Single(ScopeValidator.ValidateScopes(services).Violations);
        Assert.Equal(typeof(RequestClock), violation.ConsumerType);
        Assert.Equal(ServiceLifetime.Singleton, violation.ConsumerLifetime);
    }

    [Fact]
    public void Closed_generic_dependency_uses_the_open_generic_registration()
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddSingleton<CustomerDirectory>();

        var violation = Assert.Single(ScopeValidator.ValidateScopes(services).Violations);

        Assert.Equal(typeof(CustomerDirectory), violation.ConsumerType);
        Assert.Equal(typeof(IRepository<Customer>), violation.DependencyType);
    }

    [Fact]
    public void Closed_generic_registration_wins_over_the_open_generic_one()
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddSingleton<IRepository<Customer>, Repository<Customer>>();
        services.AddSingleton<CustomerDirectory>();

        Assert.True(ScopeValidator.ValidateScopes(services).IsValid);
    }

    [Fact]
    public void Enumerable_dependency_checks_every_registration_of_the_element_type()
    {
        var services = new ServiceCollection();
        services.AddScoped<IFormatter, Formatter>();
        services.AddSingleton<IFormatter, Formatter>();
        services.AddSingleton<FormatterSet>();

        var violation = Assert.Single(ScopeValidator.ValidateScopes(services).Violations);

        Assert.Equal(typeof(FormatterSet), violation.ConsumerType);
        Assert.Equal(typeof(IFormatter), violation.DependencyType);
    }

    [Fact]
    public void Enumerable_of_singletons_is_fine()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IFormatter, Formatter>();
        services.AddSingleton<IFormatter, Formatter>();
        services.AddSingleton<FormatterSet>();

        var result = ScopeValidator.ValidateScopes(services);

        Assert.True(result.IsValid);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Enumerable_of_transients_is_a_warning_and_of_nothing_is_fine()
    {
        var services = new ServiceCollection();
        services.AddTransient<IFormatter, Formatter>();
        services.AddSingleton<FormatterSet>();

        var warning = Assert.Single(ScopeValidator.ValidateScopes(services).Warnings);
        Assert.Equal(typeof(IFormatter), warning.DependencyType);

        var empty = new ServiceCollection();
        empty.AddSingleton<FormatterSet>();
        var result = ScopeValidator.ValidateScopes(empty);
        Assert.True(result.IsValid);
        Assert.Empty(result.Warnings);
    }

    public sealed class TenantReportCache([FromKeyedServices("tenant")] IRequestContext context)
    {
        public IRequestContext Context => context;
    }

    public sealed class RequestClock(IRequestContext context) : IExternalClock
    {
        public string Describe() => context.GetType().Name;
    }

    public sealed class CustomerDirectory(IRepository<Customer> repository)
    {
        public IRepository<Customer> Repository => repository;
    }

    public sealed class FormatterSet(IEnumerable<IFormatter> formatters)
    {
        public IEnumerable<IFormatter> Formatters => formatters;
    }
}

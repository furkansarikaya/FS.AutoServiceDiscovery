using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Reporting;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Reporting.Export;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary>Keyed services, TryAdd, Order, profiles, IgnoreInTests and type filters.</summary>
public sealed class RegistrationOptionsTests
{
    // ── Keyed services ──

    [Theory, BothPaths]
    public void Service_key_registers_a_keyed_service(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        var gateways = services.For<IPaymentGateway>();
        Assert.Equal(2, gateways.Count);
        Assert.All(gateways, d => Assert.True(d.IsKeyedService));
        Assert.Contains(gateways, d => Equals(d.ServiceKey, "stripe") && d.KeyedImplementationType == typeof(StripeGateway));
        Assert.Contains(gateways, d => Equals(d.ServiceKey, "paypal") && d.KeyedImplementationType == typeof(PaypalGateway));

        using var provider = services.BuildStrict();
        using var scope = provider.CreateScope();
        Assert.Equal("stripe", scope.ServiceProvider.GetRequiredKeyedService<IPaymentGateway>("stripe").Name);
        Assert.Equal("paypal", scope.ServiceProvider.GetRequiredKeyedService<IPaymentGateway>("paypal").Name);
        Assert.Null(scope.ServiceProvider.GetService<IPaymentGateway>());
    }

    [Theory, BothPaths]
    public void Service_key_can_be_any_object(DiscoveryPath path)
    {
        using var provider = Discover.Scan(path, Fixture.Basic).BuildStrict();

        Assert.IsType<NumberedChannel>(provider.GetRequiredKeyedService<INumberedChannel>(42));
        Assert.Null(provider.GetKeyedService<INumberedChannel>(43));
    }

    // ── TryAdd ──

    [Theory, BothPaths]
    public void UseTryAdd_keeps_an_existing_registration(DiscoveryPath path)
    {
        var existing = new ManualTryAddCache();
        var services = new ServiceCollection();
        services.AddSingleton<ITryAddCache>(existing);

        services.AddAutoServices(path, Fixture.Basic);

        Assert.Same(existing, Assert.Single(services.For<ITryAddCache>()).ImplementationInstance);
    }

    [Theory, BothPaths]
    public void UseTryAdd_registers_when_nothing_is_registered(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(DefaultTryAddCache), Assert.Single(services.For<ITryAddCache>()).ImplementationType);
    }

    [Theory, BothPaths]
    public void Among_TryAdd_registrations_of_one_service_the_lowest_order_wins(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal(typeof(PrimaryFallbackPolicy), Assert.Single(services.For<IFallbackPolicy>()).ImplementationType);
    }

    [Theory, BothPaths]
    public void Without_TryAdd_an_existing_registration_is_added_to(DiscoveryPath path)
    {
        var existing = new ManualMailer();
        var services = new ServiceCollection();
        services.AddSingleton<IOverridableMailer>(existing);

        services.AddAutoServices(path, Fixture.Basic);

        var mailers = services.For<IOverridableMailer>();
        Assert.Equal(2, mailers.Count);
        Assert.Same(existing, mailers[0].ImplementationInstance);
        Assert.Equal(typeof(DefaultMailer), mailers[1].ImplementationType);

        using var provider = services.BuildStrict();
        Assert.IsType<DefaultMailer>(provider.GetRequiredService<IOverridableMailer>());
    }

    [Theory, BothPaths]
    public void UseTryAddByDefault_keeps_existing_registrations_for_every_service(DiscoveryPath path)
    {
        var existing = new ManualMailer();
        var services = new ServiceCollection();
        services.AddSingleton<IOverridableMailer>(existing);

        services.AddAutoServices(path, Fixture.Basic, o => o.UseTryAddByDefault = true);

        Assert.Same(existing, Assert.Single(services.For<IOverridableMailer>()).ImplementationInstance);
        // TryAdd is per service type: the ordered pipeline steps collapse to the first one.
        Assert.Equal(typeof(FirstStep), Assert.Single(services.For<IPipelineStep>()).ImplementationType);
        // Services nobody registered before are still added.
        Assert.Single(services.For<ISingletonClock>());
    }

    [Theory, BothPaths]
    public void TryAdd_treats_each_service_key_as_a_separate_registration(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic, o => o.UseTryAddByDefault = true);

        Assert.Equal(2, services.For<IPaymentGateway>().Count);
    }

    // ── Order ──

    [Theory, BothPaths]
    public void Registrations_are_added_in_ascending_order(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal([typeof(FirstStep), typeof(SecondStep), typeof(ThirdStep)],
            services.For<IPipelineStep>().Select(d => d.ImplementationType));

        using var provider = services.BuildStrict();
        Assert.Equal([typeof(FirstStep), typeof(SecondStep), typeof(ThirdStep)],
            provider.GetServices<IPipelineStep>().Select(s => s.GetType()));
        Assert.IsType<ThirdStep>(provider.GetRequiredService<IPipelineStep>());
    }

    // ── Profiles ──

    [Theory, BothPaths]
    public void Without_an_active_profile_every_profile_is_registered(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Equal([typeof(ConsoleEmailSender), typeof(SmtpEmailSender)],
            services.For<IEmailSender>().Select(d => d.ImplementationType).OrderBy(t => t!.Name));
    }

    [Theory]
    [InlineData(DiscoveryPath.Standard, "Development", typeof(ConsoleEmailSender))]
    [InlineData(DiscoveryPath.Optimized, "Development", typeof(ConsoleEmailSender))]
    [InlineData(DiscoveryPath.Standard, "production", typeof(SmtpEmailSender))]
    [InlineData(DiscoveryPath.Optimized, "PRODUCTION", typeof(SmtpEmailSender))]
    public void Active_profile_keeps_matching_profiles_case_insensitively(DiscoveryPath path, string profile, Type expected)
    {
        var services = Discover.Scan(path, Fixture.Basic, o => o.Profile = profile);

        Assert.Equal(expected, Assert.Single(services.For<IEmailSender>()).ImplementationType);
    }

    [Theory, BothPaths]
    public void Services_without_a_profile_are_registered_under_any_profile(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic, o => o.Profile = "Staging");

        Assert.Empty(services.For<IEmailSender>());
        Assert.Single(services.For<ISingletonClock>());
    }

    // ── IgnoreInTests ──

    [Theory, BothPaths]
    public void IgnoreInTests_skips_the_service_in_a_test_environment(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic, o => o.IsTestEnvironment = true);

        Assert.Empty(services.For<IExternalApiClient>());
        Assert.Single(services.For<ISingletonClock>());
    }

    [Theory, BothPaths]
    public void IgnoreInTests_has_no_effect_outside_a_test_environment(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic);

        Assert.Single(services.For<IExternalApiClient>());
    }

    // ── Type filters ──

    [Theory, BothPaths]
    public void Exclude_filter_skips_matching_implementation_types(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic, o =>
            o.TypeExcludeFilters.Add(t => t == typeof(SingletonClock) || t.Namespace == typeof(ReportBuilder).Namespace));

        Assert.Empty(services.For<ISingletonClock>());
        Assert.Empty(services.For<IReportBuilder>());
        Assert.Single(services.For<IReportExporter>());
        Assert.Single(services.For<IScopedUnitOfWork>());
    }

    [Theory, BothPaths]
    public void Include_filter_keeps_only_matching_implementation_types(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic, o =>
        {
            o.TypeIncludeFilters.Add(t => t == typeof(SingletonClock));
            o.TypeIncludeFilters.Add(t => t == typeof(ReportBuilder));
        });

        Assert.Equal([typeof(IReportBuilder), typeof(ISingletonClock)],
            services.Select(d => d.ServiceType).OrderBy(t => t.Name));
    }

    [Theory, BothPaths]
    public void Exclude_filter_wins_over_include_filter(DiscoveryPath path)
    {
        var services = Discover.Scan(path, Fixture.Basic, o =>
        {
            o.TypeIncludeFilters.Add(t => t == typeof(SingletonClock) || t == typeof(ReportBuilder));
            o.TypeExcludeFilters.Add(t => t == typeof(SingletonClock));
        });

        Assert.Equal(typeof(IReportBuilder), Assert.Single(services).ServiceType);
    }

    // ── Logging ──

    [Theory, BothPaths]
    public void Logs_a_completion_summary_through_a_registered_logger_factory_instance(DiscoveryPath path)
    {
        var logs = new CapturingLoggerFactory();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(logs);

        services.AddAutoServices(path, Fixture.Basic);

        Assert.Contains(logs.Entries, e => e.Level == LogLevel.Information && e.Category == "FS.AutoServiceDiscovery"
                                           && e.Message.Contains("discovery completed", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class ManualTryAddCache : ITryAddCache;

    private sealed class ManualMailer : IOverridableMailer;
}

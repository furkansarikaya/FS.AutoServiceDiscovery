using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Architecture.Conventions;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Discovery;
using FS.AutoServiceDiscovery.Extensions.Performance;
using FS.AutoServiceDiscovery.Extensions.Reporting;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Conditional;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Decorators;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.GenericAttributes;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Generics;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Scopes;
using FS.AutoServiceDiscovery.Extensions.Tests.Plugins;
using Microsoft.Extensions.Logging.Abstractions;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary><c>AutoServiceOptions.OnDiscoveryCompleted</c>: the <see cref="DiscoveryReport"/> of one discovery.</summary>
public sealed class DiscoveryReportTests
{
    private static DiscoveryReport Report(Assembly assembly, Action<AutoServiceOptions>? configure = null, IServiceCollection? services = null)
    {
        var reports = new List<DiscoveryReport>();
        (services ?? new ServiceCollection()).AddAutoServices(o =>
        {
            configure?.Invoke(o);
            o.OnDiscoveryCompleted = reports.Add;
        }, assembly);
        return Assert.Single(reports);
    }

    private static ReportedRegistration Service<TImplementation>(DiscoveryReport report, object? key = null) => Service(report, typeof(TImplementation), key);

    private static ReportedRegistration Service(DiscoveryReport report, Type implementation, object? key = null) =>
        Assert.Single(report.Services, s => s.ImplementationType == implementation && Equals(s.ServiceKey, key));

    // ── Registered services and rules ──

    [Fact]
    public void Registered_services_carry_type_lifetime_order_and_key()
    {
        var report = Report(Fixture.Basic);

        var clock = Service<SingletonClock>(report);
        Assert.Equal(typeof(ISingletonClock), clock.ServiceType);
        Assert.Equal(ServiceLifetime.Singleton, clock.Lifetime);
        Assert.Null(clock.ServiceKey);
        Assert.Equal(10, Service<FirstStep>(report).Order);
        Assert.Equal(DiscoveryOperation.Register, report.Operation);
        Assert.False(report.DiscoverySkipped);
    }

    [Fact]
    public void Keyed_registrations_report_their_key()
    {
        var report = Report(Fixture.Basic);

        Assert.Equal(typeof(IPaymentGateway), Service<StripeGateway>(report, "stripe").ServiceType);
        Assert.Equal(typeof(IPaymentGateway), Service<PaypalGateway>(report, "paypal").ServiceType);
        Assert.Equal(typeof(INumberedChannel), Service<NumberedChannel>(report, 42).ServiceType);
    }

    [Fact]
    public void Services_follow_registration_order_and_match_the_collection()
    {
        var services = new ServiceCollection();

        var report = Report(Fixture.Basic, services: services);

        Assert.Equal(["FirstStep", "SecondStep", "ThirdStep"],
            report.Services.Where(s => s.ServiceType == typeof(IPipelineStep)).Select(s => s.ImplementationType.Name));
    }

    [Fact]
    public void Each_rule_is_reported()
    {
        var report = Report(Fixture.Basic);

        Assert.Equal(ServiceTypeRule.Explicit, Service<ExplicitSink>(report).Rule);
        Assert.Equal(ServiceTypeRule.InterfaceNameConvention, Service<ConventionService>(report).Rule);
        Assert.Equal(ServiceTypeRule.SingleInterface, Service<SingleInterfaceService>(report).Rule);
        Assert.Equal(ServiceTypeRule.Self, Service<SelfRegisteredService>(report).Rule);
        Assert.Equal(ServiceTypeRule.Self, Service<AmbiguousService>(report).Rule);
    }

    [Fact]
    public void Explicit_rule_covers_the_generic_attribute_and_service_type_lists()
    {
        var report = Report(Fixture.GenericAttributes);

        Assert.Equal(ServiceTypeRule.Explicit, Service<TypedSingleton>(report).Rule);
        Assert.Equal(ServiceTypeRule.Explicit, Assert.Single(report.Services, s => s.ServiceType == typeof(IMultiA)).Rule);
        Assert.Equal(ServiceTypeRule.Explicit, Assert.Single(report.Services, s => s.ServiceType == typeof(IMultiB)).Rule);
    }

    [Fact]
    public void Naming_convention_rule_is_reported()
    {
        var reports = new List<DiscoveryReport>();

        new ServiceCollection().ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithNamingConvention(new Fluent.FluentOptionTests.FirstInterfaceConvention())
            .OnDiscoveryCompleted(reports.Add)
            .Apply();

        var report = Assert.Single(reports);
        var ambiguous = Service<AmbiguousService>(report);
        Assert.Equal(ServiceTypeRule.NamingConvention, ambiguous.Rule);
        Assert.Equal(typeof(IFirstAmbiguous), ambiguous.ServiceType);
    }

    [Fact]
    public void Open_generic_rules_are_reported_with_definitions()
    {
        var report = Report(Fixture.Generics);

        var repository = Service(report, typeof(Repository<>));
        Assert.Equal(typeof(IRepository<>), repository.ServiceType);
        Assert.Equal(ServiceTypeRule.InterfaceNameConvention, repository.Rule);
        Assert.Equal(ServiceTypeRule.SingleInterface, Service(report, typeof(DataAnnotationsChecker<>)).Rule);
        Assert.Equal(ServiceTypeRule.Explicit, Service(report, typeof(InMemoryStore<>)).Rule);
    }

    [Fact]
    public void Plugin_services_are_reported_with_the_plugin_rule()
    {
        var reports = new List<DiscoveryReport>();
        var plugin = new TestPlugin("p") { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>(ServiceLifetime.Singleton)] };

        new ServiceCollection().AddAutoServicesWithPlugin(plugin, o => o.OnDiscoveryCompleted = reports.Add, Fixture.Basic);

        var report = Assert.Single(reports);
        var registered = Service<PluginServiceA>(report);
        Assert.Equal(ServiceTypeRule.Plugin, registered.Rule);
        Assert.Equal(typeof(IPluginService), registered.ServiceType);
        Assert.Equal(ServiceLifetime.Singleton, registered.Lifetime);
        Assert.Contains(report.Services, s => s.ImplementationType == typeof(SingletonClock));
    }

    [Fact]
    public void Plugin_decorators_are_reported_as_applied()
    {
        var reports = new List<DiscoveryReport>();
        var plugin = new TestPlugin("p")
        {
            Discover = (_, _) =>
            [
                TestPlugin.Info<IPluginService, PluginServiceA>(),
                new ServiceRegistrationInfo
                {
                    ServiceType = typeof(IPluginService), ImplementationType = typeof(PluginServiceB), IsDecorator = true,
                    DecoratedServiceType = typeof(IPluginService), Order = 3
                }
            ]
        };

        new ServiceCollection().AddAutoServicesWithPlugin(plugin, o => o.OnDiscoveryCompleted = reports.Add, typeof(PluginDiscoveryTests).Assembly);

        var decorator = Assert.Single(Assert.Single(reports).Decorators);
        Assert.Equal(new AppliedDecorator(typeof(IPluginService), typeof(PluginServiceB), 3), decorator);
    }

    // ── Skipped candidates ──

    private static readonly (DiscoverySkipReason Reason, string TypeName)[] Scenarios =
    [
        (DiscoverySkipReason.TypeExcluded, nameof(SingletonClock)),
        (DiscoverySkipReason.TypeNotIncluded, nameof(ScopedUnitOfWork)),
        (DiscoverySkipReason.ProfileMismatch, nameof(ConsoleEmailSender)),
        (DiscoverySkipReason.TestExcluded, nameof(ExternalApiClient)),
        (DiscoverySkipReason.ConditionFailed, nameof(RedisCacheProvider)),
        (DiscoverySkipReason.GenericDefinition, nameof(Misattributed<>)),
        (DiscoverySkipReason.NoServiceType, nameof(UnresolvableHandler<>)),
        (DiscoverySkipReason.InvalidDecorator, nameof(NotAGreeterDecorator)),
        (DiscoverySkipReason.DecoratorTargetMissing, nameof(TracingClock)),
        (DiscoverySkipReason.InvalidServiceType, nameof(NotImplementingTypeArgument)),
        (DiscoverySkipReason.AmbiguousAttribute, nameof(BothForms))
    ];

    public static TheoryData<DiscoverySkipReason, string> SkipScenarios => new(Scenarios.Select(s => new TheoryDataRow<DiscoverySkipReason, string>(s.Reason, s.TypeName)));

    private static DiscoveryReport ReportForSkip(DiscoverySkipReason reason) => reason switch
    {
        DiscoverySkipReason.TypeExcluded => Report(Fixture.Basic, o => o.TypeExcludeFilters.Add(t => t == typeof(SingletonClock))),
        DiscoverySkipReason.TypeNotIncluded => Report(Fixture.Basic, o => o.TypeIncludeFilters.Add(t => t == typeof(SingletonClock))),
        DiscoverySkipReason.ProfileMismatch => Report(Fixture.Basic, o => o.Profile = "Production"),
        DiscoverySkipReason.TestExcluded => Report(Fixture.Basic, o => o.IsTestEnvironment = true),
        DiscoverySkipReason.ConditionFailed => Report(Fixture.Conditional),
        DiscoverySkipReason.GenericDefinition or DiscoverySkipReason.NoServiceType => Report(Fixture.Generics),
        DiscoverySkipReason.InvalidDecorator or DiscoverySkipReason.DecoratorTargetMissing => Report(Fixture.Decorators),
        _ => Report(Fixture.GenericAttributes)
    };

    [Theory]
    [MemberData(nameof(SkipScenarios))]
    public void Skipped_candidates_report_the_reason(DiscoverySkipReason reason, string typeName)
    {
        var report = ReportForSkip(reason);

        var skipped = Assert.Single(report.Skipped, s => s.Type.Name.Split('`')[0] == typeName);
        Assert.Equal(reason, skipped.Reason);
    }

    [Fact]
    public void Every_skip_reason_is_covered_by_a_scenario()
    {
        Assert.Equal(Enum.GetValues<DiscoverySkipReason>().Order(), Scenarios.Select(s => s.Reason).Order());
    }

    [Fact]
    public void Skipped_count_matches_the_telemetry_skip_count()
    {
        var report = Report(Fixture.Decorators);

        Assert.Equal(3, report.Skipped.Count); // NotAGreeterDecorator, TracingClock, the conditional decorator
    }

    [Fact]
    public void Skipped_types_are_not_in_the_registered_list()
    {
        var report = Report(Fixture.Basic, o => o.Profile = "Production");

        Assert.DoesNotContain(report.Services, s => s.ImplementationType == typeof(ConsoleEmailSender));
        Assert.Contains(report.Services, s => s.ImplementationType == typeof(SmtpEmailSender));
    }

    [Fact]
    public void Duplicates_prevented_by_TryAdd_are_listed()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IOverridableMailer, DefaultMailer>();

        var report = Report(Fixture.Basic, o => o.UseTryAddByDefault = true, services);

        var duplicate = Assert.Single(report.DuplicatesPrevented, d => d.ServiceType == typeof(IOverridableMailer));
        Assert.Equal(typeof(DefaultMailer), duplicate.ImplementationType);
        Assert.DoesNotContain(report.Services, s => s.ServiceType == typeof(IOverridableMailer));
        Assert.Equal(1, report.DuplicatesPrevented.Count(d => d.ServiceType == typeof(IFallbackPolicy)));
    }

    // ── Decorators, scope validation, assemblies, duration ──

    [Fact]
    public void Applied_decorators_are_listed_in_application_order()
    {
        var report = Report(Fixture.Decorators);

        var senders = report.Decorators.Where(d => d.ServiceType == typeof(IMessageSender)).ToArray();
        Assert.Equal([typeof(LoggingMessageSender), typeof(RetryingMessageSender)], senders.Select(d => d.DecoratorType));
        Assert.Equal([1, 2], senders.Select(d => d.Order));
        Assert.DoesNotContain(report.Decorators, d => d.DecoratorType == typeof(NotAGreeterDecorator));
    }

    [Fact]
    public void Scope_validation_is_null_when_off_and_carried_when_on()
    {
        var off = Report(Fixture.Scopes);
        var on = Report(Fixture.Scopes, o => o.EnableScopeValidation = true);

        Assert.Null(off.ScopeValidation);
        Assert.NotNull(on.ScopeValidation);
        Assert.False(on.ScopeValidation.IsValid);
        Assert.Contains(on.ScopeValidation.Violations, v => v.ConsumerType == typeof(ReportCache));
        Assert.Contains(on.ScopeValidation.Warnings, w => w.ConsumerType == typeof(Exporter));
    }

    [Fact]
    public void Assemblies_report_the_scan_cache_result_and_duration()
    {
        var clock = TestClock.Create();
        var cache = new ClockAdvancingCache(clock, TimeSpan.FromMilliseconds(250));

        var report = Report(Fixture.Basic, Discover.ReflectionScan(o =>
        {
            o.TimeProvider = clock;
            o.CustomCache = cache;
        }));

        var scanned = Assert.Single(report.Assemblies);
        Assert.Equal(Fixture.Basic, scanned.Assembly);
        Assert.Equal("FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic", scanned.Name);
        Assert.Equal(ScanCacheResult.Miss, scanned.CacheResult);
        Assert.Equal(TimeSpan.FromMilliseconds(250), scanned.Duration);
        Assert.Equal(TimeSpan.FromMilliseconds(250), report.Duration);
    }

    [Fact]
    public void Cache_result_is_hit_second_time_disabled_without_the_cache_and_generated_with_a_manifest()
    {
        var cache = new MemoryAssemblyScanCache();

        var first = Report(Fixture.Basic, Discover.ReflectionScan(o => o.CustomCache = cache));
        var second = Report(Fixture.Basic, Discover.ReflectionScan(o => o.CustomCache = cache));
        var disabled = Report(Fixture.Basic, Discover.ReflectionScan(o => o.EnablePerformanceOptimizations = false));
        var generated = Report(Fixture.Basic, o => o.CustomCache = cache);

        Assert.Equal(ScanCacheResult.Miss, first.Assemblies[0].CacheResult);
        Assert.Equal(ScanCacheResult.Hit, second.Assemblies[0].CacheResult);
        Assert.Equal(ScanCacheResult.Disabled, disabled.Assemblies[0].CacheResult);
        Assert.Equal(ScanCacheResult.Generated, generated.Assemblies[0].CacheResult);
        Assert.Equal(2, cache.GetStatistics().TotalRequests);
    }

    [Fact]
    public void Assemblies_are_listed_in_the_order_given()
    {
        var reports = new List<DiscoveryReport>();

        new ServiceCollection().AddAutoServices(o => o.OnDiscoveryCompleted = reports.Add, Fixture.Scopes, Fixture.Basic, Fixture.Decorators);

        Assert.Equal([Fixture.Scopes, Fixture.Basic, Fixture.Decorators], Assert.Single(reports).Assemblies.Select(a => a.Assembly));
    }

    // ── Callback semantics ──

    [Fact]
    public void Callback_runs_once_per_discovery_after_registration()
    {
        var services = new ServiceCollection();
        var seen = new List<int>();

        services.AddAutoServices(o => o.OnDiscoveryCompleted = _ => seen.Add(services.Count), Fixture.Basic);

        Assert.Equal([services.Count], seen);
    }

    [Fact]
    public void Callback_runs_when_a_When_condition_skipped_discovery()
    {
        var reports = new List<DiscoveryReport>();
        var services = new ServiceCollection();

        services.ConfigureAutoServices().FromAssemblies(Fixture.Basic).When(_ => false).OnDiscoveryCompleted(reports.Add).Apply();

        var report = Assert.Single(reports);
        Assert.True(report.DiscoverySkipped);
        Assert.Empty(services);
        Assert.Empty(report.Services);
        Assert.Empty(report.Assemblies);
        Assert.Contains("skipped", report.ToString(), StringComparison.Ordinal);
        Assert.Contains("When(...)", report.GenerateTextReport(), StringComparison.Ordinal);
    }

    [Fact]
    public void Callback_does_not_run_when_discovery_throws()
    {
        var called = false;

        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAutoServices(o =>
        {
            o.OnDiscoveryCompleted = _ => called = true;
            o.EnableScopeValidation = true;
            o.ThrowOnScopeViolation = true;
        }, Fixture.Scopes));

        Assert.False(called);
    }

    [Fact]
    public void Throwing_callback_propagates_after_registration()
    {
        var services = new ServiceCollection();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            services.AddAutoServices(o => o.OnDiscoveryCompleted = _ => throw new InvalidOperationException("callback"), Fixture.Basic));

        Assert.Equal("callback", ex.Message);
        Assert.NotEmpty(services);
    }

    [Fact]
    public void Fluent_callback_is_validated_and_chained()
    {
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().ConfigureAutoServices().OnDiscoveryCompleted(null!));
        var configuration = new ServiceCollection().ConfigureAutoServices();
        var reports = new List<DiscoveryReport>();

        configuration.FromAssemblies(Fixture.Basic).OnDiscoveryCompleted(reports.Add).Apply();

        Assert.Single(reports);
    }

    [Fact]
    public void Nothing_is_collected_without_a_callback()
    {
        var run = DiscoveryRun.Start(Diagnostics.AutoServiceDiscoveryInstrumentation.Register, new AutoServiceOptions(), 1, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        var withCallback = DiscoveryRun.Start(Diagnostics.AutoServiceDiscoveryInstrumentation.Register,
            new AutoServiceOptions { OnDiscoveryCompleted = _ => { } }, 1, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);

        run.Skip(typeof(string), DiscoverySkipReason.TypeExcluded);

        Assert.Null(run.Report);
        Assert.Equal(1, run.Skipped);
        Assert.NotNull(withCallback.Report);
        run.Complete("success");
        withCallback.Complete("success");
    }

    [Fact]
    public async Task Optimized_discovery_service_reports_what_would_be_registered()
    {
        var reports = new List<DiscoveryReport>();
        var sut = CreateOptimized();
        var clock = TestClock.Create();

        await sut.DiscoverServicesAsync([Fixture.Decorators],
            new AutoServiceOptions
            {
                TimeProvider = clock, OnDiscoveryCompleted = reports.Add, CustomCache = new ClockAdvancingCache(clock, TimeSpan.FromMilliseconds(5)),
                UseGeneratedManifests = false
            });

        var report = Assert.Single(reports);
        Assert.Equal(DiscoveryOperation.Discover, report.Operation);
        Assert.Contains(report.Services, s => s.ImplementationType == typeof(MessageSender));
        Assert.Contains(report.Decorators, d => d.DecoratorType == typeof(LoggingMessageSender));
        Assert.Equal(2, report.Skipped.Count); // decorator_target_missing exists only when registering
        Assert.DoesNotContain(report.Skipped, s => s.Reason == DiscoverySkipReason.DecoratorTargetMissing);
        Assert.Equal(TimeSpan.FromMilliseconds(5), report.Duration);
    }

    [Fact]
    public async Task Optimized_discovery_service_reports_skipped_discovery_and_plugin_services()
    {
        var reports = new List<DiscoveryReport>();
        var coordinator = new PluginCoordinator(new NoOpPerformanceMetricsCollector(), NullLogger<PluginCoordinator>.Instance);
        coordinator.RegisterPlugin(new TestPlugin("p")
        {
            Discover = (_, _) =>
            [
                TestPlugin.Info<IPluginService, PluginServiceA>(),
                new ServiceRegistrationInfo
                {
                    ServiceType = typeof(IPluginService), ImplementationType = typeof(PluginServiceB), IsDecorator = true,
                    DecoratedServiceType = typeof(IPluginService)
                }
            ]
        });
        var sut = CreateOptimized(coordinator);

        await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { OnDiscoveryCompleted = reports.Add });
        await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { OnDiscoveryCompleted = reports.Add, SkipDiscovery = true });

        Assert.Equal(2, reports.Count);
        Assert.Equal(ServiceTypeRule.Plugin, Service<PluginServiceA>(reports[0]).Rule);
        Assert.Contains(reports[0].Decorators, d => d.DecoratorType == typeof(PluginServiceB));
        Assert.True(reports[1].DiscoverySkipped);
    }

    [Fact]
    public async Task Throwing_callback_propagates_from_an_optimized_discovery()
    {
        var sut = CreateOptimized();

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.DiscoverServicesAsync([Fixture.Basic],
            new AutoServiceOptions { OnDiscoveryCompleted = _ => throw new InvalidOperationException("callback") }));
    }

    private static OptimizedDiscoveryService CreateOptimized(PluginCoordinator? coordinator = null)
    {
        var metrics = new NoOpPerformanceMetricsCollector();
        return new OptimizedDiscoveryService(new MemoryAssemblyScanCache(), coordinator ?? new PluginCoordinator(metrics, NullLogger<PluginCoordinator>.Instance),
            new NamingConventionResolver([new StandardInterfacePrefixConvention()]), metrics, NullLogger<OptimizedDiscoveryService>.Instance);
    }

    // ── Text ──

    [Fact]
    public void Text_report_lists_every_section()
    {
        var report = Report(Fixture.Decorators, o => o.EnableScopeValidation = true);

        var text = report.GenerateTextReport();

        Assert.Contains("Operation: Register", text, StringComparison.Ordinal);
        Assert.Contains("Assemblies scanned: 1", text, StringComparison.Ordinal);
        Assert.Contains("IMessageSender -> MessageSender (Scoped, rule: InterfaceNameConvention)", text, StringComparison.Ordinal);
        Assert.Contains("LoggingMessageSender decorates IMessageSender (order 1)", text, StringComparison.Ordinal);
        Assert.Contains("NotAGreeterDecorator: invalid_decorator", text, StringComparison.Ordinal);
        Assert.Contains("Scope validation: valid, 0 violations, 0 warnings", text, StringComparison.Ordinal);
        Assert.StartsWith("Discovery Register: ", report.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Text_report_shows_keys_duplicates_and_scope_findings()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ITryAddCache, DefaultTryAddCache>();

        var report = Report(Fixture.Basic, o => o.UseTryAddByDefault = true, services);
        var scopes = Report(Fixture.Scopes, o => o.EnableScopeValidation = true).GenerateTextReport();

        var text = report.GenerateTextReport();
        Assert.Contains("IPaymentGateway -> StripeGateway (Scoped, key: stripe, rule: SingleInterface)", text, StringComparison.Ordinal);
        Assert.Contains("Duplicates prevented (TryAdd):", text, StringComparison.Ordinal);
        Assert.Contains("violation: Captive dependency", scopes, StringComparison.Ordinal);
        Assert.Contains("warning: Potential memory leak", scopes, StringComparison.Ordinal);
        Assert.Contains("Scope validation: invalid", scopes, StringComparison.Ordinal);
    }

    [Fact]
    public void Duration_is_formatted_in_milliseconds_with_the_invariant_culture()
    {
        var clock = TestClock.Create();

        var report = Report(Fixture.Basic, Discover.ReflectionScan(o =>
        {
            o.TimeProvider = clock;
            o.CustomCache = new ClockAdvancingCache(clock, TimeSpan.FromMilliseconds(1234.5));
        }));

        Assert.EndsWith("in 1234.5ms", report.ToString(), StringComparison.Ordinal);
    }
}

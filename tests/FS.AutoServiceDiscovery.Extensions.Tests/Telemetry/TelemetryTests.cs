using System.Diagnostics;
using System.Diagnostics.Metrics;
using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Diagnostics;
using FS.AutoServiceDiscovery.Extensions.Performance;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using FS.AutoServiceDiscovery.Extensions.Tests.Plugins;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Telemetry;

/// <summary>
/// Spans and metrics of discovery. Each test captures only its own trace and its own meter factory, so they run in
/// parallel with everything else; durations come from a fake clock and are exact.
/// </summary>
public sealed class TelemetryTests
{
    private const string P = "fs.auto_service_discovery.";
    private const string DiscoveryDuration = P + "discovery.duration";
    private const string ScanDuration = P + "assembly.scan.duration";
    private const string CacheLookups = P + "cache.lookups";
    private const string Registered = P + "services.registered";
    private const string Skipped = P + "services.skipped";
    private const string PluginDuration = P + "plugin.duration";

    private static readonly TimeSpan ScanTime = TimeSpan.FromMilliseconds(250);

    private static object? Tag(Activity activity, string key) => activity.GetTagItem(key);

    private static IServiceCollection Register(TelemetryCapture capture, Action<AutoServiceOptions>? configure, params Assembly[] assemblies)
    {
        var services = new ServiceCollection();
        services.AddAutoServices(o =>
        {
            o.MeterFactory = capture.Meters;
            configure?.Invoke(o);
        }, assemblies);
        return services;
    }

    [Fact]
    public void Names_are_public_constants_and_versions_follow_the_assembly()
    {
        Assert.Equal("FS.AutoServiceDiscovery", AutoServiceDiscoveryTelemetry.ActivitySourceName);
        Assert.Equal("FS.AutoServiceDiscovery", AutoServiceDiscoveryTelemetry.MeterName);

        var version = typeof(AutoServiceDiscoveryTelemetry).Assembly.GetName().Version!.ToString();
        Assert.Equal(version, AutoServiceDiscoveryInstrumentation.Source.Version);
        Assert.Equal(version, AutoServiceDiscoveryInstrumentation.Default.Meter.Version);
        Assert.Equal(AutoServiceDiscoveryTelemetry.MeterName, AutoServiceDiscoveryInstrumentation.Default.Meter.Name);
    }

    [Fact]
    public void Registration_emits_a_discover_span_with_a_child_scan_and_exact_durations()
    {
        using var capture = new TelemetryCapture();
        var clock = TestClock.Create();

        var services = Register(capture, Discover.ReflectionScan(o =>
        {
            o.TimeProvider = clock;
            o.CustomCache = new ClockAdvancingCache(clock, ScanTime);
        }), Fixture.Basic);

        var discover = capture.Span("discover");
        Assert.Equal(ActivityKind.Internal, discover.Kind);
        Assert.Equal(ActivityStatusCode.Unset, discover.Status);
        Assert.Equal(capture.Parent.SpanId, discover.ParentSpanId);
        Assert.Equal("register", Tag(discover, P + "operation"));
        Assert.Equal(1, Tag(discover, P + "assembly_count"));
        Assert.Equal("success", Tag(discover, P + "outcome"));
        Assert.Null(Tag(discover, "error.type"));
        Assert.Equal(capture.MeasurementsOf(Registered).Count, Tag(discover, P + "registered_count"));
        Assert.Equal(capture.MeasurementsOf(Skipped).Count, Tag(discover, P + "skipped_count"));
        Assert.Equal(0, Tag(discover, P + "decorator_count"));
        Assert.True((int)Tag(discover, P + "discovered_count")! > 0);
        Assert.True((int)Tag(discover, P + "registered_count")! > 0);
        Assert.NotEmpty(services);

        var scan = capture.Span("scan " + Fixture.Basic.GetName().Name);
        Assert.Equal(discover.SpanId, scan.ParentSpanId);
        Assert.Equal(ActivityKind.Internal, scan.Kind);
        Assert.Equal(Fixture.Basic.GetName().Name, Tag(scan, P + "assembly"));
        Assert.Equal("miss", Tag(scan, P + "cache.result"));
        Assert.True((int)Tag(scan, P + "candidate_count")! > 0);
        Assert.Equal("success", Tag(scan, P + "outcome"));

        var duration = Assert.Single(capture.MeasurementsOf(DiscoveryDuration));
        Assert.Equal(0.25, duration.Value);
        Assert.Equal("s", duration.Unit);
        Assert.Equal(new Dictionary<string, object?> { [P + "operation"] = "register", [P + "outcome"] = "success" }, duration.Tags);

        var scanDuration = Assert.Single(capture.MeasurementsOf(ScanDuration));
        Assert.Equal(0.25, scanDuration.Value);
        Assert.Equal("s", scanDuration.Unit);
        Assert.Equal(new Dictionary<string, object?> { [P + "assembly"] = Fixture.Basic.GetName().Name, [P + "cache.result"] = "miss" },
            scanDuration.Tags);

        var lookup = Assert.Single(capture.MeasurementsOf(CacheLookups));
        Assert.Equal(("{lookup}", 1.0, "miss"), (lookup.Unit, lookup.Value, lookup.Tags[P + "cache.result"]));
    }

    [Fact]
    public void Cache_hits_disabled_caches_and_generated_manifests_are_tagged()
    {
        using var capture = new TelemetryCapture();
        var cache = new MemoryAssemblyScanCache();

        Register(capture, Discover.ReflectionScan(o => o.CustomCache = cache), Fixture.Basic);
        Register(capture, Discover.ReflectionScan(o => o.CustomCache = cache), Fixture.Basic);
        Register(capture, Discover.ReflectionScan(o => o.EnablePerformanceOptimizations = false), Fixture.Basic);
        Register(capture, o => o.CustomCache = cache, Fixture.Basic);

        Assert.Equal(["miss", "hit", "disabled", "generated"],
            capture.MeasurementsOf(ScanDuration).Select(m => m.Tags[P + "cache.result"]));
        // The manifest is read without consulting the cache: no lookup is counted for it.
        Assert.Equal(["miss", "hit"], capture.MeasurementsOf(CacheLookups).Select(m => m.Tags[P + "cache.result"]));
        Assert.Equal(["miss", "hit", "disabled", "generated"],
            capture.Activities.Where(a => a.DisplayName.StartsWith("scan ", StringComparison.Ordinal)).Select(a => Tag(a, P + "cache.result")));
    }

    [Fact]
    public void Registered_services_are_tagged_with_lifetime_key_and_open_generic()
    {
        using var capture = new TelemetryCapture();

        Register(capture, null, Fixture.Basic);
        Register(capture, null, Fixture.Generics);

        var registered = capture.MeasurementsOf(Registered);
        Assert.All(registered, m => Assert.Equal(("{service}", 1.0), (m.Unit, m.Value)));
        var tags = registered.Select(m => (m.Tags[P + "service.lifetime"], m.Tags[P + "service.keyed"], m.Tags[P + "service.open_generic"])).ToHashSet();
        Assert.Contains(("singleton", false, false), tags);
        Assert.Contains(("scoped", false, false), tags);
        Assert.Contains(("transient", false, false), tags);
        Assert.Contains(("scoped", true, false), tags); // [ServiceRegistration(ServiceKey = "stripe")]
        Assert.Contains(("scoped", false, true), tags); // Repository<T>
        Assert.Contains(("singleton", true, false), tags); // KeyedSharedStore
    }

    [Fact]
    public void Every_skip_reason_is_counted()
    {
        using var capture = new TelemetryCapture();

        Register(capture, o => { o.Profile = "Staging"; o.IsTestEnvironment = true; o.TypeExcludeFilters.Add(t => t == typeof(SingletonClock)); }, Fixture.Basic);
        Register(capture, o => o.TypeIncludeFilters.Add(t => t == typeof(SingletonClock)), Fixture.Basic);
        Register(capture, o => o.Profile = "Staging", Fixture.Generics);
        Register(capture, null, Fixture.Decorators);

        var reasons = capture.MeasurementsOf(Skipped).Select(m => (string)m.Tags[P + "skip.reason"]!).ToHashSet();
        Assert.Equal(new HashSet<string>
        {
            "type_excluded", "type_not_included", "profile_mismatch", "test_excluded", "condition_failed",
            "generic_definition", "no_service_type", "invalid_decorator", "decorator_target_missing"
        }, reasons);
        Assert.All(capture.MeasurementsOf(Skipped), m => Assert.Equal("{service}", m.Unit));
        var decoratorRun = capture.Activities.Where(a => a.DisplayName == "discover").Last();
        Assert.Equal(3, Tag(decoratorRun, P + "skipped_count")); // NotAGreeterDecorator, TracingClock, the conditional decorator
    }

    [Fact]
    public void Decorators_duplicates_and_scope_findings_are_counted()
    {
        using var capture = new TelemetryCapture();
        var clock = TestClock.Create();
        var services = new ServiceCollection();

        Register(capture, null, Fixture.Decorators);
        services.AddAutoServices(o => { o.MeterFactory = capture.Meters; o.UseTryAddByDefault = true; }, Fixture.Basic);
        var firstCount = services.Count;
        services.AddAutoServices(o => { o.MeterFactory = capture.Meters; o.UseTryAddByDefault = true; }, Fixture.Basic);
        Register(capture, o => { o.EnableScopeValidation = true; o.TimeProvider = clock; }, Fixture.Scopes);

        var decorators = capture.MeasurementsOf(P + "decorators.applied");
        Assert.NotEmpty(decorators);
        Assert.All(decorators, m => Assert.Equal(("{decorator}", 1.0), (m.Unit, m.Value)));
        Assert.Equal(decorators.Count, Tag(capture.Activities.First(a => a.DisplayName == "discover"), P + "decorator_count"));

        Assert.Equal(firstCount, services.Count);
        var duplicates = capture.MeasurementsOf(P + "services.duplicates_prevented");
        Assert.NotEmpty(duplicates);
        Assert.All(duplicates, m => Assert.Equal("{service}", m.Unit));
        Assert.Equal(0, Tag(capture.Activities.Where(a => a.DisplayName == "discover").ElementAt(2), P + "registered_count"));

        var violations = Assert.Single(capture.MeasurementsOf(P + "scope.violations"));
        Assert.Equal("{violation}", violations.Unit);
        Assert.True(violations.Value > 0);
        Assert.Equal("{warning}", Assert.Single(capture.MeasurementsOf(P + "scope.warnings")).Unit);
        var validation = Assert.Single(capture.MeasurementsOf(P + "scope_validation.duration"));
        Assert.Equal(("s", 0.0), (validation.Unit, validation.Value));
    }

    [Fact]
    public void Failed_discovery_marks_the_span_as_error_and_records_the_error_type()
    {
        using var capture = new TelemetryCapture();

        Assert.Throws<ArgumentOutOfRangeException>(() => Register(capture, o => o.MaxDegreeOfParallelism = 0, Fixture.Basic));

        var discover = capture.Span("discover");
        Assert.Equal(ActivityStatusCode.Error, discover.Status);
        Assert.Equal("error", Tag(discover, P + "outcome"));
        Assert.Equal("System.ArgumentOutOfRangeException", Tag(discover, "error.type"));
        var exception = Assert.Single(discover.Events);
        Assert.Equal("exception", exception.Name);
        Assert.Contains(exception.Tags, t => t is { Key: "exception.type", Value: "System.ArgumentOutOfRangeException" });

        var duration = Assert.Single(capture.MeasurementsOf(DiscoveryDuration));
        Assert.Equal("error", duration.Tags[P + "outcome"]);
        Assert.Equal("System.ArgumentOutOfRangeException", duration.Tags["error.type"]);
    }

    [Fact]
    public void Failed_assembly_scan_marks_the_scan_span_as_error_and_records_no_scan_duration()
    {
        using var capture = new TelemetryCapture();

        Assert.Throws<NotSupportedException>(() => Register(capture, o => o.EnablePerformanceOptimizations = false,
            new ThrowingAssembly("Broken", new NotSupportedException("no types"))));

        var scan = capture.Span("scan Broken");
        Assert.Equal(ActivityStatusCode.Error, scan.Status);
        Assert.Equal("no types", scan.StatusDescription);
        Assert.Equal("System.NotSupportedException", Tag(scan, "error.type"));
        Assert.Equal("error", Tag(capture.Span("discover"), P + "outcome"));
        Assert.Empty(capture.MeasurementsOf(ScanDuration));
    }

    [Fact]
    public void Unsatisfied_fluent_condition_is_reported_as_skipped()
    {
        using var capture = new TelemetryCapture();

        new ServiceCollection().ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .WithMeterFactory(capture.Meters)
            .When(_ => false)
            .Apply();

        var discover = capture.Span("discover");
        Assert.Equal("skipped", Tag(discover, P + "outcome"));
        Assert.Equal(ActivityStatusCode.Unset, discover.Status);
        Assert.Equal("skipped", Assert.Single(capture.MeasurementsOf(DiscoveryDuration)).Tags[P + "outcome"]);
        Assert.DoesNotContain(capture.Activities, a => a.DisplayName.StartsWith("scan ", StringComparison.Ordinal));
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().ConfigureAutoServices().WithMeterFactory(null!));
    }

    [Fact]
    public void Parallel_scans_are_children_of_the_discover_span()
    {
        using var capture = new TelemetryCapture();
        Assembly[] all = [Fixture.Basic, Fixture.Generics, Fixture.Decorators, Fixture.Conditional, Fixture.Scopes];

        Register(capture, o => { o.EnableParallelProcessing = true; o.MaxDegreeOfParallelism = 4; }, all);

        var discover = capture.Span("discover");
        var scans = capture.Activities.Where(a => a.DisplayName.StartsWith("scan ", StringComparison.Ordinal)).ToList();
        Assert.Equal(all.Select(a => "scan " + a.GetName().Name).Order(), scans.Select(s => s.DisplayName).Order());
        Assert.All(scans, s => Assert.Equal(discover.SpanId, s.ParentSpanId));
        Assert.Equal(5, Tag(discover, P + "assembly_count"));
        Assert.Equal(5, capture.MeasurementsOf(ScanDuration).Count);
    }

    [Fact]
    public void Unrecorded_spans_get_no_tags_but_keep_their_status()
    {
        using var capture = new TelemetryCapture(ActivitySamplingResult.PropagationData);

        Register(capture, null, Fixture.Basic);
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAutoServicesWithPlugin(
            new TestPlugin("propagation-only") { Discover = (_, _) => throw new InvalidOperationException("boom") },
            o => o.MeterFactory = capture.Meters, Fixture.Basic));

        Assert.NotEmpty(capture.Activities);
        Assert.All(capture.Activities, a => Assert.Empty(a.TagObjects));
        Assert.Equal(ActivityStatusCode.Error, capture.Activities.Last(a => a.DisplayName == "discover").Status);
    }

    // ---- plugins ----

    [Fact]
    public void Plugins_get_a_child_span_and_an_exact_duration()
    {
        using var capture = new TelemetryCapture();
        var clock = TestClock.Create();
        var plugin = AdvancingPlugin("timed", clock, [TestPlugin.Info<IPluginService, PluginServiceA>()]);

        new ServiceCollection().AddAutoServicesWithPlugin(plugin, o =>
        {
            o.MeterFactory = capture.Meters;
            o.TimeProvider = clock;
            o.EnablePerformanceOptimizations = false;
        }, Fixture.Basic);

        var discover = capture.Span("discover");
        var span = capture.Span("plugin timed");
        Assert.Equal(discover.SpanId, span.ParentSpanId);
        Assert.Equal("timed", Tag(span, P + "plugin.name"));
        Assert.Equal(1, Tag(span, P + "discovered_count"));
        Assert.Equal("success", Tag(span, P + "outcome"));

        var duration = Assert.Single(capture.MeasurementsOf(PluginDuration));
        Assert.Equal(("s", 0.25), (duration.Unit, duration.Value));
        Assert.Equal(new Dictionary<string, object?> { [P + "plugin.name"] = "timed", [P + "outcome"] = "success" }, duration.Tags);
        Assert.Equal(0.25, Assert.Single(capture.MeasurementsOf(DiscoveryDuration)).Value);
    }

    [Fact]
    public void Failing_and_invalid_plugins_are_reported_and_fail_discovery()
    {
        using var capture = new TelemetryCapture();

        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAutoServicesWithPlugin(
            new TestPlugin("thrower") { Discover = (_, _) => throw new FormatException("bad") },
            o => o.MeterFactory = capture.Meters, Fixture.Basic));
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAutoServicesWithPlugin(
            new TestPlugin("rejecter") { Validate = (_, _) => PluginValidationResult.Failure("nope") },
            o => o.MeterFactory = capture.Meters, Fixture.Basic));

        var thrower = capture.Span("plugin thrower");
        Assert.Equal(("error", "System.FormatException", ActivityStatusCode.Error),
            (Tag(thrower, P + "outcome"), Tag(thrower, "error.type"), thrower.Status));
        var rejecter = capture.Span("plugin rejecter");
        Assert.Equal(("invalid", null, ActivityStatusCode.Error), (Tag(rejecter, P + "outcome"), Tag(rejecter, "error.type"), rejecter.Status));

        var durations = capture.MeasurementsOf(PluginDuration);
        Assert.Contains(durations, m => m.Tags[P + "outcome"] as string == "error" && m.Tags["error.type"] as string == "System.FormatException");
        Assert.Contains(durations, m => m.Tags[P + "outcome"] as string == "invalid" && !m.Tags.ContainsKey("error.type"));
        Assert.All(capture.MeasurementsOf(DiscoveryDuration), m => Assert.Equal("System.InvalidOperationException", m.Tags["error.type"]));
    }

    [Fact]
    public void Plugin_coordinator_uses_the_container_meter_factory_and_clock()
    {
        using var capture = new TelemetryCapture();
        var clock = TestClock.Create();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IMeterFactory>(capture.Meters);
        services.AddSingleton<TimeProvider>(clock);
        services.AddAutoDiscoveryInfrastructure();
        using var provider = services.BuildStrict();
        var coordinator = provider.GetRequiredService<IPluginCoordinator>();
        coordinator.RegisterPlugin(AdvancingPlugin("ok", clock, []));
        coordinator.RegisterPlugin(new TestPlugin("bad") { Discover = (_, _) => throw new FormatException("bad") });
        coordinator.RegisterPlugin(new TestPlugin("invalid") { Validate = (_, _) => PluginValidationResult.Failure("nope") });
        coordinator.RegisterPlugin(new TestPlugin("idle") { CanProcess = _ => false });

        coordinator.ExecutePlugins([Fixture.Basic], new AutoServiceOptions());

        Assert.All(capture.Activities, a => Assert.Equal(capture.Parent.SpanId, a.ParentSpanId));
        Assert.Equal(["bad:error", "idle:success", "invalid:invalid", "ok:success"],
            capture.MeasurementsOf(PluginDuration).Select(m => $"{m.Tags[P + "plugin.name"]}:{m.Tags[P + "outcome"]}").Order());
        Assert.Equal(0.25, capture.MeasurementsOf(PluginDuration).Single(m => (string)m.Tags[P + "plugin.name"]! == "ok").Value);
        Assert.Equal(ActivityStatusCode.Error, capture.Span("plugin bad").Status);
        Assert.Equal("System.FormatException", Tag(capture.Span("plugin bad"), "error.type"));
    }

    [Fact]
    public async Task Optimized_discovery_reports_a_discover_operation_with_plugin_children()
    {
        using var capture = new TelemetryCapture();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IMeterFactory>(capture.Meters);
        services.AddAutoDiscoveryInfrastructure(o => o.PluginInstances.Add(new TestPlugin("listed")));
        using var provider = services.BuildStrict();
        var coordinator = provider.GetRequiredService<IPluginCoordinator>();
        var sut = new OptimizedDiscoveryService(new MemoryAssemblyScanCache(), coordinator, provider.GetRequiredService<Architecture.Conventions.INamingConventionResolver>(),
            new NoOpPerformanceMetricsCollector(), NullLogger<OptimizedDiscoveryService>.Instance, meterFactory: capture.Meters);
        coordinator.RegisterPlugin(new TestPlugin("child") { Discover = (_, _) => [TestPlugin.Info<IPluginService, PluginServiceA>()] });

        var result = await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions());
        await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { SkipDiscovery = true });
        await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { MaxDegreeOfParallelism = 0 });

        var discovers = capture.Activities.Where(a => a.DisplayName == "discover").ToList();
        Assert.Equal(3, discovers.Count);
        Assert.All(discovers, d => Assert.Equal("discover", Tag(d, P + "operation")));
        Assert.Equal(result.AllDiscoveredServices.Count, Tag(discovers[0], P + "discovered_count"));
        Assert.Null(Tag(discovers[0], P + "registered_count"));
        Assert.Equal(["success", "skipped", "error"], discovers.Select(d => Tag(d, P + "outcome")));
        Assert.Equal(discovers[0].SpanId, capture.Span("plugin child").ParentSpanId);
        Assert.Equal(["success", "skipped", "error"],
            capture.MeasurementsOf(DiscoveryDuration).Select(m => m.Tags[P + "outcome"]));
        Assert.All(capture.MeasurementsOf(DiscoveryDuration), m => Assert.Equal("discover", m.Tags[P + "operation"]));
    }

    [Fact]
    public async Task Options_meter_factory_wins_over_the_service_meter_factory()
    {
        using var capture = new TelemetryCapture();
        using var other = new TestMeterFactory();
        var sut = new OptimizedDiscoveryService(new MemoryAssemblyScanCache(),
            new PluginCoordinator(new NoOpPerformanceMetricsCollector(), NullLogger<PluginCoordinator>.Instance),
            new Architecture.Conventions.NamingConventionResolver([]), new NoOpPerformanceMetricsCollector(),
            NullLogger<OptimizedDiscoveryService>.Instance, meterFactory: other);

        await sut.DiscoverServicesAsync([Fixture.Basic], new AutoServiceOptions { MeterFactory = capture.Meters });

        Assert.Single(capture.MeasurementsOf(DiscoveryDuration));
        Assert.Same(AutoServiceDiscoveryInstrumentation.For(capture.Meters), AutoServiceDiscoveryInstrumentation.For(capture.Meters));
        Assert.NotSame(AutoServiceDiscoveryInstrumentation.For(capture.Meters), AutoServiceDiscoveryInstrumentation.For(other));
        Assert.Same(AutoServiceDiscoveryInstrumentation.Default, AutoServiceDiscoveryInstrumentation.For(null));
    }

    [Fact]
    public void Without_a_meter_factory_metrics_go_to_the_static_meter()
    {
        const string pluginName = "static-meter-probe";
        var measured = new List<double>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (ReferenceEquals(instrument.Meter, AutoServiceDiscoveryInstrumentation.Default.Meter)) l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag is { Key: P + "plugin.name", Value: pluginName })
                    lock (measured) measured.Add(value);
            }
        });
        listener.Start();
        var clock = TestClock.Create();

        new ServiceCollection().AddAutoServicesWithPlugin(AdvancingPlugin(pluginName, clock, []), o => o.TimeProvider = clock, Fixture.Basic);

        Assert.Equal([0.25], measured);
    }

    private static TestPlugin AdvancingPlugin(string name, FakeTimeProvider clock, ServiceRegistrationInfo[] found) => new(name)
    {
        Discover = (_, _) =>
        {
            clock.Advance(ScanTime);
            return found;
        }
    };

    /// <summary>An assembly whose <see cref="GetTypes"/> throws the given exception.</summary>
    private sealed class ThrowingAssembly(string name, Exception error) : Assembly
    {
        public override string FullName => name;

        public override AssemblyName GetName(bool copiedName) => new(name);

        public override Type[] GetTypes() => throw error;
    }
}

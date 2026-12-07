using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions.Diagnostics;

/// <summary>
/// The <see cref="ActivitySource"/>, <see cref="Meter"/> and instruments behind <see cref="AutoServiceDiscoveryTelemetry"/>.
/// One instance per meter: <see cref="Default"/> on the static meter, one per <see cref="IMeterFactory"/> otherwise
/// (see <see cref="For"/>). Every recording helper checks first whether anything listens, so the cost without a
/// listener is a field read.
/// </summary>
internal sealed class AutoServiceDiscoveryInstrumentation
{
    private const string Prefix = "fs.auto_service_discovery.";

    public const string OperationTag = Prefix + "operation";
    public const string OutcomeTag = Prefix + "outcome";
    public const string ErrorTypeTag = "error.type";
    public const string AssemblyCountTag = Prefix + "assembly_count";
    public const string DiscoveredCountTag = Prefix + "discovered_count";
    public const string SkippedCountTag = Prefix + "skipped_count";
    public const string RegisteredCountTag = Prefix + "registered_count";
    public const string DecoratorCountTag = Prefix + "decorator_count";
    public const string CandidateCountTag = Prefix + "candidate_count";
    public const string AssemblyTag = Prefix + "assembly";
    public const string CacheResultTag = Prefix + "cache.result";
    public const string LifetimeTag = Prefix + "service.lifetime";
    public const string KeyedTag = Prefix + "service.keyed";
    public const string OpenGenericTag = Prefix + "service.open_generic";
    public const string SkipReasonTag = Prefix + "skip.reason";
    public const string PluginNameTag = Prefix + "plugin.name";

    public const string Register = "register";
    public const string Discover = "discover";

    public const string Success = "success";
    public const string Error = "error";
    public const string Skipped = "skipped";
    public const string Invalid = "invalid";

    public const string DiscoverSpan = "discover";

    private static readonly string? Version = typeof(AutoServiceDiscoveryInstrumentation).Assembly.GetName().Version?.ToString();

    // Discovery is startup work: single assemblies scan in well under a millisecond, whole discoveries take up to
    // seconds. The default HTTP-oriented buckets start at 5 ms and would put nearly everything in the first bucket.
    private static readonly InstrumentAdvice<double> DurationAdvice = new()
    {
        HistogramBucketBoundaries = [0.0001, 0.00025, 0.0005, 0.001, 0.0025, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10]
    };

    private static readonly ConditionalWeakTable<IMeterFactory, AutoServiceDiscoveryInstrumentation> PerFactory = new();

    public static readonly ActivitySource Source = new(AutoServiceDiscoveryTelemetry.ActivitySourceName, Version);

    /// <summary>Instruments on the process-wide static meter.</summary>
    public static readonly AutoServiceDiscoveryInstrumentation Default = new(new Meter(CreateMeterOptions()));

    private AutoServiceDiscoveryInstrumentation(Meter meter)
    {
        Meter = meter;
        DiscoveryDuration = meter.CreateHistogram("fs.auto_service_discovery.discovery.duration", "s",
            "Duration of service discovery runs, from the first assembly scan until registration and validation end.",
            tags: null, DurationAdvice);
        AssemblyScanDuration = meter.CreateHistogram("fs.auto_service_discovery.assembly.scan.duration", "s",
            "Duration of single assembly scans, scan cache lookup included.", tags: null, DurationAdvice);
        CacheLookups = meter.CreateCounter<long>("fs.auto_service_discovery.cache.lookups", "{lookup}",
            "Assembly scan cache lookups, tagged hit or miss.");
        ServicesRegistered = meter.CreateCounter<long>("fs.auto_service_discovery.services.registered", "{service}",
            "Service types added to a service collection by discovery.");
        ServicesSkipped = meter.CreateCounter<long>("fs.auto_service_discovery.services.skipped", "{service}",
            "Discovered classes that were not registered, tagged with the reason.");
        DuplicatesPrevented = meter.CreateCounter<long>("fs.auto_service_discovery.services.duplicates_prevented", "{service}",
            "Registrations left out by TryAdd because the service type was already registered.");
        DecoratorsApplied = meter.CreateCounter<long>("fs.auto_service_discovery.decorators.applied", "{decorator}",
            "Decorators applied to a registration.");
        ScopeValidationDuration = meter.CreateHistogram("fs.auto_service_discovery.scope_validation.duration", "s",
            "Duration of scope (captive dependency) validation.", tags: null, DurationAdvice);
        ScopeViolations = meter.CreateCounter<long>("fs.auto_service_discovery.scope.violations", "{violation}",
            "Scope violations found by scope validation.");
        ScopeWarnings = meter.CreateCounter<long>("fs.auto_service_discovery.scope.warnings", "{warning}",
            "Scope warnings found by scope validation.");
        PluginDuration = meter.CreateHistogram("fs.auto_service_discovery.plugin.duration", "s",
            "Duration of discovery plugin executions.", tags: null, DurationAdvice);
    }

    public Meter Meter { get; }

    public Histogram<double> DiscoveryDuration { get; }

    public Histogram<double> AssemblyScanDuration { get; }

    public Counter<long> CacheLookups { get; }

    public Counter<long> ServicesRegistered { get; }

    public Counter<long> ServicesSkipped { get; }

    public Counter<long> DuplicatesPrevented { get; }

    public Counter<long> DecoratorsApplied { get; }

    public Histogram<double> ScopeValidationDuration { get; }

    public Counter<long> ScopeViolations { get; }

    public Counter<long> ScopeWarnings { get; }

    public Histogram<double> PluginDuration { get; }

    /// <summary>The instruments on <paramref name="meterFactory"/>'s meter (created once per factory), or <see cref="Default"/>.</summary>
    public static AutoServiceDiscoveryInstrumentation For(IMeterFactory? meterFactory) =>
        meterFactory is null
            ? Default
            : PerFactory.GetValue(meterFactory, static factory => new AutoServiceDiscoveryInstrumentation(factory.Create(CreateMeterOptions())));

    private static MeterOptions CreateMeterOptions() => new(AutoServiceDiscoveryTelemetry.MeterName) { Version = Version };

    /// <summary>Starts an internal span; null when nothing listens or the span is not sampled.</summary>
    public static Activity? StartSpan(string name, ActivityContext parent = default) =>
        Source.StartActivity(name, ActivityKind.Internal, parent);

    /// <summary>
    /// Ends a span: sets the outcome (and, for an exception, <c>error.type</c> and an <c>exception</c> event), sets
    /// status <c>Error</c> for <see cref="Error"/> and <see cref="Invalid"/>, and stops it.
    /// </summary>
    public static void EndSpan(Activity? activity, string outcome, Exception? exception = null)
    {
        if (activity is null)
            return;

        if (activity.IsAllDataRequested)
        {
            activity.SetTag(OutcomeTag, outcome);
            if (exception is not null)
            {
                activity.SetTag(ErrorTypeTag, exception.GetType().FullName);
                activity.AddException(exception);
            }
        }

        if (outcome is Error or Invalid)
            activity.SetStatus(ActivityStatusCode.Error, exception?.Message);

        activity.Dispose();
    }

    /// <summary>Records a duration tagged with an outcome (and <c>error.type</c> for an exception) plus one extra tag.</summary>
    public static void RecordOutcome(Histogram<double> histogram, TimeSpan elapsed, string tag, string value, string outcome, Exception? exception)
    {
        if (!histogram.Enabled)
            return;

        var tags = new TagList { { tag, value }, { OutcomeTag, outcome } };
        if (exception is not null)
            tags.Add(ErrorTypeTag, exception.GetType().FullName);
        histogram.Record(elapsed.TotalSeconds, tags);
    }

    public void RecordSkipped(string reason)
    {
        if (ServicesSkipped.Enabled)
            ServicesSkipped.Add(1, new KeyValuePair<string, object?>(SkipReasonTag, reason));
    }

    public void RecordRegistered(ServiceLifetime lifetime, bool keyed, bool openGeneric)
    {
        if (ServicesRegistered.Enabled)
            ServicesRegistered.Add(1, new KeyValuePair<string, object?>(LifetimeTag, LifetimeName(lifetime)),
                new KeyValuePair<string, object?>(KeyedTag, keyed), new KeyValuePair<string, object?>(OpenGenericTag, openGeneric));
    }

    public void RecordPlugin(TimeSpan elapsed, string pluginName, string outcome, Exception? exception) =>
        RecordOutcome(PluginDuration, elapsed, PluginNameTag, pluginName, outcome, exception);

    private static string LifetimeName(ServiceLifetime lifetime) => lifetime switch
    {
        ServiceLifetime.Singleton => "singleton",
        ServiceLifetime.Scoped => "scoped",
        _ => "transient"
    };
}

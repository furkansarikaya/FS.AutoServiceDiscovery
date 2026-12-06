namespace FS.AutoServiceDiscovery.Extensions.Diagnostics;

/// <summary>
/// Names under which FS.AutoServiceDiscovery publishes OpenTelemetry-compatible traces and metrics. The library uses
/// only <see cref="System.Diagnostics.ActivitySource"/> and <see cref="System.Diagnostics.Metrics.Meter"/>, so no
/// OpenTelemetry package is needed; instrumentation is always on and costs next to nothing until something listens.
/// </summary>
/// <remarks>
/// <para>Subscribe with the OpenTelemetry SDK:</para>
/// <code>
/// builder.Services.AddOpenTelemetry()
///     .WithTracing(t => t.AddSource(AutoServiceDiscoveryTelemetry.ActivitySourceName))
///     .WithMetrics(m => m.AddMeter(AutoServiceDiscoveryTelemetry.MeterName));
/// </code>
/// <para>
/// Discovery usually runs while services are being registered, before the host has started its tracer and meter
/// providers; only listeners that already exist then (e.g. providers created with <c>Sdk.CreateTracerProviderBuilder()</c>
/// before registration, or an <see cref="System.Diagnostics.ActivityListener"/>) see the startup discovery.
/// </para>
/// <para><b>Spans</b> (kind <c>Internal</c>):</para>
/// <list type="bullet">
/// <item><c>discover</c>: one per discovery (every <c>AddAutoServices*</c> entry point,
/// <c>ConfigureAutoServices().Apply()</c> and <c>IOptimizedDiscoveryService.DiscoverServicesAsync</c>). Tags:
/// <c>fs.auto_service_discovery.operation</c> (<c>register</c> when the services are added to a collection,
/// <c>discover</c> for <c>IOptimizedDiscoveryService</c>, which only reports them),
/// <c>fs.auto_service_discovery.assembly_count</c>, <c>fs.auto_service_discovery.discovered_count</c> (services and
/// decorators found, plugins included), <c>fs.auto_service_discovery.skipped_count</c> (classes left out, see
/// <c>services.skipped</c>), <c>fs.auto_service_discovery.registered_count</c> (service types added) and
/// <c>fs.auto_service_discovery.decorator_count</c> (decorators applied) for <c>register</c>,
/// <c>fs.auto_service_discovery.outcome</c> and, on failure, <c>error.type</c> plus an <c>exception</c> event and
/// status <c>Error</c>.</item>
/// <item><c>scan {AssemblyName}</c>: child of <c>discover</c>, one per assembly. Tags:
/// <c>fs.auto_service_discovery.assembly</c>, <c>fs.auto_service_discovery.cache.result</c> (as for
/// <c>assembly.scan.duration</c>), <c>fs.auto_service_discovery.candidate_count</c> (types carrying a discovery attribute), and on failure
/// <c>error.type</c>, an <c>exception</c> event and status <c>Error</c>.</item>
/// <item><c>plugin {PluginName}</c>: one per plugin execution, child of <c>discover</c> (of the current span when
/// <c>IPluginCoordinator.ExecutePlugins</c> is called directly). Tags: <c>fs.auto_service_discovery.plugin.name</c>,
/// <c>fs.auto_service_discovery.discovered_count</c>, <c>fs.auto_service_discovery.outcome</c>, and on failure
/// <c>error.type</c> plus an <c>exception</c> event; status <c>Error</c> for <c>error</c> and <c>invalid</c>.</item>
/// </list>
/// <para>
/// <b>Outcome</b> (<c>fs.auto_service_discovery.outcome</c>): <c>success</c>; <c>error</c> (an exception;
/// <c>error.type</c> holds its full type name); <c>skipped</c> (discovery only: a fluent <c>When(...)</c> condition
/// was not satisfied, so nothing was discovered); <c>invalid</c> (plugins only: the plugin's validation reported
/// errors).
/// </para>
/// <para>
/// <b>Metrics</b> (tag values are fixed words, assembly names and plugin names; never type names, so cardinality
/// stays bounded):
/// </para>
/// <list type="bullet">
/// <item><c>fs.auto_service_discovery.discovery.duration</c> (histogram, <c>s</c>): operation, outcome, error.type.</item>
/// <item><c>fs.auto_service_discovery.assembly.scan.duration</c> (histogram, <c>s</c>):
/// <c>fs.auto_service_discovery.assembly</c>, <c>fs.auto_service_discovery.cache.result</c>
/// (<c>hit</c>/<c>miss</c>/<c>disabled</c>, or <c>generated</c> when the candidates came from the assembly's
/// compile-time manifest: no reflection scan and no cache lookup); includes the cache lookup. Failed scans are
/// recorded on their span only.</item>
/// <item><c>fs.auto_service_discovery.cache.lookups</c> (counter, <c>{lookup}</c>):
/// <c>fs.auto_service_discovery.cache.result</c> (<c>hit</c>/<c>miss</c>); assemblies read from a generated manifest
/// do not consult the cache.</item>
/// <item><c>fs.auto_service_discovery.services.registered</c> (counter, <c>{service}</c>): one per service type
/// added to the collection; <c>fs.auto_service_discovery.service.lifetime</c>
/// (<c>singleton</c>/<c>scoped</c>/<c>transient</c>), <c>fs.auto_service_discovery.service.keyed</c> and
/// <c>fs.auto_service_discovery.service.open_generic</c> (booleans).</item>
/// <item><c>fs.auto_service_discovery.services.skipped</c> (counter, <c>{service}</c>):
/// <c>fs.auto_service_discovery.skip.reason</c>, one of <c>type_excluded</c>, <c>type_not_included</c>,
/// <c>profile_mismatch</c>, <c>test_excluded</c>, <c>condition_failed</c>, <c>generic_definition</c>,
/// <c>no_service_type</c>, <c>invalid_decorator</c>, <c>decorator_target_missing</c>, <c>invalid_service_type</c>,
/// <c>ambiguous_attribute</c> (see <see cref="Reporting.DiscoverySkipReason"/>).</item>
/// <item><c>fs.auto_service_discovery.services.duplicates_prevented</c> (counter, <c>{service}</c>): registrations
/// TryAdd left out because the service type was already registered.</item>
/// <item><c>fs.auto_service_discovery.decorators.applied</c> (counter, <c>{decorator}</c>).</item>
/// <item><c>fs.auto_service_discovery.scope_validation.duration</c> (histogram, <c>s</c>).</item>
/// <item><c>fs.auto_service_discovery.scope.violations</c> (counter, <c>{violation}</c>) and
/// <c>fs.auto_service_discovery.scope.warnings</c> (counter, <c>{warning}</c>).</item>
/// <item><c>fs.auto_service_discovery.plugin.duration</c> (histogram, <c>s</c>):
/// <c>fs.auto_service_discovery.plugin.name</c>, outcome, error.type.</item>
/// </list>
/// <para>
/// Durations are measured with <c>AutoServiceOptions.TimeProvider</c> (the system clock by default) and, in
/// <c>PluginCoordinator</c>, with its constructor's <see cref="TimeProvider"/>. Metrics are published on a static
/// <see cref="System.Diagnostics.Metrics.Meter"/> named <see cref="MeterName"/>, or on one created by
/// <c>AutoServiceOptions.MeterFactory</c> when set (for <c>PluginCoordinator</c> and <c>OptimizedDiscoveryService</c>:
/// the <see cref="System.Diagnostics.Metrics.IMeterFactory"/> registered in the container), which keeps the
/// measurements of one host or test apart from the others.
/// </para>
/// </remarks>
public static class AutoServiceDiscoveryTelemetry
{
    /// <summary>Name of the <see cref="System.Diagnostics.ActivitySource"/> that emits discovery spans.</summary>
    public const string ActivitySourceName = "FS.AutoServiceDiscovery";

    /// <summary>Name of the <see cref="System.Diagnostics.Metrics.Meter"/> that emits discovery metrics.</summary>
    public const string MeterName = "FS.AutoServiceDiscovery";
}

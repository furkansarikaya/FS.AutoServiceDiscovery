# Tracing and Metrics (OpenTelemetry)

FS.AutoServiceDiscovery publishes traces and metrics through `System.Diagnostics.ActivitySource` and
`System.Diagnostics.Metrics.Meter`, which are part of .NET. There is no OpenTelemetry package dependency and nothing
to register: instrumentation is always on and costs next to nothing until something listens. Tag values are only
computed when a span is recorded or an instrument is enabled.

Both are named by constants (namespace `FS.AutoServiceDiscovery.Extensions.Diagnostics`):

```csharp
const string activitySourceName = AutoServiceDiscoveryTelemetry.ActivitySourceName;   // "FS.AutoServiceDiscovery"
const string meterName = AutoServiceDiscoveryTelemetry.MeterName;                      // "FS.AutoServiceDiscovery"
```

Their version is the assembly version. Tag and metric names follow the OpenTelemetry semantic-convention style with the
prefix `fs.auto_service_discovery.` (plus the standard `error.type`).

## Subscribing with OpenTelemetry

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenTelemetry()
    .WithTracing(t => t.AddSource(AutoServiceDiscoveryTelemetry.ActivitySourceName))
    .WithMetrics(m => m.AddMeter(AutoServiceDiscoveryTelemetry.MeterName));
```

Without the SDK you can watch live with `dotnet-counters monitor --counters FS.AutoServiceDiscovery -p <pid>` or
`dotnet-trace`.

### Discovery runs before the host's providers start

`AddAutoServices(...)` runs while services are being registered, which is before the host has built its service
provider and started the OpenTelemetry tracer and meter providers. A provider added with `AddOpenTelemetry()` is
therefore **not listening yet** for the startup discovery; its spans and measurements are gone. Options:

- **Create the providers earlier.** The SDK's `Sdk.CreateTracerProviderBuilder()` and `Sdk.CreateMeterProviderBuilder()`
  start listening immediately, so build them before you register services:

  ```csharp
  using var tracerProvider = Sdk.CreateTracerProviderBuilder()
      .AddSource(AutoServiceDiscoveryTelemetry.ActivitySourceName)
      .AddConsoleExporter()
      .Build();

  using var meterProvider = Sdk.CreateMeterProviderBuilder()
      .AddMeter(AutoServiceDiscoveryTelemetry.MeterName)
      .AddConsoleExporter()
      .Build();

  var services = new ServiceCollection();
  services.AddAutoServices(typeof(Program).Assembly);
  ```

- **Listen yourself** with an `ActivityListener` / `MeterListener` registered before discovery (below).
- **Use the report.** `OnDiscoveryCompleted` hands you a [`DiscoveryReport`](DiscoveryReport.md) with the duration,
  the cache result per assembly and the skipped classes, and you can forward that to your own logging or metrics.
- Discovery that happens *after* the host started (for example a plugin loaded later, or `IOptimizedDiscoveryService`
  at run time) is picked up by the normal `AddSource`/`AddMeter` subscription.

### Without the SDK

```csharp
using var activities = new ActivityListener
{
    ShouldListenTo = source => source.Name == AutoServiceDiscoveryTelemetry.ActivitySourceName,
    Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
    ActivityStopped = activity => Console.WriteLine($"{activity.DisplayName}: {activity.Duration.TotalMilliseconds:F1} ms")
};
ActivitySource.AddActivityListener(activities);

using var meters = new MeterListener
{
    InstrumentPublished = (instrument, listener) =>
    {
        if (instrument.Meter.Name == AutoServiceDiscoveryTelemetry.MeterName)
            listener.EnableMeasurementEvents(instrument);
    }
};
meters.SetMeasurementEventCallback<double>((instrument, value, tags, state) => Console.WriteLine($"{instrument.Name}: {value} {instrument.Unit}"));
meters.SetMeasurementEventCallback<long>((instrument, value, tags, state) => Console.WriteLine($"{instrument.Name}: {value} {instrument.Unit}"));
meters.Start();

new ServiceCollection().AddAutoServices(typeof(Program).Assembly);
```

### Isolating measurements per host or test

By default metrics go to one static `Meter`. Set `AutoServiceOptions.MeterFactory` (fluent `WithMeterFactory`) and the
instruments come from `meterFactory.Create(new MeterOptions("FS.AutoServiceDiscovery") { Version = ... })`, one set of
instruments per factory. `PluginCoordinator` and `OptimizedDiscoveryService` take the container's registered
`IMeterFactory`. This keeps the measurements of parallel tests apart:

```csharp
var meters = new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>();
new ServiceCollection().AddAutoServices(options => options.MeterFactory = meters, typeof(Program).Assembly);
```

## Spans

All spans have kind `Internal`.

| Span | Per | Parent |
|---|---|---|
| `discover` | discovery: every `AddAutoServices*` entry point, `ConfigureAutoServices().Apply()` and `IOptimizedDiscoveryService.DiscoverServicesAsync` | the current activity |
| `scan {AssemblyName}` | assembly scanned | `discover` |
| `plugin {PluginName}` | plugin execution | `discover` (or the current activity when `IPluginCoordinator.ExecutePlugins` is called directly) |

Tags of `discover`:

| Tag | Value |
|---|---|
| `fs.auto_service_discovery.operation` | `register` (services added to a collection) or `discover` (`IOptimizedDiscoveryService`, which only reports) |
| `fs.auto_service_discovery.assembly_count` | assemblies scanned |
| `fs.auto_service_discovery.discovered_count` | services and decorators found, plugins included |
| `fs.auto_service_discovery.skipped_count` | classes left out (see `services.skipped`) |
| `fs.auto_service_discovery.registered_count` | service types added (`register` only) |
| `fs.auto_service_discovery.decorator_count` | decorators applied (`register` only) |
| `fs.auto_service_discovery.outcome` | see below |
| `error.type` | full exception type name, on failure; the span also gets an `exception` event and status `Error` |

Tags of `scan {AssemblyName}`: `fs.auto_service_discovery.assembly`, `fs.auto_service_discovery.cache.result`
(`hit`, `miss`, `disabled`, or `generated`), `fs.auto_service_discovery.candidate_count` (classes carrying a discovery
attribute), and on failure `error.type`, an `exception` event and status `Error`.

Tags of `plugin {PluginName}`: `fs.auto_service_discovery.plugin.name`, `fs.auto_service_discovery.discovered_count`,
`fs.auto_service_discovery.outcome`, on failure `error.type` and an `exception` event; status `Error` for `error` and
`invalid`.

### Outcome

`fs.auto_service_discovery.outcome` is one of:

| Value | Meaning |
|---|---|
| `success` | The run completed |
| `error` | An exception; `error.type` holds its full type name |
| `skipped` | Discovery only: a fluent `When(...)` condition was not satisfied, nothing was discovered |
| `invalid` | Plugins only: the plugin's validation reported errors |

## Metrics

Tag values are fixed words, assembly names and plugin names; never type names, so cardinality stays bounded.
Histograms are in **seconds** (`s`) with bucket advice from 100 microseconds to 10 seconds; counters are `long` with UCUM
annotation units.

| Instrument | Type | Unit | Tags |
|---|---|---|---|
| `fs.auto_service_discovery.discovery.duration` | histogram | `s` | `fs.auto_service_discovery.operation`, `fs.auto_service_discovery.outcome`, `error.type` |
| `fs.auto_service_discovery.assembly.scan.duration` | histogram | `s` | `fs.auto_service_discovery.assembly`, `fs.auto_service_discovery.cache.result` |
| `fs.auto_service_discovery.cache.lookups` | counter | `{lookup}` | `fs.auto_service_discovery.cache.result` (`hit`/`miss`) |
| `fs.auto_service_discovery.services.registered` | counter | `{service}` | `fs.auto_service_discovery.service.lifetime` (`singleton`/`scoped`/`transient`), `fs.auto_service_discovery.service.keyed`, `fs.auto_service_discovery.service.open_generic` |
| `fs.auto_service_discovery.services.skipped` | counter | `{service}` | `fs.auto_service_discovery.skip.reason` |
| `fs.auto_service_discovery.services.duplicates_prevented` | counter | `{service}` | none |
| `fs.auto_service_discovery.decorators.applied` | counter | `{decorator}` | none |
| `fs.auto_service_discovery.scope_validation.duration` | histogram | `s` | none |
| `fs.auto_service_discovery.scope.violations` | counter | `{violation}` | none |
| `fs.auto_service_discovery.scope.warnings` | counter | `{warning}` | none |
| `fs.auto_service_discovery.plugin.duration` | histogram | `s` | `fs.auto_service_discovery.plugin.name`, `fs.auto_service_discovery.outcome`, `error.type` |

Notes:

- `assembly.scan.duration` includes the cache lookup, is recorded for cache hits as well (the number of recorded
  values is the number of assemblies scanned), and `cache.result` is `generated` when the candidates came from the
  assembly's compile-time manifest (no reflection scan and no cache lookup, so no `cache.lookups` measurement). A
  failed scan is on its span only.
- `scope.violations` and `scope.warnings` are only recorded when non-zero.
- `services.registered` counts one per service type added; a keyed class has `service.keyed = true`, an open generic
  `service.open_generic = true`.
- `services.skipped` reasons (`DiscoverySkipReason.ToTag()`): `type_excluded`, `type_not_included`, `profile_mismatch`,
  `test_excluded`, `condition_failed`, `generic_definition`, `no_service_type`, `invalid_decorator`,
  `decorator_target_missing`, `invalid_service_type`, `ambiguous_attribute`.
- Durations are measured with `AutoServiceOptions.TimeProvider` (`TimeProvider.System` by default); in
  `PluginCoordinator` with its constructor's `TimeProvider`.

## Logging

Logs are separate from telemetry; see [Troubleshooting](Troubleshooting.md#logging) for the event ids.

## Names in 10.x

11.0 renamed every instrument and span; the mapping is in the [upgrade guide](migration/upgrading.md#telemetry-names).

# Troubleshooting

## Start with the report

The fastest way to learn why a class is (not) registered:

```csharp
services.AddAutoServices(options => options.OnDiscoveryCompleted = report => Console.WriteLine(report.GenerateTextReport()), typeof(Program).Assembly);
```

It lists the scanned assemblies, every registration with the rule that chose its service type, and every skipped
class with its reason. See [Discovery report](DiscoveryReport.md). Build warnings `ASD001` to `ASD006` flag the most
common attribute mistakes before you run anything ([Source generation](SourceGeneration.md#analyzer-diagnostics)).

## A class is not registered

| Check | Fix |
|---|---|
| The class has no discovery attribute | Add `[ServiceRegistration]`. Attributes are not inherited: a subclass needs its own |
| The class is abstract or static (ASD006) | Put the attribute on the concrete classes |
| The assembly is not scanned | Pass it: `AddAutoServices(typeof(X).Assembly)`. With no argument only the **calling** assembly is scanned |
| Skip reason `profile_mismatch` | `options.Profile` differs from the class's `Profile` |
| Skip reason `test_excluded` | `IsTestEnvironment` is set and the class has `IgnoreInTests = true` |
| Skip reason `condition_failed` | A `[ConditionalService]` is false, throws or names an unusable type (log event 102, ASD005); no `Configuration` in the options also makes key/value conditions false |
| Skip reason `type_excluded` / `type_not_included` | A `TypeExcludeFilters` / `ExcludeNamespaces` entry matched, or include filters are set and none matched |
| Skip reason `generic_definition` | `[ServiceRegistration]` on a generic class (ASD004): use `[OpenGenericRegistration]` |
| Skip reason `no_service_type` | An open generic class with no `I{Name}<>` interface and not exactly one generic interface: set `ServiceType` |
| Skip reason `invalid_service_type` | The explicit service type is not implemented by the class (ASD002) |
| Skip reason `ambiguous_attribute` | Plain and generic form of one attribute on the class (ASD003) |
| Skip reason `invalid_decorator` / `decorator_target_missing` | The decorator does not implement its target (ASD001), or no non-keyed registration of the target exists |
| Nothing at all is registered | A fluent `When(...)` is false (event 100, `DiscoverySkipped`) |
| Registered but a `UseTryAdd` class is missing | Another registration of the service type came first; see `DuplicatesPrevented` |

## The wrong implementation resolves

- Several classes register the same service type: the **last** registration wins for `GetService<T>()`. Control the
  order with `Order`, use [keyed services](KeyedServices.md), or `UseTryAdd` for defaults.
- A class with several interfaces and none named `I{ClassName}` is registered **as itself** (rule `Self` in the
  report). Name the service type: `ServiceType = typeof(...)`, `ServiceTypes`, or `[ServiceRegistration<T>]`.
- A decorator wraps only the last non-keyed registration of its service type, in ascending `Order`.
- A singleton or scoped class registered under several service types shares one instance
  ([Multiple service types](MultipleInterfaceRegistration.md)).

## Errors you may see

| Message | Cause |
|---|---|
| `Plugin '<name>' encountered an error during discovery: ...` | A plugin threw; the inner exception has the original |
| `Plugin '<name>' validation failed: ...` | `ValidateDiscoveredServices` returned errors |
| `Configuration validation failed:` (`InvalidOperationException`) | Fluent validation: an assembly cannot be processed or a `WithValidation` rule failed; the text lists them |
| `Scope validation failed with N violation(s)` | `ThrowOnScopeViolation` and a singleton depends on a scoped service ([Scope validation](ScopeValidation.md)) |
| `ArgumentOutOfRangeException` for `MaxDegreeOfParallelism` | The value is below 1 |
| `ArgumentException: Assembly path must point to a .dll or .exe file` / `FileNotFoundException` | `FromAssemblyPaths` with a bad path |
| `Condition type '...' must be a non-abstract class implementing IServiceCondition` / `... must have a public parameterless constructor` / `The constructor of condition type '...' threw` | A condition type problem; logged as event 102, the class is not registered |
| An exception from `Assembly.GetTypes()` other than a partial type load | It propagates out of discovery. Assemblies with some unloadable types are scanned with the loadable ones and log event 202 |
| Container: `Unable to resolve service for type ...` at provider build or resolution | A dependency is not registered; run [`VerifyAutoServices`](Verification.md) in a test |

## Logging

Discovery logs through source-generated `[LoggerMessage]` messages with stable event ids. Categories:
`FS.AutoServiceDiscovery`, `FS.AutoServiceDiscovery.Plugins`, and `ILogger<PluginCoordinator>` /
`ILogger<OptimizedDiscoveryService>` for the container-built services.

There is no service provider while services are being registered, so the logger is found in this order:

1. `AutoServiceOptions.LoggerFactory` (fluent `WithLoggerFactory`)
2. an `ILoggerFactory` **instance** already in the collection (`services.AddSingleton<ILoggerFactory>(factory)`)
3. none: nothing is logged

A factory registered by type or by `AddLogging()` is not an instance and is **not** used. In an ASP.NET Core app, give
discovery its own factory:

```csharp
using var loggerFactory = LoggerFactory.Create(logging => logging.AddConsole().SetMinimumLevel(LogLevel.Debug));
builder.Services.AddAutoServices(options => options.LoggerFactory = loggerFactory, typeof(Program).Assembly);
```

`EnableLogging = false` (fluent `WithLogging(false)`) silences every discovery message.

| Id | Level | Message |
|---|---|---|
| 100 | Information | Service discovery skipped: a `When(...)` condition of the fluent configuration is not satisfied |
| 101 | Information | Service discovery completed in {Duration}ms. Registered {Count} services from {AssemblyCount} assemblies |
| 102 | Warning | Failed to evaluate conditional for {TypeName}. Treating as not registered |
| 103 | Warning | Decorator does not implement decorated service type. Skipping |
| 104 | Debug | No open generic service type found for the class. Skipping |
| 105 | Warning | Generic type definition marked with `[ServiceRegistration]`. Skipping |
| 106 | Warning | Class carries both the plain and the generic form of an attribute. Skipping |
| 107 | Warning | Class does not implement its explicit service type. Skipping |
| 200 | Debug | Using cached scan of {AssemblyName} |
| 201 | Debug | Scanned {AssemblyName} in {Duration}ms, found {Count} candidate types |
| 202 | Warning | Assembly has type loading issues; some types may be skipped |
| 203 | Debug | Read {AssemblyName} from its generated manifest |
| 204 | Warning | The generated manifest could not be read; scanning the assembly by reflection |
| 300 | Debug | Registered: {ServiceType} -> {ImplementationType} ({Lifetime}, Order: {Order}) |
| 301 | Debug | TryAdd skipped duplicate: {ServiceType} |
| 302 | Warning | Cannot apply decorator: no existing registration for the service type |
| 303 | Debug | Decorated: {ServiceType} with {DecoratorType} |
| 400-406 | Information to Error | Plugin discovery: start, executing, discovered per assembly, error, validation error/warning/information |
| 500 | Warning | Scope Warning: {Message} |
| 501 | Error | Scope Violation: {Message} |
| 600-607 | Debug to Error | Plugin coordinator and `OptimizedDiscoveryService`: coordination start/end, no relevant assemblies, plugin exception, validation failed, optimized discovery completed (606) or failed (607) |

Ranges: 1xx discovery, 2xx assembly scan, 3xx registration and decorators, 4xx plugins, 5xx scope validation, 6xx
plugin coordinator and `OptimizedDiscoveryService`. Ids are stable and are never reused.

## Telemetry

For a running application, the `discover` span and the `services.skipped` metric tell the same story as the report;
see [Telemetry](Telemetry.md), including why startup discovery may not reach your OpenTelemetry providers.

## Tests

- **Services from other tests leak in.** The default scan cache is process-wide but caches only candidate types, never
  registrations; each `ServiceCollection` is independent. Pass `CustomCache` when a test asserts on cache statistics.
- **External clients are registered in tests.** Set `IsTestEnvironment = true` and mark them `IgnoreInTests = true`.
- **Parallel tests mix telemetry.** Give each host its own `MeterFactory` ([Telemetry](Telemetry.md)).
- **A time-dependent assertion is flaky.** Pass a fake `TimeProvider` (`options.TimeProvider`).
- **A test host needs services the library cannot see.** `VerifyAutoServices(o => o.AssumeAvailable.Add(typeof(X)))`.

## Performance

Measure first (`DiscoveryReport.Duration`, the `discover` span, `fs.auto_service_discovery.discovery.duration`). Then:
scan fewer assemblies, keep the generator and the scan cache on, and keep scope validation out of production startup.
See [Performance](PerformanceOptimization.md).

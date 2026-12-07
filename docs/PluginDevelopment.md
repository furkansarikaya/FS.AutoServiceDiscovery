# Plugins

A plugin contributes registrations that attributes cannot express: "every class ending in `Handler` in these
assemblies", registrations read from a manifest file, and so on. Plugins run inside the same discovery as the
attributes.

## Writing a plugin

Implement `IServiceDiscoveryPlugin` (namespace `FS.AutoServiceDiscovery.Extensions.Architecture`):

| Member | Meaning |
|---|---|
| `Name` | Unique name; used in errors, logs, spans and metrics |
| `Priority` | Lower runs first; equal priorities run in `Name` order (ordinal) |
| `CanProcessAssembly(Assembly)` | Which of the scanned assemblies the plugin looks at |
| `DiscoverServices(Assembly, AutoServiceOptions)` | The registrations found in one assembly |
| `ValidateDiscoveredServices(discovered, all, options)` | Check what this plugin found, given everything found so far (attributes and earlier plugins) |

Registrations are `ServiceRegistrationInfo` objects: `ServiceType`, `ImplementationType`, `Lifetime`, `Order`,
`ServiceKey`, `UseTryAdd`, `IsDecorator`, `DecoratedServiceType` (and `Profile`, `IgnoreInTests`,
`ConditionalAttributes`, which are evaluated like the attributes of the same names, see below). Validation returns a
`PluginValidationResult`: `Success()`, `Failure(message)`, `SuccessWithWarnings(...)`, `AddError`, `AddWarning`,
`AddInformation`.

```csharp
public class HandlerSuffixPlugin : IServiceDiscoveryPlugin
{
    public string Name => "Handler suffix";

    public int Priority => 100;

    public bool CanProcessAssembly(Assembly assembly) => !assembly.IsDynamic;

    public IEnumerable<ServiceRegistrationInfo> DiscoverServices(Assembly assembly, AutoServiceOptions options)
    {
        foreach (var type in assembly.GetTypes())
        {
            if (!type.IsClass || type.IsAbstract || !type.Name.EndsWith("Handler", StringComparison.Ordinal))
                continue;

            var contract = type.GetInterfaces().FirstOrDefault(i => i.Name == "I" + type.Name);
            if (contract is null)
                continue;

            yield return new ServiceRegistrationInfo
            {
                ServiceType = contract,
                ImplementationType = type,
                Lifetime = ServiceLifetime.Transient,
                UseTryAdd = true
            };
        }
    }

    public PluginValidationResult ValidateDiscoveredServices(
        IEnumerable<ServiceRegistrationInfo> discoveredServices,
        IEnumerable<ServiceRegistrationInfo> allServices,
        AutoServiceOptions options) =>
        PluginValidationResult.Success();
}
```

## Running plugins

```csharp
services.AddAutoServicesWithPlugin(new HandlerSuffixPlugin(), options => options.Profile = "Production", typeof(Program).Assembly);
services.AddAutoServicesWithPlugin<HandlerSuffixPlugin>(configureOptions: null, typeof(Program).Assembly);
services.AddAutoServicesWithPlugins([new HandlerSuffixPlugin()], assemblies: typeof(Program).Assembly);

services.ConfigureAutoServices()
    .FromAssemblies(typeof(Program).Assembly)
    .WithPlugin<HandlerSuffixPlugin>()
    .Apply();
```

- `AddAutoServicesWithPlugin<TPlugin>()` requires `TPlugin : new()` and creates the plugin directly; it does not
  register the plugin in the collection and builds no temporary provider. For a plugin with dependencies create it
  yourself and pass the instance.
- Attribute discovery runs on the same assemblies; the plugin's results are added to its results.
- Without assemblies the calling assembly is used.

## What happens to plugin registrations

Plugin results go through the same registration stage as attribute-discovered services, ordered by `Order`:
`ServiceKey` makes keyed registrations, `UseTryAdd` (and `UseTryAddByDefault`) is honored, `IsDecorator` registrations
are applied as [decorators](DecoratorPattern.md) (`DecoratedServiceType` names the wrapped type; it falls back to
`ServiceType`), and [scope validation](ScopeValidation.md) covers them. They appear in the
[report](DiscoveryReport.md) with rule `Plugin`.

Plugin results are filtered like attributed classes, after the plugin's validation and before registration:
the options' type include/exclude filters (on `ImplementationType`), the active `Profile` (a result with no `Profile`,
or no active profile, always matches), `IgnoreInTests` when `IsTestEnvironment` is set, and every entry of
`ConditionalAttributes` (a condition that throws counts as false and logs a warning). A skipped result is not
registered, is not shown to later plugins, and is counted with the same skip reason (`type_excluded`,
`type_not_included`, `profile_mismatch`, `test_excluded`, `condition_failed`) in the [report](DiscoveryReport.md),
the logs and [telemetry](Telemetry.md). This also holds for `IOptimizedDiscoveryService`. A plugin can still read the
`AutoServiceOptions` it receives and decide for itself. Fluent `When(...)` conditions gate plugins as a whole: nothing
runs when they are not satisfied.

## Errors

- An exception from `CanProcessAssembly`, `DiscoverServices` or `ValidateDiscoveredServices` is wrapped in
  `InvalidOperationException("Plugin '<name>' encountered an error during discovery: <message>")` (inner exception
  kept), including an `InvalidOperationException` thrown by the plugin; discovery stops.
- A validation result with `IsValid = false` throws `InvalidOperationException("Plugin '<name>' validation failed:
  <errors>")` and registers nothing from that run. Warnings and information messages are logged.

## Observability

Plugins log events 400-406 (starting, executing, discovered, error, validation messages), produce a
`plugin {PluginName}` span and a `fs.auto_service_discovery.plugin.duration` histogram sample
([Telemetry](Telemetry.md)).

## The plugin coordinator

`IPluginCoordinator` / `PluginCoordinator` run a set of registered plugins outside `AddAutoServices`; it is what
`IOptimizedDiscoveryService` uses ([Performance](PerformanceOptimization.md)).

```csharp
services.AddAutoDiscoveryInfrastructure();
var provider = services.BuildServiceProvider();
var coordinator = provider.GetRequiredService<IPluginCoordinator>();
coordinator.RegisterPlugin(new HandlerSuffixPlugin()); // plugins added to the container are registered already
var result = coordinator.ExecutePlugins([typeof(Program).Assembly], new AutoServiceOptions());
Console.WriteLine($"{result.AllDiscoveredServices.Count} services, {coordinator.GetStatistics().SuccessRate}% success");
```

- `RegisterPlugin` rejects `null`, an empty name and a duplicate name (`InvalidOperationException`); concurrent
  registrations of the same name let exactly one win. `UnregisterPlugin(name)`, `GetRegisteredPlugins()` and
  `GetStatistics()` complete the interface.
- `ExecutePlugins` returns a `PluginExecutionResult` with a `PluginResult` per plugin (`ExecutionTime` always set,
  `ValidationResult`, `DiscoveredServices`). A plugin with no relevant assemblies counts as successful.
- The constructor takes an optional `TimeProvider` and `IMeterFactory` (the container injects registered ones).
- `IPluginCoordinator` and `IOptimizedDiscoveryService` are registered as **singletons** by
  `AddAutoDiscoveryInfrastructure` (with `TryAdd`, so your own registration wins): a plugin added with
  `RegisterPlugin` is visible to every later resolution and to the discovery service, and the statistics accumulate
  for the life of the container. The plugins from the container are transient `IServiceDiscoveryPlugin` services that
  the coordinator resolves once, when it is first created; they must not depend on scoped services.
- Plugins added with `AddAutoDiscoveryInfrastructure(o => o.AddPlugin<T>() / o.AddPlugin(instance))` or
  `services.AddServiceDiscoveryPlugin<T>()` are registered in the container as `IServiceDiscoveryPlugin` and the
  container hands them to the coordinator's optional `IEnumerable<IServiceDiscoveryPlugin>` constructor parameter, so
  `IPluginCoordinator` and `IOptimizedDiscoveryService` run them without a `RegisterPlugin` call. The constructor
  registers them exactly like `RegisterPlugin`: a plugin without a name, or two plugins with the same name, throw when
  the coordinator is created (resolved from the container).

## Results and statistics

| Type | Members |
|---|---|
| `PluginExecutionResult` | `IsSuccessful`, `HasErrors`, `TotalExecutionTime`, `AllDiscoveredServices`, `PluginResults`, `Statistics` |
| `PluginExecutionResult.PluginResult` | `PluginName`, `ExecutionOrder`, `IsSuccessful`, `ExecutionTime`, `DiscoveredServices`, `ValidationResult` |
| `PluginExecutionResult.PluginExecutionStatistics` (`Statistics` of a result) | `TotalPluginsExecuted`, `SuccessfulPlugins`, `FailedPlugins`, `TotalServicesDiscovered`, `TotalExecutionTimeMs`, `AveragePluginExecutionTimeMs`, `SuccessRate` |
| `PluginCoordinatorStatistics` (`GetStatistics()`) | `RegisteredPluginsCount`, `TotalExecutions`, `SuccessfulExecutions`, `TotalPluginsExecuted`, `TotalServicesDiscovered`, `StatisticsStartTime`, `StatisticsCollectionDuration`, `SuccessRate`, `AveragePluginsPerExecution`, `AverageServicesPerExecution`, `CreateSnapshot()` |
| `PluginInfo` (`GetRegisteredPlugins()`) | `Name`, `Priority`, `TypeName`, `RegistrationTime`, `LastExecutionTime`, `Version` |
| `PluginValidationResult` | `IsValid`, `Errors`, `Warnings`, `Information`, `HasMessages`, `TotalIssueCount`, plus the factories and `Add*` methods above |

The coordinator fills every member of a `PluginInfo`. `RegistrationTime` and `LastExecutionTime` (UTC) come from its
`TimeProvider`; `LastExecutionTime` is `null` until `ExecutePlugins` has run the plugin successfully (a failed or invalid run does not
count; a plugin with no relevant assemblies is successful) and is replaced on every later successful run. `Version` is the informational version of
the assembly that contains the plugin type, else its assembly version. 10.x had `IsActive` (always `true`) and
`Metadata` (always empty); they are removed.

```csharp
using Microsoft.Extensions.Logging.Abstractions;

var coordinator = new PluginCoordinator(new NoOpPerformanceMetricsCollector(), NullLogger<PluginCoordinator>.Instance);
coordinator.RegisterPlugin(new HandlerSuffixPlugin());

PluginExecutionResult result = coordinator.ExecutePlugins([typeof(Program).Assembly], new AutoServiceOptions());
PluginExecutionResult.PluginExecutionStatistics execution = result.Statistics;
PluginCoordinatorStatistics lifetime = coordinator.GetStatistics();

foreach (PluginInfo info in coordinator.GetRegisteredPlugins())
    Console.WriteLine($"{info.Name} ({info.TypeName} {info.Version}), priority {info.Priority}, last run {info.LastExecutionTime}");
Console.WriteLine($"{execution.SuccessfulPlugins}/{execution.TotalPluginsExecuted} plugins, {lifetime.TotalExecutions} runs so far");
```

## Testing a plugin

A plugin is plain code: call `DiscoverServices(assembly, new AutoServiceOptions())` directly, or run it with
`AddAutoServicesWithPlugin` on a `ServiceCollection` and assert on the descriptors or on the `DiscoveryReport`.

# System Architecture

How the library is put together, for people who want to know what runs when, or who plan to extend or contribute.

## One pipeline

Every public entry point builds a request (an `AutoServiceOptions`, the assemblies, optional plugins and naming
conventions) and calls the same internal engine, `DiscoveryEngine` (`Discovery/`):

| Entry point | Registers? |
|---|---|
| `AddAutoServices`, `AddAutoServicesWithPerformanceOptimizations`, `AddAutoServicesWithCustomOptimizations` | yes |
| `AddAutoServicesWithPlugin`, `AddAutoServicesWithPlugins` | yes |
| `ConfigureAutoServices()...Apply()` | yes |
| `IOptimizedDiscoveryService.DiscoverServicesAsync` | no: it reports what would be registered |

```mermaid
flowchart TD
    A[Entry point] --> B{Fluent When conditions satisfied?}
    B -- no --> Z[Complete as skipped]
    B -- yes --> C[AssemblyScanner]
    C --> C1[Generated manifest]
    C --> C2[Scan cache then GetTypes]
    C1 --> D[TypeMetadata: attributes of each candidate]
    C2 --> D
    D --> E[Candidate filter: exclude, include, profile, IgnoreInTests, conditions]
    E --> F[ServiceTypeResolver]
    F --> G[Plugins by priority, then name]
    G --> H[ServiceRegistrar.Register by Order]
    H --> I[ServiceRegistrar.Decorate by Order]
    I --> J[ScopeValidator]
    J --> K[DiscoveryReport callback]
```

1. **Gate.** Fluent `When(...)` conditions are evaluated once; if any is false nothing is discovered.
2. **Scan.** `AssemblyScanner` produces the candidates of each assembly: from the generated manifest when the
   assembly has one, otherwise from the scan cache or an `Assembly.GetTypes()` pass. Four or more assemblies are
   scanned in parallel; the result order is the sequential order.
3. **Filter.** `TypeMetadata` (attributes, read once per `Type`, `inherit: false`) feeds the candidate filter: exclude
   filters, include filters, profile, `IgnoreInTests`, `[ConditionalService]`. Each rejection records a skip reason.
4. **Service type.** `ServiceTypeResolver`: explicit types, then naming conventions, then `I{ClassName}`, then the
   single non-framework interface, then the class itself. Explicit types the class does not implement skip the class.
5. **Plugins.** Run in `Priority`, then `Name` order, each seeing everything found so far; their registrations join
   the same lists.
6. **Register.** Ascending `Order`: keyed, TryAdd and several-service-type handling in `ServiceRegistrar`.
7. **Decorate.** Ascending `Order`: each decorator replaces the last non-keyed registration of its service type.
8. **Validate.** Scope validation when enabled; it throws when `ThrowOnScopeViolation` is set.
9. **Report.** `OnDiscoveryCompleted` receives the `DiscoveryReport`.

Behavior no longer depends on which entry point you pick: `EnablePerformanceOptimizations` only means "use the scan
cache".

## Per-run state

`DiscoveryRun` carries what one discovery needs: the `TimeProvider`, the instruments (static or from the options'
`IMeterFactory`), the `discover` span, the logger and the optional report builder. Time always comes from
`TimeProvider`; nothing reads the system clock directly.

## Process-wide state

| State | Key | Notes |
|---|---|---|
| Attribute metadata (`TypeMetadata`) | `Type`, weak | Immutable; cleared by `PerformanceServiceCollectionExtensions.ClearAllCaches()` |
| Default scan cache (`MemoryAssemblyScanCache`) | `Assembly` instance, weak | Candidate types only, see [Advanced caching](AdvancedCaching.md) |
| Naming convention resolutions | `Type`, weak, per resolver | A collectible assembly is never kept alive |
| Generated manifests (`GeneratedManifestRegistry`) | `Assembly`, weak | Written by module initializers |
| `ActivitySource` and static `Meter` | process | [Telemetry](Telemetry.md) |

Caches are keyed by `Type` or `Assembly` with `ConditionalWeakTable`, so a collectible `AssemblyLoadContext` can unload.

## Modules

| Namespace | What lives there |
|---|---|
| `Attributes` | Registration, open generic, decorator and conditional attributes, `IServiceCondition`, the conditional contexts |
| `Configuration`, `Configuration.FluentConfiguration` | `AutoServiceOptions`, `ServiceRegistrationInfo`, the fluent configuration and its validation |
| `DependencyInjection` | Fluent entry points and builder, `AddAutoDiscoveryInfrastructure`, `VerifyAutoServices` |
| `Architecture`, `Architecture.Conventions` | Plugin contract and coordinator, naming conventions and resolver |
| `Caching` | `IAssemblyScanCache`, `MemoryAssemblyScanCache`, `CacheStatistics` |
| `Performance` | `IOptimizedDiscoveryService`, the metrics collector and summary |
| `Validation` | `ScopeValidator`, `ServiceVerifier` results |
| `Reporting` | `DiscoveryReport` and its vocabulary |
| `Diagnostics` | `AutoServiceDiscoveryTelemetry`, the instruments, `[LoggerMessage]` definitions |
| `SourceGeneration` | Contracts between generated manifests and discovery |
| `Discovery` (internal) | The engine |

The generator and analyzer are a separate project (`FS.AutoServiceDiscovery.Extensions.Generators`, `netstandard2.0`)
packed under `analyzers/dotnet/cs`; see [Source generation](SourceGeneration.md).

## Extension points

| You want to | Use |
|---|---|
| Choose service types by naming | [`INamingConvention`](NamingConventions.md) |
| Register things attributes cannot express | [`IServiceDiscoveryPlugin`](PluginDevelopment.md) |
| Add conditions | `IServiceCondition`, `CustomConditions` ([Conditional registration](ConditionalRegistration.md)) |
| Share or inspect the scan cache | [`IAssemblyScanCache`](AdvancedCaching.md) |
| Observe a run | [`OnDiscoveryCompleted`](DiscoveryReport.md), [telemetry](Telemetry.md), logging |
| Control time and meters in tests | `TimeProvider`, `IMeterFactory` in the options |

## Design decisions

- **One engine, not several.** The 10.x line had separate code paths that disagreed; 11.0 has one.
- **Attributes are not inherited.** Registration is a decision about a concrete class; copying it to subclasses is
  surprising.
- **Registration order is deterministic.** `Order`, then discovery order, which is the same for reflection and the
  manifest.
- **No service provider during registration.** Discovery never calls `BuildServiceProvider`; logging uses a factory
  from the options or an instance already in the collection.
- **Not trim or AOT safe.** Reflection is part of the contract; see [Source generation](SourceGeneration.md).

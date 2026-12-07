# Discovery Report

A `DiscoveryReport` (namespace `FS.AutoServiceDiscovery.Extensions.Reporting`) is the answer to "what did discovery
just do, and why is my class not registered?". It is handed to a callback once per discovery.

```csharp
services.AddAutoServices(options =>
{
    options.OnDiscoveryCompleted = report =>
    {
        Console.WriteLine(report);                        // one line
        Console.WriteLine(report.GenerateTextReport());   // everything
    };
}, typeof(Program).Assembly);
```

Fluent: `.OnDiscoveryCompleted(report => ...)`.

Example output of `GenerateTextReport()`:

```text
=== Discovery Report ===
Operation: Register
Duration: 4.2ms
Assemblies scanned: 1
  MyApp (cache: Generated, 0.4ms)
Services: 3
  IOrderService -> OrderService (Scoped, rule: InterfaceNameConvention)
  IPaymentGateway -> StripeGateway (Scoped, key: stripe, rule: SingleInterface)
  IClock -> SystemClock (Singleton, rule: SingleInterface)
Decorators: 1
  LoggingOrderService decorates IOrderService (order 1)
Skipped: 2
  ConsoleEmailSender: profile_mismatch
  BetaDashboard: condition_failed
```

## When the callback runs

- Once per discovery: every `AddAutoServices*` entry point (plugins included), `ConfigureAutoServices().Apply()` and
  `IOptimizedDiscoveryService.DiscoverServicesAsync`.
- After registration and scope validation, so `ScopeValidation` is filled when it is enabled.
- Also when a fluent `When(...)` condition skipped discovery (`DiscoverySkipped = true`, empty lists).
- **Not** when discovery throws.
- An exception thrown by your callback propagates to the caller. It happens after the discovery run was completed, so
  telemetry shows a successful discovery.

The detail lists are only collected when a callback is set; without one the run holds no report builder and pays
nothing.

## What is in it

| Member | Meaning |
|---|---|
| `Operation` | `DiscoveryOperation.Register` (services were added to a collection) or `Discover` (`IOptimizedDiscoveryService`: what a registration would add) |
| `Duration` | Time of the whole run (measured with `AutoServiceOptions.TimeProvider`) |
| `DiscoverySkipped` | A fluent `When(...)` condition was not satisfied |
| `Assemblies` | `ScannedAssembly`: `Assembly`, `Name`, `CacheResult`, `Duration` |
| `Services` | `ReportedRegistration`: `ServiceType`, `ImplementationType`, `Lifetime`, `ServiceKey`, `Rule`, `Order`; one per service type added |
| `DuplicatesPrevented` | Registrations TryAdd left out because the service type was already registered (same shape as `Services`) |
| `Skipped` | `SkippedCandidate`: the `Type` and the `DiscoverySkipReason` |
| `Decorators` | `AppliedDecorator`: `ServiceType`, `DecoratorType`, `Order` |
| `ScopeValidation` | The `ScopeValidationResult`, or `null` when scope validation is off |
| `ToString()` / `GenerateTextReport()` | A one-line summary / the full text |

`ScanCacheResult`: `Disabled` (no cache in use), `Hit`, `Miss`, `Generated` (read from the compile-time manifest).

`ServiceTypeRule` says how the service type was chosen: `Explicit` (attribute), `NamingConvention`,
`InterfaceNameConvention` (`I{ClassName}`), `SingleInterface`, `Self`, `Plugin`.

`DiscoverySkipReason` (and the tag value from `reason.ToTag()`): `TypeExcluded` (`type_excluded`), `TypeNotIncluded`
(`type_not_included`), `ProfileMismatch` (`profile_mismatch`), `TestExcluded` (`test_excluded`), `ConditionFailed`
(`condition_failed`), `GenericDefinition` (`generic_definition`), `NoServiceType` (`no_service_type`),
`InvalidDecorator` (`invalid_decorator`), `DecoratorTargetMissing` (`decorator_target_missing`),
`InvalidServiceType` (`invalid_service_type`), `AmbiguousAttribute` (`ambiguous_attribute`). The same vocabulary is the
`fs.auto_service_discovery.skip.reason` metric tag ([Telemetry](Telemetry.md)).

## `IOptimizedDiscoveryService`

The report of `DiscoverServicesAsync` has `Operation = Discover`: `Services` lists what a registration would add and
`Decorators` the decorators found rather than applied, so `decorator_target_missing` cannot occur there.

## Recipes

Fail a test when something was skipped unexpectedly:

```csharp
var skipped = new List<SkippedCandidate>();
new ServiceCollection().AddAutoServices(options => options.OnDiscoveryCompleted = report => skipped.AddRange(report.Skipped), typeof(Program).Assembly);
Assert.Empty(skipped.Where(s => s.Reason is DiscoverySkipReason.InvalidServiceType or DiscoverySkipReason.AmbiguousAttribute));
```

Log which rule picked each service type:

```csharp
services.AddAutoServices(options => options.OnDiscoveryCompleted = report =>
{
    foreach (var service in report.Services.Where(s => s.Rule == ServiceTypeRule.Self))
        Console.WriteLine($"{service.ImplementationType.Name} is registered as itself; name a service type?");
}, typeof(Program).Assembly);
```

For a check that every registered class can be constructed, use [`VerifyAutoServices`](Verification.md).

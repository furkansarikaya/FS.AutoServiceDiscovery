# Scope Validation

A *captive dependency* is a long-lived service that holds on to a shorter-lived one: a singleton that takes a scoped
service in its constructor keeps the first scope's instance for the life of the application. Scope validation finds
these in the service collection, before any provider is built.

## Violations and warnings

| Consumer | Dependency | Result |
|---|---|---|
| Singleton | Scoped | **Violation**: `IsValid` is `false` |
| Singleton | Transient | **Warning**: the transient lives as long as the singleton |
| anything else | | not reported |

## Enabling it

```csharp
services.AddAutoServices(options =>
{
    options.EnableScopeValidation = true;      // log violations and warnings (events 501 / 500)
    options.ThrowOnScopeViolation = true;      // and throw InvalidOperationException on a violation
}, typeof(Program).Assembly);
```

Fluent: `.WithScopeValidation(throwOnViolation: true)`. Validation runs after services and decorators are registered,
and throws `InvalidOperationException("Scope validation failed with N violation(s): ...")` listing every violation.
The result is also in the [discovery report](DiscoveryReport.md) (`ScopeValidation`).

## Calling the validator directly

`ScopeValidator` (namespace `FS.AutoServiceDiscovery.Extensions.Validation`) validates **any** service collection,
not only what discovery registered:

```csharp
var result = ScopeValidator.ValidateScopes(services);

foreach (var violation in result.Violations)
    Console.WriteLine($"{violation.ConsumerType.Name} ({violation.ConsumerLifetime}) -> {violation.DependencyType.Name} ({violation.DependencyLifetime}): {violation.Message}");

foreach (var warning in result.Warnings)
    Console.WriteLine(warning.Message);
```

`ScopeValidationResult` has `IsValid`, `Violations` (`ScopeViolation`) and `Warnings` (`ScopeWarning`); each entry
has `ConsumerType`, `DependencyType`, `ConsumerLifetime`, `DependencyLifetime` and `Message`. For a test that checks
more than lifetimes, use [`VerifyAutoServices`](Verification.md), which includes this validation.

## What is checked

The validator reads the public constructor with the most parameters of every registered implementation type, and
compares each parameter with its registration:

- **Keyed and non-keyed registrations are separate.** A keyed registration never stands for a non-keyed dependency; a
  `[FromKeyedServices(key)]` parameter looks only among registrations with that key, and keyed consumers are checked.
- **The last registration wins**, as in the container.
- **`IEnumerable<T>`** checks every registration of `T`: Scoped if any is scoped, else Transient if any is transient.
- **A closed generic** dependency (`IRepository<User>`) falls back to its open generic registration (`IRepository<>`).
- **Decorators** registered by discovery are checked: the decorator and the type it wraps, each with its own
  constructor. The decorator's inner parameter is skipped.
- **Shared instances** of classes with several service types are checked once, as the class they are.
- Factory and instance registrations whose implementation type is unknown are not checked.

## Typical setup

Enable it in development and in the test that builds your container, and keep it out of production startup, where it
costs constructor reflection for nothing:

```csharp
public static class ContainerSetup
{
    public static IServiceCollection AddApplication(this IServiceCollection services, bool development) =>
        services.AddAutoServices(options =>
        {
            options.EnableScopeValidation = development;
            options.ThrowOnScopeViolation = development;
        }, typeof(ContainerSetup).Assembly);
}
```

## Telemetry

`fs.auto_service_discovery.scope_validation.duration` (histogram, seconds),
`fs.auto_service_discovery.scope.violations` (`{violation}`) and `fs.auto_service_discovery.scope.warnings`
(`{warning}`); the counters are recorded only when non-zero. See [Telemetry](Telemetry.md).

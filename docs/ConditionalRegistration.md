# Conditional Registration

`[ConditionalService]` registers a class only when its condition holds. It can be repeated on a class: **every**
condition must hold. It applies to `[ServiceRegistration]` classes, `[OpenGenericRegistration]` classes and
`[DecoratorService]` classes. Conditions are evaluated once, while discovery runs, with the configuration you pass in
the options.

## Configuration key and value

```csharp
[ServiceRegistration(ServiceLifetime.Singleton)]
[ConditionalService("Cache:Provider", "Redis")]
public class RedisCacheProvider : ICacheProvider;

[ServiceRegistration(ServiceLifetime.Singleton)]
[ConditionalService("Cache:Provider", "Memory")]
public class MemoryCacheProvider : ICacheProvider;
```

```csharp
services.AddAutoServices(options => options.Configuration = configuration, typeof(Program).Assembly);
```

The value of the key is compared with the expected value, ignoring case. A missing key, or no `Configuration` in the
options, means the condition is false.

## Condition types

For anything else, implement `IServiceCondition` and name the type:

```csharp
public class StagingBetaCondition : IServiceCondition
{
    public bool Evaluate(IConditionalContext context) =>
        context.Environment.IsStaging() && context.FeatureEnabled("Beta");
}

[ServiceRegistration(ServiceLifetime.Scoped)]
[ConditionalService(typeof(StagingBetaCondition))]
public class BetaDashboard : IBetaDashboard;

[ServiceRegistration(ServiceLifetime.Scoped)]
[ConditionalService<StagingBetaCondition>]
public class BetaReports : IBetaReports;
```

`[ConditionalService<TCondition>]` (`where TCondition : class, IServiceCondition, new()`) is the same with the
requirements checked by the compiler. A condition type needs to be a non-abstract, non-generic class implementing
`IServiceCondition` with a public parameterless constructor; one instance is created per attribute.
`[ConditionalService(typeof(X))]` with an unusable type, or a constructor that throws, makes the condition fail with
an `InvalidOperationException` that discovery logs as a warning (event 102); the class is not registered. The analyzer
reports unusable types at build time ([ASD005](SourceGeneration.md#analyzer-diagnostics)).

Attribute arguments cannot be lambdas, so there is no expression form; the 10.x
`ConditionalServiceAttribute(Expression<Func<IConditionalContext, bool>>)` constructor was removed.

## The context

`IConditionalContext` (namespace `FS.AutoServiceDiscovery.Extensions.Attributes`):

| Member | Meaning |
|---|---|
| `Configuration` | The `IConfiguration` from `AutoServiceOptions.Configuration` (may be `null`) |
| `Environment` | `IEnvironmentContext`: `Name`, `IsDevelopment()`, `IsProduction()`, `IsStaging()`, `Is(name)`, `IsAnyOf(...)`; names compare case-insensitively |
| `FeatureFlags` | `IFeatureFlagContext`: `IsEnabled(flag)`, `IsEnabledFor(flag, context)`, `GetFlagValue<T>(flag, default)`; reads `FeatureFlags:{flag}` from the configuration |
| `FeatureEnabled(name)` | Shortcut for `FeatureFlags.IsEnabled(name)` (false without configuration) |
| `GetConfigValue<T>(key, default)` | Typed configuration value; `default` for a missing key or a failed conversion |
| `EvaluateCustomCondition(name)` | Runs a named condition from `AutoServiceOptions.CustomConditions` (false when unknown) |
| `CustomProperties` | A dictionary for your own data |

The environment name is `AutoServiceOptions.EnvironmentName` when set (fluent `WithEnvironment(name)`), else
`ASPNETCORE_ENVIRONMENT`, else `DOTNET_ENVIRONMENT`, else `Testing` when `IsTestEnvironment` is set, else
`Production`. Fluent `When(context => context.Environment == ...)` sees the same name.

## Custom conditions

`AutoServiceOptions.CustomConditions` maps a name to a `Func<IConditionalContext, bool>`. Condition types reach it
with `EvaluateCustomCondition`:

```csharp
public class TenantReadyCondition : IServiceCondition
{
    public bool Evaluate(IConditionalContext context) => context.EvaluateCustomCondition("tenant-ready");
}

[ServiceRegistration(ServiceLifetime.Scoped)]
[ConditionalService<TenantReadyCondition>]
[ConditionalService("Tenants:Enabled", "true")]
public class TenantService : ITenantService;
```

```csharp
services.AddAutoServices(options =>
{
    options.Configuration = configuration;
    options.CustomConditions["tenant-ready"] = context => context.GetConfigValue("Tenant:Ready", false);
}, typeof(Program).Assembly);
```

## Fluent `When`

The fluent builder gates the **whole discovery**, not single classes:

```csharp
services.ConfigureAutoServices()
    .FromAssemblies(typeof(Program).Assembly)
    .WithConfiguration(configuration)
    .When("Features:AutoDiscovery", "true")
    .When(context => !context.IsTestEnvironment)
    .Apply();
```

Every `When` condition must be true; otherwise discovery registers nothing (attribute services, decorators and
plugins alike), logs event 100, and the [report](DiscoveryReport.md) has `DiscoverySkipped = true`. See
[Fluent configuration](FluentConfiguration.md).

## When a condition fails

A class whose condition is false, or throws, is skipped and counted with skip reason `condition_failed`. The reason is
in the [discovery report](DiscoveryReport.md) and in `fs.auto_service_discovery.services.skipped`
([Telemetry](Telemetry.md)).

Plugins: the `Profile`, `IgnoreInTests` and `ConditionalAttributes` of a `ServiceRegistrationInfo` a plugin returns are
evaluated like the attributes of the same names, with the same skip reasons (see [Plugin development](PluginDevelopment.md#what-happens-to-plugin-registrations)).

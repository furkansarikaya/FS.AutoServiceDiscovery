# Fluent Configuration

The fluent builder (namespace `FS.AutoServiceDiscovery.Extensions.DependencyInjection`) builds the same
`AutoServiceOptions` as `AddAutoServices(options => ...)` and runs the same discovery. Use it when the configuration
is easier to read as a chain, or for the settings only it offers (`When`, naming conventions, plugins, validation
rules).

```csharp
services.ConfigureAutoServices()
    .FromAssemblies(typeof(Program).Assembly)
    .WithProfile("Production")
    .WithConfiguration(configuration)
    .ExcludeNamespaces("MyApp.Internal.*")
    .WithDefaultLifetime(ServiceLifetime.Scoped)
    .WithScopeValidation(throwOnViolation: true)
    .Apply();
```

Nothing happens until `Apply()`, which validates the configuration, runs discovery and returns the
`IServiceCollection`.

## Entry points

| Method | Starts with |
|---|---|
| `ConfigureAutoServices()` | no assemblies; `Apply()` scans the calling assembly when you add none |
| `ConfigureAutoServicesFromCurrentAssembly()` | the calling assembly |
| `ConfigureAutoServicesFromAssemblies(params Assembly[])` | the given assemblies |

## Methods

| Method | Effect |
|---|---|
| `FromAssemblies(params Assembly[])` | Add assemblies (duplicates ignored) |
| `FromAssemblyPaths(params string[])` | Load `.dll`/`.exe` files with `Assembly.LoadFrom`; other extensions and missing files throw |
| `FromCurrentDomain(Func<Assembly, bool>? filter = null)` | Every loaded assembly; the default filter drops dynamic ones, ones without a location, and `System.*` / `Microsoft.*` |
| `WithProfile(string)` / `WithProfile(Func<ConfigurationContext, string>)` | Active profile; the last call wins |
| `When(Func<ConfigurationContext, bool>)` / `When(key, value)` | Gate for the whole discovery, see below |
| `ExcludeTypes(Func<Type, bool>)` / `IncludeOnlyTypes(Func<Type, bool>)` | Type filters; exclude wins |
| `ExcludeNamespaces(params string[])` | `"MyApp.Internal"` matches that namespace; `"MyApp.Internal.*"` (or `"MyApp.Internal*"`) matches it and its children, not `MyApp.InternalTools` |
| `WithDefaultLifetime(ServiceLifetime)` | Lifetime of attributes declared without one |
| `WithNamingConvention(INamingConvention)` / `WithNamingConvention<T>()` | See [Naming conventions](NamingConventions.md); `T` needs a public parameterless constructor and is created immediately |
| `WithPlugin(IServiceDiscoveryPlugin)` / `WithPlugin<T>()` | See [Plugins](PluginDevelopment.md); same constructor rule |
| `WithPerformanceOptimizations(bool = true)` | Sets `EnablePerformanceOptimizations` and `EnableParallelProcessing` |
| `WithLogging(bool = true)` | `EnableLogging`; `false` silences every discovery message |
| `WithLoggerFactory(ILoggerFactory)` | Where discovery logs |
| `WithTimeProvider(TimeProvider)` | Clock for durations |
| `WithMeterFactory(IMeterFactory)` | Meter isolation, see [Telemetry](Telemetry.md) |
| `OnDiscoveryCompleted(Action<DiscoveryReport>)` | See [Discovery report](DiscoveryReport.md) |
| `ForTestEnvironment(bool = true)` | `IsTestEnvironment` |
| `WithEnvironment(string)` | Environment name for `When` and `[ConditionalService]`; overrides the environment variables |
| `WithConfiguration(IConfiguration)` | Configuration for conditions and `When` |
| `WithValidation(Func<ConfigurationContext, ConfigurationValidationResult>)` | Your own validation rule, run by `Apply()` |
| `WithScopeValidation(bool throwOnViolation = false)` | See [Scope validation](ScopeValidation.md) |
| `WithTryAdd(bool = true)` | `UseTryAddByDefault` |
| `Apply()` | Validate, discover, register |

`WithScopeValidation` and `WithTryAdd` exist on the builder only. `IFluentAutoServiceConfiguration` (the interface the
builder wraps) has everything else plus `BuildOptions()`, `Assemblies` and `Context`; call `BuildOptions()` to get an
`AutoServiceOptions` from a configuration without running it.

## `When`: gate the whole discovery

```csharp
services.ConfigureAutoServices()
    .FromAssemblies(typeof(Program).Assembly)
    .WithConfiguration(configuration)
    .When("Features:AutoDiscovery", "true")
    .When(context => context.GetConfigurationValue("Features:Level", 0) >= 2)
    .Apply();
```

All `When` conditions are evaluated once against the final context. If any is false, `Apply()` registers nothing and
the [report](DiscoveryReport.md) says `DiscoverySkipped`. The key/value form compares case-insensitively.
For per-class conditions use [`[ConditionalService]`](ConditionalRegistration.md).

`ConfigurationContext` (namespace `FS.AutoServiceDiscovery.Extensions.Configuration.FluentConfiguration`):

| Member | Meaning |
|---|---|
| `Configuration`, `ServiceCollection` | What the builder was given (`WithConfiguration`, the collection `Apply()` runs on) |
| `Environment`, `IsTestEnvironment`, `ActiveProfile` | Resolved environment name (below), `ForTestEnvironment`, `WithProfile` |
| `GetConfigurationValue<T>(key, default)` / `HasConfigurationValue(key)` | Typed read; `default` without configuration or on a failed conversion |
| `SetProperty(key, value)` / `GetProperty<T>(key, default)` | A property bag for your own data, stored in `AdditionalProperties` |
| `CreatedAt` | When the context was created |
| `CreateSnapshot()` | A copy with its own property bag |
| `IsValid()` | `true` when a service collection or a configuration is present |
| `ToString()` | One line listing what is set |

`Environment` is the name given to `WithEnvironment`, else `ASPNETCORE_ENVIRONMENT`, else `DOTNET_ENVIRONMENT`, else
`Testing` after `ForTestEnvironment()`, else `Production`: the same name `[ConditionalService]` conditions see (see
[Conditional registration](ConditionalRegistration.md#the-context)).

```csharp
services.ConfigureAutoServices()
    .FromAssemblies(typeof(Program).Assembly)
    .WithEnvironment("Staging")                              // optional: defaults to the environment variables
    .When(context => context.Environment == "Staging")
    .Apply();
```

## Validation

`Apply()` fails with `InvalidOperationException("Configuration validation failed: ...")` when an assembly cannot be
processed or when one of your rules reports an error (calling `BuildOptions()` directly on a configuration without
assemblies fails too). An assembly with partially loadable types is only a warning.

```csharp
services.ConfigureAutoServices()
    .FromAssemblies(typeof(Program).Assembly)
    .WithConfiguration(configuration)
    .WithValidation(context =>
        context.HasConfigurationValue("ConnectionStrings:Default")
            ? ConfigurationValidationResult.Success("connection string")
            : ConfigurationValidationResult.Failure("ConnectionStrings:Default is missing", "connection string"))
    .Apply();
```

`ConfigurationValidationResult`:

| Member | Meaning |
|---|---|
| `Success(ruleName?)`, `Failure(error, ruleName?)`, `SuccessWithWarnings(warnings[], ruleName?)` | Factories |
| `AddError`, `AddWarning`, `AddInformation`, `AddMetadata(key, value)`, `Merge(other)` | Build one up; they return the result, so calls chain. `AddError` sets `IsValid = false` |
| `IsValid`, `Errors`, `Warnings`, `Information` | The outcome and its messages |
| `ValidationRuleName`, `Metadata` | Which rule produced it, plus your own data |
| `HasMessages`, `TotalIssueCount` | Any message at all / errors plus warnings |
| `Severity` | `ValidationSeverity`: `Error` if there are errors, else `Warning`, else `Information`, else `Success` |
| `GenerateReport()` / `ToString()` | Text for logs / one line |

Specifying both include and exclude type filters adds a warning: a type must match an include filter and no exclude
filter.

## Plugins and conventions from the fluent builder

`WithNamingConvention` and `WithPlugin` apply to `Apply()` only. The plain `AddAutoServices(...)` has no convention
parameter; `AddAutoServicesWithPlugin(s)` is its plugin counterpart ([Plugins](PluginDevelopment.md)).

# Naming Conventions

When a class does not name its service type, discovery has to guess it. The built-in guess is
`I{ClassName}`, then the single non-framework interface, then the class itself (see
[Getting started](GettingStarted.md#what-gets-registered)). A naming convention lets you replace the guess for your
own code base, for example `OrderServiceImpl` -> `IOrderService`.

## Writing a convention

Implement `INamingConvention` (namespace `FS.AutoServiceDiscovery.Extensions.Architecture.Conventions`):

| Member | Meaning |
|---|---|
| `Name` | Display name, also the key of its statistics |
| `Priority` | Lower runs first |
| `CanApplyTo(Type)` | Quick check; when `false` the convention is not asked |
| `ResolveServiceType(Type implementationType, IEnumerable<Type> availableInterfaces)` | The service type, or `null` to leave it to the next convention |

`availableInterfaces` are the interfaces the class implements without the framework ones (`System`, `System.*`,
`Microsoft.*`).

```csharp
public class ImplSuffixConvention : INamingConvention
{
    public string Name => "Impl suffix";

    public int Priority => 5;

    public bool CanApplyTo(Type implementationType) => implementationType.Name.EndsWith("Impl", StringComparison.Ordinal);

    public Type? ResolveServiceType(Type implementationType, IEnumerable<Type> availableInterfaces)
    {
        var expected = "I" + implementationType.Name[..^"Impl".Length];
        return availableInterfaces.FirstOrDefault(i => i.Name == expected);
    }
}
```

## Using it

```csharp
services.ConfigureAutoServices()
    .FromAssemblies(typeof(Program).Assembly)
    .WithNamingConvention<ImplSuffixConvention>()           // or WithNamingConvention(new ImplSuffixConvention())
    .Apply();
```

The generic overload needs a public parameterless constructor and creates the instance immediately.

Order of decisions for one class:

1. An explicit `ServiceType`/`ServiceTypes`/`[ServiceRegistration<T>]` always wins.
2. Your conventions, lowest `Priority` first; the first one returning a type wins. An exception thrown by a
   convention is swallowed and the next convention is tried.
3. The built-in `I{ClassName}` / single interface / self rules.

For `[OpenGenericRegistration]` classes a closed generic answer (`IRepository<T>`) is converted to its definition
(`IRepository<>`).

## The resolver

`NamingConventionResolver` (`INamingConventionResolver`) orders the conventions, caches each answer per `Type`
(weakly, so collectible assemblies can unload; two types with the same name from different assemblies never share an
entry) and keeps statistics: `GetStatistics()` returns attempts, successes, failures and per-convention consultation
counts, success rates and execution time.

`StandardInterfacePrefixConvention` (`Priority` 10) is the `I{ClassName}` rule as a convention. The fluent builder
uses only the conventions you add. When you resolve `IOptimizedDiscoveryService` from the container
([Performance](PerformanceOptimization.md)), it uses the container's `INamingConventionResolver`, which holds the
standard convention plus the ones you registered:

```csharp
services.AddAutoDiscoveryInfrastructure(options => options.AddNamingConvention<ImplSuffixConvention>());
// or: services.AddNamingConvention<ImplSuffixConvention>();
```

## Tips

- Return only interfaces from `availableInterfaces`; returning other types makes the container reject the descriptor.
- Keep `CanApplyTo` cheap; it runs for every candidate class.
- Test a convention on its own: it is a plain class (`new ImplSuffixConvention().ResolveServiceType(typeof(OrderServiceImpl), typeof(OrderServiceImpl).GetInterfaces())`).
- Use the [discovery report](DiscoveryReport.md): `ReportedRegistration.Rule` is `NamingConvention` when a convention decided.

# Open Generics

`[OpenGenericRegistration]` registers a generic type definition so the container closes it for every requested type
argument: `IRepository<Customer>` resolves to `Repository<Customer>`, `IRepository<Order>` to `Repository<Order>`, and
so on.

```csharp
public interface IRepository<T>;

[OpenGenericRegistration(ServiceLifetime.Scoped)]
public class Repository<T> : IRepository<T>;
```

It is registered as `IRepository<>` -> `Repository<>` (scoped). The attribute is for generic type definitions only; a
non-generic class carrying it is ignored. `[ServiceRegistration]` on a generic class is skipped with a warning (see
[Service registration](ServiceRegistration.md#generic-type-definitions)).

## Properties

| Property | Default | Meaning |
|---|---|---|
| `Lifetime` | `null` | Constructor argument; `null` falls back to `AutoServiceOptions.DefaultLifetime` |
| `ServiceType` | `null` | Explicit open generic service type, for example `typeof(IReadStore<>)` |
| `UseTryAdd` | `false` | See [TryAdd](TryAddPattern.md); `UseTryAddByDefault` applies too |
| `Order` | `0` | Registration order |
| `Profile` | `null` | Only registered when the active profile matches |

`[ConditionalService]` applies to open generic registrations as well.

## Which service type

1. `ServiceType`, when given
2. a naming convention you configured
3. an implemented interface whose name, without its generic arity, is `I{ClassName}` (`Repository<T>` and
   `IRepository<T>`)
4. the only generic interface the class implements

When none of these gives a single answer the class is not registered (Debug event 104, skip reason `no_service_type`).

```csharp
public interface IReadStore<T>;
public interface IWriteStore<T>;

[OpenGenericRegistration(ServiceLifetime.Singleton, ServiceType = typeof(IReadStore<>))]
public class InMemoryStore<T> : IReadStore<T>, IWriteStore<T>;

public interface IMapper<TIn, TOut>;

[OpenGenericRegistration(ServiceLifetime.Transient)]
public class Mapper<TIn, TOut> : IMapper<TIn, TOut>;
```

## Limits

- One service type per class: there is no `ServiceTypes` or `ServiceKey` on `[OpenGenericRegistration]`.
- Decorators cannot decorate an open generic service type (the analyzer reports
  [ASD001](SourceGeneration.md#analyzer-diagnostics) for it).
- Generic constraints are enforced by the container when a closed type is requested, not at registration. Scope
  validation falls back to an open generic registration for a closed generic dependency, and
  [`VerifyAutoServices`](Verification.md) does the same; neither checks constraints.

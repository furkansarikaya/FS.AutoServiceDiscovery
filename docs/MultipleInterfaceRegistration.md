# Multiple Service Types

`ServiceTypes` registers one class under several service types.

```csharp
public interface IDocumentReader;
public interface IDocumentWriter;

[ServiceRegistration(ServiceLifetime.Scoped, ServiceTypes = new[] { typeof(IDocumentReader), typeof(IDocumentWriter) })]
public class DocumentStore : IDocumentReader, IDocumentWriter;
```

`ServiceTypes` wins over `ServiceType`. Every listed type must be implemented by the class; if one is not, the whole
class is skipped with a warning (event 107, skip reason `invalid_service_type`, analyzer
[ASD002](SourceGeneration.md#analyzer-diagnostics)).

## One instance or several

| Lifetime | Result |
|---|---|
| `Singleton` | One instance behind every service type |
| `Scoped` | One instance per scope behind every service type |
| `Transient` | Every resolution creates a new instance, whichever service type is asked for |

For singleton and scoped classes the class is registered once (under an internal key) and each service type forwards
to that registration with a factory descriptor, so `IDocumentReader` and `IDocumentWriter` resolve the same object.
Those forwarding descriptors have no `ImplementationType`. Transient classes get one ordinary type registration per
service type.

```csharp
public static class SharedInstanceCheck
{
    public static bool SameObject(IServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var reader = scope.ServiceProvider.GetRequiredService<IDocumentReader>();
        var writer = scope.ServiceProvider.GetRequiredService<IDocumentWriter>();
        return ReferenceEquals(reader, writer);                // true for Scoped and Singleton
    }
}
```

## With other features

- **Keys.** `ServiceKey` applies to every service type.
- **TryAdd.** Decided per service type: when one of them is already registered only that one is left out.
- **Decorators.** A decorator wraps the registration of its own service type only.
- **Report.** Each service type is one `ReportedRegistration` (rule `Explicit`), see [Discovery report](DiscoveryReport.md).

# Verifying Registrations in a Test

`VerifyAutoServices` checks a service collection without building a service provider (this package does not reference
a container implementation). Call it in a test, after everything is registered:

```csharp
var services = new ServiceCollection();
services.AddAutoServices(typeof(Program).Assembly);

services.VerifyAutoServices().ThrowIfInvalid();
```

`VerifyAutoServices` (extension in namespace `FS.AutoServiceDiscovery.Extensions.DependencyInjection`) returns a
`ServiceVerificationResult` (namespace `FS.AutoServiceDiscovery.Extensions.Validation`):

| Member | Meaning |
|---|---|
| `IsValid` | No unsatisfied dependency and no scope violation |
| `Errors` | `ServiceVerificationError`: `ConsumerType`, `ServiceType`, `ServiceKey`, `ParameterName`, `MissingDependency`, `MissingDependencyKey`, `Message` |
| `ScopeValidation` | The [scope validation](ScopeValidation.md) result, or `null` when turned off |
| `VerifiedCount` | Implementation types checked |
| `ThrowIfInvalid()` | Throws `InvalidOperationException` with the text report |
| `GenerateTextReport()` / `ToString()` | Full text / one line |

It verifies **every registration of the collection whose implementation type is known** (keyed or not, decorated
ones included), not only those discovery added.

## Options

```csharp
var result = services.VerifyAutoServices(options =>
{
    options.ValidateScopes = true;                         // default: also run scope validation
    options.AssumeAvailable.Add(typeof(ILogger<>));        // services the host adds when it builds the provider
    options.AssumeAvailable.Add(typeof(TimeProvider));
});

Console.WriteLine(result.GenerateTextReport());
```

`AssumeAvailable` accepts types, open generics included. Use it for what the host registers on its own (logging,
options, `TimeProvider`, `IConfiguration`, your `DbContext`) so that only real gaps are reported.

## What satisfies a constructor parameter

A class passes when **at least one public constructor** can be fully satisfied. A parameter is satisfied by:

- a registration of its type, or, for a closed generic (`IRepo<User>`), an open generic registration (`IRepo<>`);
- for `[FromKeyedServices(key)]`, a registration with that key (`KeyedService.AnyKey` included);
- `[ServiceKey]` on a keyed registration;
- a default value or an optional parameter;
- `IEnumerable<T>` (it may be empty);
- container services: `IServiceProvider`, `IServiceScopeFactory`, `IServiceProviderIsService`,
  `IServiceProviderIsKeyedService`, `IKeyedServiceProvider`;
- a type in `AssumeAvailable`.

A decorator is verified without its inner parameter. Abstract classes and classes without a public constructor are
reported.

## Limits

- Registrations made with a **factory or an instance** are opaque: what they construct is not checked, but they count
  as available dependencies.
- Constructor choice is approximated: the container's ambiguity errors between two satisfiable constructors are not
  reported.
- Generic constraints, and the lifetimes of services created inside factories, are not checked.
- Scope rules are those of `ScopeValidator` ([Scope validation](ScopeValidation.md)).

## Typical test

```csharp
public class ContainerTests
{
    [Fact]
    public void Every_registered_service_can_be_constructed()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAutoServices(options => options.IsTestEnvironment = true, typeof(Program).Assembly);

        var result = services.VerifyAutoServices(options => options.AssumeAvailable.Add(typeof(IConfiguration)));

        Assert.True(result.IsValid, result.GenerateTextReport());
    }
}
```

A failing run reads like:

```text
Service verification failed: 12 implementations checked, 1 unsatisfied, 0 scope violations
  'OrderService' (registered as 'IOrderService') needs 'IPaymentGateway' for parameter 'gateway', which is not registered.
```

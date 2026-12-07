# Keyed Services

Keyed services let several implementations of one service type live in the container, each registered under a key.
Set `ServiceKey` on `[ServiceRegistration]`; the key can be any object (a string, an enum, a number).

```csharp
public interface IPaymentGateway
{
    string Name { get; }
}

[ServiceRegistration(ServiceLifetime.Scoped, ServiceKey = "stripe")]
public class StripeGateway : IPaymentGateway
{
    public string Name => "stripe";
}

[ServiceRegistration(ServiceLifetime.Scoped, ServiceKey = "paypal")]
public class PaypalGateway : IPaymentGateway
{
    public string Name => "paypal";
}

[ServiceRegistration(ServiceLifetime.Singleton, ServiceKey = 42)]
public class NumberedChannel : INumberedChannel;
```

The registration is a keyed descriptor (`ServiceDescriptor.ServiceKey` is set), so a plain
`GetService<IPaymentGateway>()` does not return it.

## Resolving

```csharp
public class CheckoutService([FromKeyedServices("stripe")] IPaymentGateway gateway)
{
    public string Provider => gateway.GetType().Name;
}

public class GatewayLookup(IServiceProvider provider)
{
    public IPaymentGateway For(string name) => provider.GetRequiredKeyedService<IPaymentGateway>(name);
}
```

`FromKeyedServicesAttribute` and `GetRequiredKeyedService` come from `Microsoft.Extensions.DependencyInjection`.

## With other features

- **Several service types.** Every service type of the class is registered under the same key.
- **TryAdd.** `UseTryAdd = true` skips a keyed registration only when the same service type is already registered
  under the same key.
- **Decorators.** A decorator wraps the last *non-keyed* registration of its service type. Keyed registrations are
  separate services and are never replaced; when only keyed registrations exist the decorator is skipped with a
  warning (skip reason `decorator_target_missing`).
- **Open generics.** `[OpenGenericRegistration]` has no `ServiceKey`.
- **Scope validation and verification.** Keyed consumers and `[FromKeyedServices]` parameters are checked: a keyed
  parameter is satisfied only by a registration with that key (`VerifyAutoServices` also accepts
  `KeyedService.AnyKey`). See
  [Scope validation](ScopeValidation.md) and [Verification](Verification.md).
- **Telemetry.** `fs.auto_service_discovery.services.registered` carries `fs.auto_service_discovery.service.keyed`.

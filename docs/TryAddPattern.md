# TryAdd

`TryAdd` registers a service only when no registration for the same service type exists yet. It is how modules and
libraries offer defaults the application can override.

## Per class

```csharp
[ServiceRegistration(ServiceLifetime.Singleton, UseTryAdd = true)]
public class DefaultTryAddCache : ITryAddCache;
```

When `ITryAddCache` is already in the collection (registered before `AddAutoServices` ran, or by a class with a lower
`Order`), this class is skipped and the skip is counted as a duplicate prevented.

## For every registration

```csharp
services.AddAutoServices(options => options.UseTryAddByDefault = true);
```

Fluent form: `.WithTryAdd()`. `UseTryAddByDefault` applies to plain registrations, open generic registrations and
registrations returned by plugins.

## Which class wins

Registrations are added in ascending `Order`, so the lowest `Order` wins among several `UseTryAdd` classes for one
service type, regardless of declaration order:

```csharp
[ServiceRegistration(ServiceLifetime.Singleton, UseTryAdd = true, Order = 2)]
public class SecondaryFallbackPolicy : IFallbackPolicy;

[ServiceRegistration(ServiceLifetime.Singleton, UseTryAdd = true, Order = 1)]
public class PrimaryFallbackPolicy : IFallbackPolicy;
```

## Overriding a default from the application

```csharp
var services = new ServiceCollection();
services.AddSingleton<IOverridableMailer, CustomMailer>();      // the application's own choice, registered first
services.AddAutoServices(options => options.UseTryAddByDefault = true, typeof(Program).Assembly);
```

## Details

- A TryAdd registration of a class with several service types is decided per service type.
- Keyed registrations are compared by service type and key.
- `UseTryAdd` only looks at what is already in the collection; registrations added *after* discovery are not
  prevented.
- Prevented duplicates are visible in the [discovery report](DiscoveryReport.md) (`DuplicatesPrevented`), as log event
  301 (Debug) and as `fs.auto_service_discovery.services.duplicates_prevented` ([Telemetry](Telemetry.md)).

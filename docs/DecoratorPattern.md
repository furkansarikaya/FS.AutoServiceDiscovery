# Decorators

A decorator implements the same service type as the class it wraps, takes the inner instance as a constructor
parameter and adds behavior around it. Mark it with `[DecoratorService]`.

```csharp
public interface IMessageSender
{
    string Send(string message);
}

[ServiceRegistration(ServiceLifetime.Scoped)]
public class MessageSender : IMessageSender
{
    public string Send(string message) => message;
}

[DecoratorService(typeof(IMessageSender))]
public class LoggingMessageSender(IMessageSender inner, ILogger<LoggingMessageSender> logger) : IMessageSender
{
    public string Send(string message)
    {
        logger.LogInformation("Sending {Message}", message);
        return inner.Send(message);
    }
}
```

Resolving `IMessageSender` returns a `LoggingMessageSender` around a `MessageSender`. The generic form is
`[DecoratorService<IMessageSender>]` (`where TService : class`). Both forms have `Order` and `Profile`; both expose the decorated type as `DecoratedServiceType`.

## How it is applied

After all services are registered, decorators are applied in ascending `Order`. Each decorator replaces the **last
non-keyed registration** of its service type with a factory descriptor: it keeps the lifetime of the registration it
wraps, creates the inner instance the way that registration did, and builds the decorator with
`ActivatorUtilities`, so extra constructor parameters (here `ILogger<>`) come from the container. The inner
parameter is matched by type; the decorator's constructor is resolved once, not on every resolution.

## Several decorators

```csharp
[DecoratorService(typeof(IMessageSender), Order = 1)]
public class RetryingMessageSender(IMessageSender inner) : IMessageSender
{
    public string Send(string message) => inner.Send(message);
}

[DecoratorService<IMessageSender>(Order = 2)]
public class MeteredMessageSender(IMessageSender inner) : IMessageSender
{
    public string Send(string message) => inner.Send(message);
}
```

`Order = 1` wraps the service first and `Order = 2` wraps that, so the outermost decorator is the one with the
highest `Order`: `MeteredMessageSender(RetryingMessageSender(MessageSender))`.

## Profiles and conditions

A decorator with a `Profile` is only applied when the active profile matches. `[ConditionalService]` on a decorator
class is evaluated too; a decorator whose condition fails is skipped.

## When a decorator is skipped

| Situation | Log event | Skip reason |
|---|---|---|
| The class does not implement the decorated type (an open generic type cannot be decorated) | 103 (Warning) | `invalid_decorator` |
| No non-keyed registration of the decorated type exists | 302 (Warning) | `decorator_target_missing` |
| Plain and generic `[DecoratorService]` on one class | 106 (Warning) | `ambiguous_attribute` |

The analyzer reports the first and third at build time ([ASD001, ASD003](SourceGeneration.md#analyzer-diagnostics)).
Applied decorators appear in the [discovery report](DiscoveryReport.md) (`Decorators`) and in the
`fs.auto_service_discovery.decorators.applied` metric.

## Scope validation

Scope validation and [`VerifyAutoServices`](Verification.md) look through decorators: the decorator and the type it
wraps are both checked as consumers, and the decorator is checked without its inner parameter.

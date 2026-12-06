namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Decorators;

/// <summary>Anchor type used by tests to get hold of this fixture assembly.</summary>
public static class DecoratorsFixture
{
    public static System.Reflection.Assembly Assembly => typeof(DecoratorsFixture).Assembly;
}

// ── Ordered decorators: Order 1 wraps the service, Order 2 wraps Order 1 ──

public interface IMessageSender
{
    string Send(string message);
}

[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class MessageSender : IMessageSender
{
    public string Send(string message) => message;
}

// Declared before the Order = 1 decorator on purpose: Order, not declaration order, decides nesting.
[DecoratorService(typeof(IMessageSender), Order = 2)]
public sealed class RetryingMessageSender(IMessageSender inner) : IMessageSender
{
    public IMessageSender Inner => inner;

    public string Send(string message) => $"retry({inner.Send(message)})";
}

[DecoratorService(typeof(IMessageSender), Order = 1)]
public sealed class LoggingMessageSender(IMessageSender inner) : IMessageSender
{
    public IMessageSender Inner => inner;

    public string Send(string message) => $"log({inner.Send(message)})";
}

// ── Decorator with extra dependencies resolved from the container ──

public interface IPriceCalculator
{
    decimal Calculate(decimal amount);
}

[ServiceRegistration(ServiceLifetime.Singleton)]
public sealed class PriceCalculator : IPriceCalculator
{
    public decimal Calculate(decimal amount) => amount;
}

public interface IDiscountPolicy
{
    decimal Rate { get; }
}

[ServiceRegistration(ServiceLifetime.Singleton)]
public sealed class DiscountPolicy : IDiscountPolicy
{
    public decimal Rate => 0.25m;
}

[DecoratorService(typeof(IPriceCalculator))]
public sealed class DiscountingPriceCalculator(IPriceCalculator inner, IDiscountPolicy policy) : IPriceCalculator
{
    public decimal Calculate(decimal amount) => inner.Calculate(amount) * (1 - policy.Rate);
}

// ── Profile-bound decorator ──

public interface IQueryService
{
    string Run();
}

[ServiceRegistration(ServiceLifetime.Transient)]
public sealed class QueryService : IQueryService
{
    public string Run() => "query";
}

[DecoratorService(typeof(IQueryService), Profile = "Production")]
public sealed class CachingQueryService(IQueryService inner) : IQueryService
{
    public string Run() => $"cached({inner.Run()})";
}

// ── Decorator that does not implement the decorated interface: skipped ──

public interface IGreeter
{
    string Greet();
}

[ServiceRegistration(ServiceLifetime.Transient)]
public sealed class Greeter : IGreeter
{
    public string Greet() => "hello";
}

#pragma warning disable ASD001 // deliberate misuse: the tests pin the run-time skip
[DecoratorService(typeof(IGreeter))]
public sealed class NotAGreeterDecorator;
#pragma warning restore ASD001

// ── Decorator for a service no scanned type implements: applies to a manual registration if there is one ──

public interface IExternalClock
{
    string Describe();
}

[DecoratorService(typeof(IExternalClock))]
public sealed class TracingClock(IExternalClock inner) : IExternalClock
{
    public IExternalClock Inner => inner;

    public string Describe() => $"traced({inner.Describe()})";
}

// ── Conditional decorator: [ConditionalService] applies to decorators too ──

public interface IAnnouncer
{
    string Announce();
}

[ServiceRegistration(ServiceLifetime.Transient)]
public sealed class Announcer : IAnnouncer
{
    public string Announce() => "news";
}

[DecoratorService(typeof(IAnnouncer))]
[ConditionalService("Decorators:Shout", "on")]
public sealed class ShoutingAnnouncer(IAnnouncer inner) : IAnnouncer
{
    public string Announce() => inner.Announce().ToUpperInvariant();
}

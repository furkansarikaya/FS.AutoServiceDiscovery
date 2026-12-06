namespace FS.AutoServiceDiscovery.Extensions.Attributes;

/// <summary>
/// <see cref="DecoratorServiceAttribute"/> with the decorated service given as a type argument.
/// </summary>
/// <typeparam name="TService">The service being decorated; the class must implement or derive from it.</typeparam>
/// <example>
/// <code>
/// [DecoratorService&lt;IUserService&gt;(Order = 1)]
/// public class CachingUserService(IUserService inner) : IUserService { }
/// </code>
/// </example>
/// <remarks>
/// Discovery treats it exactly like <c>[DecoratorService(typeof(TService))]</c> (<c>Order</c> and <c>Profile</c> work as
/// there). A class that carries both forms is skipped as ambiguous
/// (<see cref="Reporting.DiscoverySkipReason.AmbiguousAttribute"/>); a decorator that does not implement
/// <typeparamref name="TService"/> is skipped as <see cref="Reporting.DiscoverySkipReason.InvalidDecorator"/>.
/// </remarks>
/// <seealso cref="DecoratorServiceAttribute"/>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public class DecoratorServiceAttribute<TService>() : DecoratorServiceAttribute(typeof(TService))
    where TService : class;

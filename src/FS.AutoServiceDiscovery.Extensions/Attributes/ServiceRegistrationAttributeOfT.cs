using Microsoft.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions.Attributes;

/// <summary>
/// <see cref="ServiceRegistrationAttribute"/> with the service type given as a type argument: the class is registered
/// as <typeparamref name="TService"/>. Every other property (<c>Order</c>, <c>Profile</c>, <c>ServiceKey</c>,
/// <c>UseTryAdd</c>, <c>IgnoreInTests</c>, <c>ServiceTypes</c>) works as on the base attribute.
/// </summary>
/// <typeparam name="TService">The service type; the class must implement or derive from it.</typeparam>
/// <example>
/// <code>
/// [ServiceRegistration&lt;IUserService&gt;(ServiceLifetime.Scoped, Order = 1)]
/// public class UserService : IUserService { }
///
/// [ServiceRegistration&lt;IClock&gt;]   // lifetime from AutoServiceOptions.DefaultLifetime
/// public class SystemClock : IClock { }
/// </code>
/// </example>
/// <remarks>
/// <para>
/// This is thin sugar: discovery treats it exactly like <c>[ServiceRegistration(ServiceType = typeof(TService))]</c>, so
/// every entry point supports it. A class that does not implement <typeparamref name="TService"/> is not registered:
/// discovery logs a warning and counts it as skipped with reason <see cref="Reporting.DiscoverySkipReason.InvalidServiceType"/>
/// (the same check applies to <c>ServiceType</c> and <c>ServiceTypes</c> of the base attribute). When
/// <c>ServiceTypes</c> is set it wins over <typeparamref name="TService"/>, as it does over <c>ServiceType</c>.
/// </para>
/// <para>
/// <see cref="ServiceType"/> is fixed to <typeparamref name="TService"/>: assigning it in the attribute arguments is a
/// compile-time error.
/// </para>
/// <para>
/// A class carries at most one registration attribute. The compiler lets <c>[ServiceRegistration]</c> and
/// <c>[ServiceRegistration&lt;T&gt;]</c> appear together, but discovery cannot tell which one is meant: such a class is
/// not registered, a warning is logged and it is skipped with reason <see cref="Reporting.DiscoverySkipReason.AmbiguousAttribute"/>.
/// </para>
/// </remarks>
/// <seealso cref="ServiceRegistrationAttribute"/>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public class ServiceRegistrationAttribute<TService> : ServiceRegistrationAttribute
    where TService : class
{
    /// <summary>Registers the class as <typeparamref name="TService"/> with the discovery's default lifetime.</summary>
    public ServiceRegistrationAttribute()
    {
    }

    /// <summary>Registers the class as <typeparamref name="TService"/> with the given lifetime.</summary>
    /// <param name="lifetime">The service lifetime (Singleton, Scoped, or Transient).</param>
    public ServiceRegistrationAttribute(ServiceLifetime lifetime) : base(lifetime)
    {
    }

    /// <summary>Always <c>typeof(TService)</c>. Cannot be assigned.</summary>
    /// <exception cref="InvalidOperationException">The setter is called (it is a compile-time error in attribute arguments).</exception>
#pragma warning disable CS0809 // Obsolete member overrides non-obsolete member: the point is to reject assignments at compile time.
    [Obsolete("The service type of ServiceRegistration<TService> is TService; use ServiceTypes to register more types.", error: true)]
    public override Type? ServiceType
    {
        get => typeof(TService);
        set => throw new InvalidOperationException(
            $"The service type of {nameof(ServiceRegistrationAttribute)}<{typeof(TService).Name}> is fixed; use {nameof(ServiceTypes)} to register more types.");
    }
#pragma warning restore CS0809
}

using System.Reflection;
using FS.AutoServiceDiscovery.Extensions.Discovery;
using Microsoft.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions.Validation;

/// <summary>
/// Validates service registration scopes to detect potential captive dependency issues.
/// A captive dependency occurs when a longer-lived service depends on a shorter-lived service
/// (e.g., a Singleton depending on a Scoped service).
/// </summary>
/// <example>
/// <code>
/// var result = ScopeValidator.ValidateScopes(services);
/// if (!result.IsValid)
/// {
///     foreach (var violation in result.Violations)
///     {
///         Console.WriteLine(violation.Message);
///     }
/// }
/// </code>
/// </example>
/// <remarks>
/// Scope validation runs after all services are registered and before the service provider is built.
/// It analyzes constructor dependencies to detect invalid scope combinations:
/// <list type="bullet">
/// <item><description>Singleton -> Scoped (ERROR: captive dependency)</description></item>
/// <item><description>Singleton -> Transient (WARNING: potential memory leak)</description></item>
/// </list>
/// Consumers are type registrations (keyed or not) and decorated registrations made by discovery (the decorator and
/// the type it wraps). A dependency is looked up among non-keyed registrations, or among keyed ones for a
/// <see cref="FromKeyedServicesAttribute"/> parameter; a closed generic falls back to its open generic registration;
/// <see cref="IEnumerable{T}"/> checks every registration of <c>T</c>. Factory and instance registrations whose
/// implementation type is unknown are not checked.
/// </remarks>
/// <seealso cref="ScopeValidationResult"/>
/// <seealso cref="ScopeViolation"/>
/// <seealso cref="ScopeWarning"/>
public static class ScopeValidator
{
    /// <summary>
    /// Validates all service registrations in the collection for scope mismatches.
    /// </summary>
    /// <param name="services">The service collection to validate.</param>
    /// <returns>A <see cref="ScopeValidationResult"/> containing any violations or warnings found.</returns>
    public static ScopeValidationResult ValidateScopes(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var registrations = new Registrations(services);
        var result = new ScopeValidationResult();

        foreach (var descriptor in services)
        {
            foreach (var (consumerType, decoratedServiceType) in Consumers(descriptor))
                CheckConsumer(consumerType, decoratedServiceType, descriptor.Lifetime, registrations, result);
        }

        return result;
    }

    /// <summary>
    /// The implementation types a descriptor constructs, with the service type a decorator receives its inner
    /// instance as (that parameter is not a container dependency).
    /// </summary>
    internal static IEnumerable<(Type Type, Type? DecoratedServiceType)> Consumers(ServiceDescriptor descriptor)
    {
        if (descriptor.IsKeyedService)
        {
            if (descriptor.KeyedImplementationType is { } keyedType)
                yield return (keyedType, null);
            yield break;
        }

        if (descriptor.ImplementationType is { } type)
        {
            yield return (type, null);
            yield break;
        }

        if (descriptor.ImplementationFactory?.Target is DecoratedServiceFactory decorated)
        {
            yield return (decorated.DecoratorType, decorated.Inner.ServiceType);
            foreach (var inner in Consumers(decorated.Inner))
                yield return inner;
        }
    }

    private static void CheckConsumer(Type consumerType, Type? decoratedServiceType, ServiceLifetime consumerLifetime,
        Registrations registrations, ScopeValidationResult result)
    {
        if (consumerLifetime != ServiceLifetime.Singleton)
            return;

        var constructors = consumerType.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        if (constructors.Length == 0)
            return;

        // Use the constructor with the most parameters (DI convention)
        var primaryConstructor = constructors.OrderByDescending(c => c.GetParameters().Length).First();

        foreach (var parameter in primaryConstructor.GetParameters())
        {
            if (parameter.ParameterType == decoratedServiceType)
                continue;

            if (!registrations.TryGetLifetime(parameter, out var dependencyType, out var dependencyLifetime))
                continue;

            if (dependencyLifetime == ServiceLifetime.Scoped)
            {
                result.IsValid = false;
                result.Violations.Add(new ScopeViolation
                {
                    ConsumerType = consumerType,
                    DependencyType = dependencyType,
                    ConsumerLifetime = consumerLifetime,
                    DependencyLifetime = dependencyLifetime,
                    Message = $"Captive dependency: Singleton '{consumerType.Name}' depends on Scoped '{dependencyType.Name}'. " +
                              $"The Scoped service will be captured and live as long as the Singleton."
                });
            }
            else if (dependencyLifetime == ServiceLifetime.Transient)
            {
                result.Warnings.Add(new ScopeWarning
                {
                    ConsumerType = consumerType,
                    DependencyType = dependencyType,
                    ConsumerLifetime = consumerLifetime,
                    DependencyLifetime = dependencyLifetime,
                    Message = $"Potential memory leak: Singleton '{consumerType.Name}' depends on Transient '{dependencyType.Name}'. " +
                              $"The Transient service will live as long as the Singleton, which may cause unexpected behavior."
                });
            }
        }
    }

    /// <summary>Lifetimes of the registrations, split by keyed and non-keyed, in registration order.</summary>
    private sealed class Registrations
    {
        private readonly Dictionary<Type, List<ServiceLifetime>> _nonKeyed = [];
        private readonly Dictionary<(Type ServiceType, object? Key), ServiceLifetime> _keyed = [];

        public Registrations(IServiceCollection services)
        {
            foreach (var descriptor in services)
            {
                if (descriptor.IsKeyedService)
                {
                    _keyed[(descriptor.ServiceType, descriptor.ServiceKey)] = descriptor.Lifetime;
                    continue;
                }

                if (!_nonKeyed.TryGetValue(descriptor.ServiceType, out var lifetimes))
                    _nonKeyed[descriptor.ServiceType] = lifetimes = [];
                lifetimes.Add(descriptor.Lifetime);
            }
        }

        /// <summary>
        /// The lifetime the container would give the parameter: the last matching registration, or for
        /// <see cref="IEnumerable{T}"/> the shortest lifetime among all registrations of <c>T</c>.
        /// </summary>
        public bool TryGetLifetime(ParameterInfo parameter, out Type dependencyType, out ServiceLifetime lifetime)
        {
            dependencyType = parameter.ParameterType;
            lifetime = default;

            if (parameter.GetCustomAttribute<FromKeyedServicesAttribute>() is { } fromKeyed)
                return _keyed.TryGetValue((dependencyType, fromKeyed.Key), out lifetime);

            if (dependencyType.IsGenericType && dependencyType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                dependencyType = dependencyType.GetGenericArguments()[0];
                if (!TryGetAll(dependencyType, out var all))
                    return false;

                // Scoped is the most restrictive for a Singleton consumer, then Transient.
                lifetime = all.Contains(ServiceLifetime.Scoped) ? ServiceLifetime.Scoped
                    : all.Contains(ServiceLifetime.Transient) ? ServiceLifetime.Transient
                    : ServiceLifetime.Singleton;
                return true;
            }

            if (!TryGetAll(dependencyType, out var lifetimes))
                return false;

            lifetime = lifetimes[^1];
            return true;
        }

        private bool TryGetAll(Type serviceType, out List<ServiceLifetime> lifetimes) =>
            _nonKeyed.TryGetValue(serviceType, out lifetimes!) ||
            (serviceType is { IsGenericType: true, IsGenericTypeDefinition: false } &&
             _nonKeyed.TryGetValue(serviceType.GetGenericTypeDefinition(), out lifetimes!));
    }
}

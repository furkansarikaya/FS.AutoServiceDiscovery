using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions.Validation;

/// <summary>Constructor satisfiability of every registration with a known implementation type.</summary>
internal static class ServiceVerifier
{
    /// <summary>Services the container provides itself.</summary>
    private static readonly Type[] BuiltIn =
    [
        typeof(IServiceProvider), typeof(IServiceScopeFactory), typeof(IServiceProviderIsService), typeof(IServiceProviderIsKeyedService),
        typeof(IKeyedServiceProvider)
    ];

    public static ServiceVerificationResult Verify(IServiceCollection services, ServiceVerificationOptions options)
    {
        var registrations = new Registrations(services, options.AssumeAvailable);
        var errors = new List<ServiceVerificationError>();
        var seen = new HashSet<(Type Consumer, object? Key)>();
        var verified = new HashSet<Type>();

        foreach (var descriptor in services)
        {
            foreach (var (consumerType, decoratedServiceType) in ScopeValidator.Consumers(descriptor))
            {
                if (!seen.Add((consumerType, descriptor.ServiceKey)))
                    continue;

                verified.Add(consumerType);
                CheckConsumer(consumerType, decoratedServiceType, descriptor, registrations, errors);
            }
        }

        var scopes = options.ValidateScopes ? ScopeValidator.ValidateScopes(services) : null;
        return new ServiceVerificationResult(errors, scopes, verified.Count);
    }

    private static void CheckConsumer(Type consumerType, Type? decoratedServiceType, ServiceDescriptor descriptor, Registrations registrations,
        List<ServiceVerificationError> errors)
    {
        var serviceType = descriptor.ServiceType;
        var key = descriptor.ServiceKey;

        if (consumerType.IsAbstract || consumerType.IsInterface)
        {
            errors.Add(new ServiceVerificationError(consumerType, serviceType, key, null, null, null,
                $"'{Name(consumerType)}' (registered as '{Name(serviceType)}') is abstract and cannot be instantiated."));
            return;
        }

        var constructors = consumerType.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        if (constructors.Length == 0)
        {
            // A struct always has its implicit constructor.
            if (!consumerType.IsValueType)
                errors.Add(new ServiceVerificationError(consumerType, serviceType, key, null, null, null,
                    $"'{Name(consumerType)}' (registered as '{Name(serviceType)}') has no public constructor."));
            return;
        }

        // The container uses a constructor it can fully satisfy; report the one that misses the least.
        List<ServiceVerificationError>? best = null;
        foreach (var constructor in constructors.OrderByDescending(c => c.GetParameters().Length))
        {
            var missing = new List<ServiceVerificationError>();
            foreach (var parameter in constructor.GetParameters())
            {
                if (parameter.ParameterType == decoratedServiceType || IsSatisfied(parameter, key is not null, registrations, out var dependencyKey))
                    continue;

                missing.Add(new ServiceVerificationError(consumerType, serviceType, key, parameter.Name, parameter.ParameterType, dependencyKey,
                    $"'{Name(consumerType)}' (registered as '{Name(serviceType)}'{(key is null ? "" : $", key '{key}'")}) needs " +
                    $"'{Name(parameter.ParameterType)}'{(dependencyKey is null ? "" : $" with key '{dependencyKey}'")} for parameter '{parameter.Name}', which is not registered."));
            }

            if (missing.Count == 0)
                return;

            if (best is null || missing.Count < best.Count)
                best = missing;
        }

        errors.AddRange(best!);
    }

    private static bool IsSatisfied(ParameterInfo parameter, bool consumerIsKeyed, Registrations registrations, out object? dependencyKey)
    {
        dependencyKey = null;
        var type = parameter.ParameterType;
        if (parameter.HasDefaultValue || parameter.IsOptional)
            return true;

        if (parameter.GetCustomAttribute<ServiceKeyAttribute>() is not null)
            return consumerIsKeyed;

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            return true;

        if (Array.IndexOf(BuiltIn, type) >= 0)
            return true;

        // A parameter that is a type parameter of an open generic implementation is closed later; nothing to look up.
        if (type.IsGenericParameter)
            return true;

        if (parameter.GetCustomAttribute<FromKeyedServicesAttribute>() is { } fromKeyed)
        {
            dependencyKey = fromKeyed.Key;
            return registrations.HasKeyed(type, fromKeyed.Key);
        }

        return registrations.Has(type);
    }

    private static string Name(Type type)
    {
        if (!type.IsGenericType)
            return type.Name;

        var name = type.Name[..type.Name.IndexOf('`')];
        return name + "<" + string.Join(", ", type.GetGenericArguments().Select(a => a.IsGenericParameter ? a.Name : Name(a))) + ">";
    }

    private sealed class Registrations
    {
        private readonly HashSet<Type> _nonKeyed = [];
        private readonly HashSet<(Type, object?)> _keyed = [];
        private readonly HashSet<Type> _anyKey = [];

        public Registrations(IServiceCollection services, IEnumerable<Type> assumed)
        {
            foreach (var type in assumed)
                _nonKeyed.Add(type);

            foreach (var descriptor in services)
            {
                if (!descriptor.IsKeyedService)
                {
                    _nonKeyed.Add(descriptor.ServiceType);
                }
                else if (Equals(descriptor.ServiceKey, KeyedService.AnyKey))
                {
                    _anyKey.Add(descriptor.ServiceType);
                }
                else
                {
                    _keyed.Add((descriptor.ServiceType, descriptor.ServiceKey));
                }
            }
        }

        public bool Has(Type type) => _nonKeyed.Contains(type) || (OpenDefinition(type) is { } open && _nonKeyed.Contains(open));

        public bool HasKeyed(Type type, object? key)
        {
            if (_keyed.Contains((type, key)) || _anyKey.Contains(type))
                return true;

            return OpenDefinition(type) is { } open && (_keyed.Contains((open, key)) || _anyKey.Contains(open));
        }

        private static Type? OpenDefinition(Type type) => type is { IsGenericType: true, IsGenericTypeDefinition: false }
            ? type.GetGenericTypeDefinition()
            : null;
    }
}

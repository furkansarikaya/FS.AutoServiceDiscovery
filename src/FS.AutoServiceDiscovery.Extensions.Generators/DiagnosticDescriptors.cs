using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace FS.AutoServiceDiscovery.Extensions.Generators;

/// <summary>
/// Compile-time counterparts of the discovery-time skips: each rule reports a class that discovery would skip (or never
/// see) with a warning log at run time.
/// </summary>
public static class DiagnosticDescriptors
{
    private const string Category = "Usage";

    /// <summary>ASD001: a decorator does not implement the service type it decorates.</summary>
    public static readonly DiagnosticDescriptor DecoratorDoesNotImplementService = new(
        "ASD001",
        "Decorator does not implement its decorated service type",
        "'{0}' does not implement its decorated service type '{1}'; discovery skips the decorator",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true,
        description: "A [DecoratorService] class must implement the service type it decorates (the type argument of " +
                     "[DecoratorService<TService>]). Discovery skips such a decorator with a warning (skip reason " +
                     "invalid_decorator). Implement the service type, or decorate a type the class implements; an open " +
                     "generic service type (typeof(IRepository<>)) cannot be decorated.");

    /// <summary>ASD002: an explicit service type is not implemented by the class.</summary>
    public static readonly DiagnosticDescriptor ServiceTypeNotImplemented = new(
        "ASD002",
        "Class does not implement its explicit service type",
        "'{0}' does not implement its explicit service type '{1}'; discovery skips the class",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true,
        description: "Every type named in ServiceType, ServiceTypes or the type argument of [ServiceRegistration<TService>] " +
                     "must be implemented by the class, or the container could never create it. Discovery skips the whole " +
                     "class with a warning (skip reason invalid_service_type) when any of them is not.");

    /// <summary>ASD003: two forms of the same discovery attribute on one class.</summary>
    public static readonly DiagnosticDescriptor AmbiguousAttribute = new(
        "ASD003",
        "Class carries more than one form of a discovery attribute",
        "'{0}' carries more than one [{1}] attribute; discovery skips the class as ambiguous",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true,
        description: "[ServiceRegistration] and [ServiceRegistration<TService>] (and [DecoratorService] and " +
                     "[DecoratorService<TService>]) are different attribute classes, so the compiler accepts both on one " +
                     "class. Discovery cannot tell which one is meant and skips the class with a warning (skip reason " +
                     "ambiguous_attribute). Keep one; list extra service types in ServiceTypes.");

    /// <summary>ASD004: [ServiceRegistration] on a generic type definition.</summary>
    public static readonly DiagnosticDescriptor GenericServiceRegistration = new(
        "ASD004",
        "[ServiceRegistration] on a generic type definition",
        "'{0}' is a generic type definition; [ServiceRegistration] cannot register it, use [OpenGenericRegistration]",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true,
        description: "A generic class (or a class nested in one) is an open generic type definition at run time; it cannot " +
                     "be registered as a closed service. Discovery skips it with a warning (skip reason generic_definition). " +
                     "Use [OpenGenericRegistration] to register it as an open generic (e.g. IRepository<> → Repository<>).");

    /// <summary>ASD005: [ConditionalService(typeof(X))] with an unusable condition type.</summary>
    public static readonly DiagnosticDescriptor InvalidConditionType = new(
        "ASD005",
        "Unusable condition type",
        "Condition type '{0}' {1}; the condition fails and discovery does not register '{2}'",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true,
        description: "The type given to [ConditionalService(typeof(TCondition))] must be a non-abstract, non-generic class " +
                     "implementing IServiceCondition with a public parameterless constructor. Otherwise evaluating the " +
                     "condition throws, discovery logs a warning and treats it as not satisfied. " +
                     "[ConditionalService<TCondition>] checks this at compile time.");

    /// <summary>ASD006: a discovery attribute on an abstract or static class.</summary>
    public static readonly DiagnosticDescriptor NeverRegistered = new(
        "ASD006",
        "Discovery attribute on a class that is never registered",
        "'{0}' is {1}; discovery never registers it",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true,
        description: "Discovery only registers concrete classes; [ServiceRegistration], [OpenGenericRegistration] and " +
                     "[DecoratorService] on an abstract or static class have no effect. Attributes are not inherited: put " +
                     "the attribute on each implementing class.");

    /// <summary>Every rule, in id order.</summary>
    public static ImmutableArray<DiagnosticDescriptor> All { get; } =
    [
        DecoratorDoesNotImplementService, ServiceTypeNotImplemented, AmbiguousAttribute, GenericServiceRegistration,
        InvalidConditionType, NeverRegistered
    ];
}

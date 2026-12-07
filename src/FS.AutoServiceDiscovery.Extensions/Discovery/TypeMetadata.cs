using System.Reflection;
using System.Runtime.CompilerServices;
using FS.AutoServiceDiscovery.Extensions.Attributes;

namespace FS.AutoServiceDiscovery.Extensions.Discovery;

/// <summary>What a discovery attribute asks for.</summary>
internal enum CandidateKind
{
    /// <summary><see cref="ServiceRegistrationAttribute"/>.</summary>
    Service,

    /// <summary><see cref="OpenGenericRegistrationAttribute"/> on a generic type definition.</summary>
    OpenGeneric,

    /// <summary><see cref="DecoratorServiceAttribute"/>.</summary>
    Decorator
}

/// <summary>
/// The discovery attributes and user interfaces of one type: read by reflection once and cached per
/// <see cref="System.Type"/> (<see cref="For"/>), or built from the attribute instances of a generated manifest
/// (<see cref="FromAttributes"/>). Attributes are read with <c>inherit: false</c>: only the class that carries an
/// attribute is discovered, a subclass needs its own. Interfaces are always read from the runtime type: their order is
/// what the conventions see, and a generic class's interfaces cannot be written as <c>typeof</c> expressions. The cache is a <see cref="ConditionalWeakTable{TKey,TValue}"/>, so it never keeps a collectible
/// assembly alive. Instances are immutable.
/// </summary>
internal sealed class TypeMetadata
{
    private static readonly ConditionalWeakTable<Type, TypeMetadata> Cache = new();

    private TypeMetadata(Type type, DecoratorServiceAttribute[] decorators, Func<OpenGenericRegistrationAttribute?> openGeneric,
        Func<ServiceRegistrationAttribute[]> registrations, ConditionalServiceAttribute[] conditions)
    {
        Type = type;
        // Attribute lookups include the generic forms (they derive from the plain ones). A class that carries two
        // forms of the same attribute is ambiguous: GetCustomAttribute would throw, so read them all.
        if (decorators.Length > 0)
        {
            Decorator = decorators[0];
            IsAmbiguous = decorators.Length > 1;
            Kind = CandidateKind.Decorator;
        }
        else if (type.IsGenericTypeDefinition && openGeneric() is { } openGenericAttribute)
        {
            OpenGeneric = openGenericAttribute;
            Kind = CandidateKind.OpenGeneric;
        }
        else if (registrations() is { Length: > 0 } registrationAttributes)
        {
            Registration = registrationAttributes[0];
            IsAmbiguous = registrationAttributes.Length > 1;
            Kind = CandidateKind.Service;
        }

        Conditions = conditions;
        Interfaces = type.GetInterfaces().Where(i => !IsFrameworkInterface(i)).ToArray();
    }

    public Type Type { get; }

    /// <summary>Null when the type carries no discovery attribute that applies to it.</summary>
    public CandidateKind? Kind { get; }

    public ServiceRegistrationAttribute? Registration { get; }

    /// <summary>
    /// True when the type carries both forms of <see cref="ServiceRegistrationAttribute"/> or both forms of
    /// <see cref="DecoratorServiceAttribute"/>; <see cref="Registration"/>/<see cref="Decorator"/> is then one of them
    /// and the type must not be registered.
    /// </summary>
    public bool IsAmbiguous { get; }

    public OpenGenericRegistrationAttribute? OpenGeneric { get; }

    public DecoratorServiceAttribute? Decorator { get; }

    public ConditionalServiceAttribute[] Conditions { get; }

    /// <summary>Implemented interfaces outside the framework namespaces (see <see cref="IsFrameworkInterface"/>).</summary>
    public Type[] Interfaces { get; }

    public string? Profile => Decorator?.Profile ?? OpenGeneric?.Profile ?? Registration?.Profile;

    /// <summary>Reads the attributes of <paramref name="type"/> by reflection, once per type.</summary>
    public static TypeMetadata For(Type type) => Cache.GetValue(type, static t => new TypeMetadata(t,
        t.GetCustomAttributes<DecoratorServiceAttribute>(inherit: false).ToArray(),
        () => t.GetCustomAttribute<OpenGenericRegistrationAttribute>(inherit: false),
        () => t.GetCustomAttributes<ServiceRegistrationAttribute>(inherit: false).ToArray(),
        t.GetCustomAttributes<ConditionalServiceAttribute>(inherit: false).ToArray()));

    /// <summary>
    /// Builds the metadata from attribute instances a generated manifest created, in declaration order; the same
    /// decisions as <see cref="For"/> without reading attributes by reflection. Not cached here: the manifest
    /// registry keeps the result.
    /// </summary>
    public static TypeMetadata FromAttributes(Type type, IReadOnlyList<Attribute> attributes) => new(type,
        attributes.OfType<DecoratorServiceAttribute>().ToArray(),
        () => attributes.OfType<OpenGenericRegistrationAttribute>().FirstOrDefault(),
        () => attributes.OfType<ServiceRegistrationAttribute>().ToArray(),
        attributes.OfType<ConditionalServiceAttribute>().ToArray());

    /// <summary>
    /// Cheap pre-check before metadata is built: a concrete class with at least one discovery attribute declared on it.
    /// </summary>
    public static bool IsCandidate(Type type) =>
        type is { IsClass: true, IsAbstract: false } &&
        (type.IsDefined(typeof(ServiceRegistrationAttribute), inherit: false) ||
         type.IsDefined(typeof(OpenGenericRegistrationAttribute), inherit: false) ||
         type.IsDefined(typeof(DecoratorServiceAttribute), inherit: false));

    /// <summary>
    /// Interfaces in <c>System</c>, <c>System.*</c> and <c>Microsoft.*</c> are framework interfaces; they never become
    /// a service type by convention. An interface without a namespace is a user interface.
    /// </summary>
    public static bool IsFrameworkInterface(Type type)
    {
        var ns = type.Namespace;
        return ns is not null &&
               (ns == "System" ||
                ns.StartsWith("System.", StringComparison.Ordinal) ||
                ns.StartsWith("Microsoft.", StringComparison.Ordinal));
    }

    /// <summary>Number of cached entries (tests and diagnostics).</summary>
    public static int CachedCount => ((IEnumerable<KeyValuePair<Type, TypeMetadata>>)Cache).Count();

    /// <summary>Whether the attributes of <paramref name="type"/> were read by reflection (tests).</summary>
    public static bool IsCached(Type type) => Cache.TryGetValue(type, out _);

    public static void ClearCache() => Cache.Clear();
}

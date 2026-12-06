using FS.AutoServiceDiscovery.Extensions.Architecture.Conventions;

namespace FS.AutoServiceDiscovery.Extensions.Discovery;

/// <summary>
/// Picks the service type of a discovered class. Every rule looks at the same interface set,
/// <see cref="TypeMetadata.Interfaces"/> (framework interfaces excluded).
/// </summary>
internal static class ServiceTypeResolver
{
    /// <summary>
    /// <c>[ServiceRegistration]</c>: explicit <c>ServiceType</c>, then the registered naming conventions by priority,
    /// then the interface named <c>I{ClassName}</c>, then the only interface, then the class itself.
    /// </summary>
    public static Type ResolveService(TypeMetadata metadata, Type? explicitServiceType, INamingConventionResolver? conventions)
    {
        if (explicitServiceType is not null)
            return explicitServiceType;

        if (conventions?.ResolveServiceType(metadata.Type, metadata.Interfaces) is { } byConvention)
            return byConvention;

        var conventionName = "I" + metadata.Type.Name;
        foreach (var candidate in metadata.Interfaces)
        {
            if (string.Equals(candidate.Name, conventionName, StringComparison.Ordinal))
                return candidate;
        }

        return metadata.Interfaces.Length == 1 ? metadata.Interfaces[0] : metadata.Type;
    }

    /// <summary>
    /// <c>[OpenGenericRegistration]</c>: explicit <c>ServiceType</c>, then the registered naming conventions, then the
    /// interface named <c>I{ClassName}</c> ignoring generic arity, then the only generic interface. Null when none
    /// applies. Results are returned as generic type definitions.
    /// </summary>
    public static Type? ResolveOpenGeneric(TypeMetadata metadata, Type? explicitServiceType, INamingConventionResolver? conventions)
    {
        if (explicitServiceType is not null)
            return explicitServiceType;

        if (conventions?.ResolveServiceType(metadata.Type, metadata.Interfaces) is { } byConvention)
            return Definition(byConvention);

        var conventionName = "I" + StripArity(metadata.Type.Name);
        Type? onlyGeneric = null;
        var genericCount = 0;
        foreach (var candidate in metadata.Interfaces)
        {
            if (string.Equals(StripArity(candidate.Name), conventionName, StringComparison.Ordinal))
                return Definition(candidate);

            if (candidate.IsGenericType)
            {
                onlyGeneric = candidate;
                genericCount++;
            }
        }

        return genericCount == 1 ? Definition(onlyGeneric!) : null;
    }

    private static Type Definition(Type type) => type is { IsGenericType: true, IsGenericTypeDefinition: false }
        ? type.GetGenericTypeDefinition()
        : type;

    private static string StripArity(string name)
    {
        var backtick = name.IndexOf('`');
        return backtick > 0 ? name[..backtick] : name;
    }
}

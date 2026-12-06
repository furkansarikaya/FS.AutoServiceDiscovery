using Microsoft.CodeAnalysis;

namespace FS.AutoServiceDiscovery.Extensions.Generators;

/// <summary>What a discovery attribute is, by the library attribute it derives from.</summary>
internal enum AttributeRole
{
    None,
    Registration,
    OpenGeneric,
    Decorator,
    Condition
}

/// <summary>Names of the library types the generator and the analyzer recognize.</summary>
internal static class KnownSymbols
{
    public const string LibraryAssembly = "FS.AutoServiceDiscovery.Extensions";
    public const string AttributesNamespace = "FS.AutoServiceDiscovery.Extensions.Attributes";
    public const string SourceGenerationNamespace = "global::FS.AutoServiceDiscovery.Extensions.SourceGeneration";
    public const string RegistryMetadataName = "FS.AutoServiceDiscovery.Extensions.SourceGeneration.GeneratedManifestRegistry";
    public const string ServiceConditionMetadataName = AttributesNamespace + ".IServiceCondition";

    /// <summary>
    /// The role of an attribute class: the library attribute it is or derives from (plain or generic form). Attributes
    /// are matched by name, namespace and assembly so that derived attributes count, as they do for reflection.
    /// </summary>
    public static AttributeRole RoleOf(INamedTypeSymbol? attributeClass)
    {
        for (var type = attributeClass; type is not null; type = type.BaseType)
        {
            var role = type.Name switch
            {
                "ServiceRegistrationAttribute" => AttributeRole.Registration,
                "OpenGenericRegistrationAttribute" => AttributeRole.OpenGeneric,
                "DecoratorServiceAttribute" => AttributeRole.Decorator,
                "ConditionalServiceAttribute" => AttributeRole.Condition,
                _ => AttributeRole.None
            };

            if (role != AttributeRole.None && type.ContainingType is null &&
                type.ContainingAssembly?.Name == LibraryAssembly &&
                type.ContainingNamespace.ToDisplayString() == AttributesNamespace)
                return role;
        }

        return AttributeRole.None;
    }

    /// <summary>
    /// The type argument of the library's generic attribute form that <paramref name="attributeClass"/> is or derives
    /// from (<c>ServiceRegistrationAttribute&lt;TService&gt;</c>, <c>DecoratorServiceAttribute&lt;TService&gt;</c>);
    /// null for the plain forms.
    /// </summary>
    public static ITypeSymbol? GenericArgument(INamedTypeSymbol? attributeClass)
    {
        for (var type = attributeClass; type is not null; type = type.BaseType)
        {
            if (type.ContainingAssembly?.Name == LibraryAssembly)
                return type.Arity == 1 ? type.TypeArguments[0] : null;
        }

        return null;
    }

    /// <summary>Whether the type or a type it is nested in is generic: the runtime type is a generic type definition.</summary>
    public static bool IsInGeneric(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.Arity > 0)
                return true;
        }

        return false;
    }
}

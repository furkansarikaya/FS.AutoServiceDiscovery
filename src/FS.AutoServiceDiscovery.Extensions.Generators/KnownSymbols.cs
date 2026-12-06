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
}

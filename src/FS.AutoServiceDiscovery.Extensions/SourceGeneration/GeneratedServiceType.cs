using System.ComponentModel;

namespace FS.AutoServiceDiscovery.Extensions.SourceGeneration;

/// <summary>
/// One candidate class of a <see cref="IGeneratedServiceManifest"/>. Infrastructure for generated code.
/// </summary>
/// <param name="type">The class.</param>
/// <param name="attributes">
/// The class's discovery attributes (<c>ServiceRegistrationAttribute</c>, <c>OpenGenericRegistrationAttribute</c>,
/// <c>DecoratorServiceAttribute</c>, <c>ConditionalServiceAttribute</c> and the types derived from them) in declaration
/// order, constructed as the compiler would; or <see langword="null"/> when generated code cannot construct them (for
/// example an attribute argument names a private nested type), in which case discovery reads this one class's
/// attributes by reflection.
/// </param>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class GeneratedServiceType(Type type, Attribute[]? attributes)
{
    /// <summary>The class.</summary>
    public Type Type { get; } = type ?? throw new ArgumentNullException(nameof(type));

    /// <summary>The discovery attributes, or <see langword="null"/> when they are read by reflection.</summary>
    public IReadOnlyList<Attribute>? Attributes { get; } = attributes;
}

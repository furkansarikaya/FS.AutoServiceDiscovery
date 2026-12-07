using System.ComponentModel;

namespace FS.AutoServiceDiscovery.Extensions.SourceGeneration;

/// <summary>
/// The discovery attributes of one assembly, written at compile time by the FS.AutoServiceDiscovery.Extensions source
/// generator. Infrastructure for generated code; not meant to be implemented by hand.
/// </summary>
/// <remarks>
/// The generator ships in the package and runs in every project that references it, unless the project sets the
/// MSBuild property <c>&lt;AutoServiceDiscoveryGenerateManifest&gt;false&lt;/AutoServiceDiscoveryGenerateManifest&gt;</c>.
/// A generated module initializer registers the manifest with <see cref="GeneratedManifestRegistry"/>; discovery then
/// reads the assembly's candidate classes from it instead of calling <c>Assembly.GetTypes()</c> and reading attributes
/// by reflection. Everything that depends on options (profiles, filters, conditions, conventions, plugins, TryAdd,
/// decorators, scope validation) runs exactly as for a reflection scan.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IGeneratedServiceManifest
{
    /// <summary>
    /// Every non-abstract class of the assembly that carries <c>[ServiceRegistration]</c>,
    /// <c>[OpenGenericRegistration]</c> or <c>[DecoratorService]</c> (any form, derived attributes included). Called
    /// at most once per registration, on the first discovery that scans the assembly; the order does not matter.
    /// </summary>
    /// <returns>The candidate classes with their attributes.</returns>
    IReadOnlyList<GeneratedServiceType> GetServiceTypes();
}

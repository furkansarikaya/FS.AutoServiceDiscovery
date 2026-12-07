using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using FS.AutoServiceDiscovery.Extensions.Discovery;

namespace FS.AutoServiceDiscovery.Extensions.SourceGeneration;

/// <summary>
/// Holds the generated discovery manifests of loaded assemblies. Generated module initializers call
/// <see cref="Register"/>; discovery looks an assembly up here before it falls back to a reflection scan.
/// Infrastructure for generated code.
/// </summary>
/// <remarks>
/// Entries are keyed by <see cref="Assembly"/> instance and held weakly, so the same assembly loaded into two
/// <see cref="System.Runtime.Loader.AssemblyLoadContext"/>s has two manifests and a collectible assembly is not kept
/// alive. A manifest is read once, on the first discovery that scans its assembly; if reading it fails (for example a
/// type cannot be loaded), discovery scans that assembly by reflection.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedManifestRegistry
{
    private static readonly ConditionalWeakTable<Assembly, Registration> Manifests = new();

    /// <summary>Registers the manifest of <paramref name="assembly"/>, replacing an earlier one.</summary>
    /// <param name="assembly">The assembly the manifest describes (the one that contains the generated code).</param>
    /// <param name="manifest">The manifest.</param>
    public static void Register(Assembly assembly, IGeneratedServiceManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(manifest);
        Manifests.AddOrUpdate(assembly, new Registration(manifest));
    }

    /// <summary>
    /// The candidates of <paramref name="assembly"/> from its manifest, in metadata order (the order of
    /// <see cref="Assembly.GetTypes"/>). False when the assembly has no manifest, or when reading it failed
    /// (<paramref name="failure"/> is then set).
    /// </summary>
    internal static bool TryGetCandidates(Assembly assembly, out IReadOnlyList<TypeMetadata> candidates, out Exception? failure)
    {
        candidates = [];
        failure = null;
        if (!Manifests.TryGetValue(assembly, out var registration))
        {
            // The module initializer runs before the first code of the assembly does; an assembly only reached through
            // typeof(...).Assembly may not have run any. The marker avoids running other assemblies' initializers.
            // Only loaded runtime assemblies can run code: Assembly subclasses (MetadataLoadContext, test doubles) and
            // dynamic assemblies are left to the reflection scan.
            if (assembly.IsDynamic || assembly.GetType().Assembly != typeof(object).Assembly ||
                !assembly.IsDefined(typeof(GeneratedServiceManifestAttribute), inherit: false))
                return false;

            RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
            if (!Manifests.TryGetValue(assembly, out registration))
                return false;
        }

        var (result, error) = registration.Candidates.Value;
        failure = error;
        if (result is null)
            return false;

        candidates = result;
        return true;
    }

    private sealed class Registration(IGeneratedServiceManifest manifest)
    {
        public Lazy<(TypeMetadata[]? Candidates, Exception? Failure)> Candidates { get; } = new(() => Read(manifest));

        private static (TypeMetadata[]?, Exception?) Read(IGeneratedServiceManifest manifest)
        {
            try
            {
                var candidates = new List<TypeMetadata>();
                foreach (var entry in manifest.GetServiceTypes())
                {
                    var type = entry.Type;
                    if (type is not { IsClass: true, IsAbstract: false })
                        continue;

                    var metadata = entry.Attributes is { } attributes
                        ? TypeMetadata.FromAttributes(type, attributes)
                        : TypeMetadata.IsCandidate(type) ? TypeMetadata.For(type) : null;
                    if (metadata?.Kind is not null)
                        candidates.Add(metadata);
                }

                // Metadata tokens follow the TypeDef table, which is the order GetTypes() returns: registrations keep
                // the order of a reflection scan.
                candidates.Sort(static (x, y) => x.Type.MetadataToken.CompareTo(y.Type.MetadataToken));
                return (candidates.ToArray(), null);
            }
            catch (Exception ex)
            {
                return (null, ex);
            }
        }
    }
}

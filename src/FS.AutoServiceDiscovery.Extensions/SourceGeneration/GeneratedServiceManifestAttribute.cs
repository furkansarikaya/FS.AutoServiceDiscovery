using System.ComponentModel;

namespace FS.AutoServiceDiscovery.Extensions.SourceGeneration;

/// <summary>
/// Marks an assembly that contains a generated <see cref="IGeneratedServiceManifest"/>. Discovery runs the assembly's
/// module initializer when it scans a marked assembly whose manifest is not registered yet (an assembly reached only
/// through <c>typeof(...).Assembly</c> may not have run any code). Infrastructure for generated code.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false, Inherited = false)]
public sealed class GeneratedServiceManifestAttribute : Attribute;

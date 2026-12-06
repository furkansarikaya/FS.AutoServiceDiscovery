using System;

namespace FS.AutoServiceDiscovery.Extensions.Generators;

/// <summary>
/// One candidate class, already rendered: the generator's incremental model holds only strings, so unchanged classes
/// compare equal across compilations and the output step is skipped.
/// </summary>
/// <param name="metadataName">Reflection name of the class; sort and de-duplication key (partial classes).</param>
/// <param name="code">The <c>GeneratedServiceType</c> creation expression.</param>
internal sealed class ManifestEntry(string metadataName, string code) : IEquatable<ManifestEntry>
{
    public string MetadataName { get; } = metadataName;

    public string Code { get; } = code;

    public bool Equals(ManifestEntry? other) =>
        other is not null && MetadataName == other.MetadataName && Code == other.Code;

    public override bool Equals(object? obj) => Equals(obj as ManifestEntry);

    public override int GetHashCode() => unchecked(MetadataName.GetHashCode() * 397 ^ Code.GetHashCode());
}

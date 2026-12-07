namespace FS.AutoServiceDiscovery.Extensions.Tests.Infrastructure;

/// <summary>
/// Tests that read or reset process-wide state (the default assembly scan cache and the per-type metadata cache)
/// run alone: every other test that takes the optimized path touches the same caches.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessWideStateCollection
{
    public const string Name = "Process-wide discovery caches";
}

public static class ServiceDescriptorExtensions
{
    /// <summary>
    /// The class a descriptor constructs: its (keyed) implementation type, or for a shared-instance forward the
    /// implementation it forwards to.
    /// </summary>
    public static Type? ConstructedType(this ServiceDescriptor descriptor) =>
        (descriptor.IsKeyedService ? descriptor.KeyedImplementationType : descriptor.ImplementationType)
        ?? ((descriptor.IsKeyedService ? descriptor.KeyedImplementationFactory?.Target : descriptor.ImplementationFactory?.Target)
            as FS.AutoServiceDiscovery.Extensions.Discovery.SharedInstance)?.ImplementationType;
}

using FS.AutoServiceDiscovery.Extensions.Architecture;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Plugins;

/// <summary>Scriptable plugin: records calls and returns what the test configured.</summary>
public sealed class TestPlugin(string name, int priority = 0) : IServiceDiscoveryPlugin
{
    public string Name { get; } = name;

    public int Priority { get; } = priority;

    public Func<Assembly, bool> CanProcess { get; init; } = _ => true;

    public Func<Assembly, AutoServiceOptions, IEnumerable<ServiceRegistrationInfo>> Discover { get; init; } = (_, _) => [];

    public Func<IReadOnlyList<ServiceRegistrationInfo>, IReadOnlyList<ServiceRegistrationInfo>, PluginValidationResult> Validate { get; init; } =
        (_, _) => PluginValidationResult.Success();

    public List<string> Calls { get; } = [];

    public List<int> PreviouslyDiscoveredCounts { get; } = [];

    public bool CanProcessAssembly(Assembly assembly)
    {
        Calls.Add($"CanProcess:{assembly.GetName().Name}");
        return CanProcess(assembly);
    }

    public IEnumerable<ServiceRegistrationInfo> DiscoverServices(Assembly assembly, AutoServiceOptions options)
    {
        Calls.Add($"Discover:{assembly.GetName().Name}");
        return Discover(assembly, options);
    }

    public PluginValidationResult ValidateDiscoveredServices(IEnumerable<ServiceRegistrationInfo> discoveredServices,
        IEnumerable<ServiceRegistrationInfo> allServices, AutoServiceOptions options)
    {
        var all = allServices.ToList();
        PreviouslyDiscoveredCounts.Add(all.Count);
        return Validate(discoveredServices.ToList(), all);
    }

    public static ServiceRegistrationInfo Info<TService, TImplementation>(ServiceLifetime lifetime = ServiceLifetime.Transient, int order = 0)
        where TImplementation : TService =>
        new() { ServiceType = typeof(TService), ImplementationType = typeof(TImplementation), Lifetime = lifetime, Order = order };
}

public interface IPluginService;

public sealed class PluginServiceA : IPluginService;

public sealed class PluginServiceB : IPluginService;

public sealed class PluginServiceC : IPluginService;

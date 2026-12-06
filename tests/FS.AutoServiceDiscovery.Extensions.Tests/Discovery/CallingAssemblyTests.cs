using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using FS.AutoServiceDiscovery.Extensions.Tests.Plugins;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary>
/// Entry points called without assemblies scan the assembly that called them. The calls are made from inside the
/// Basic fixture (<see cref="CallingAssembly"/>), so the expected assembly is the fixture, not this test assembly
/// and not the library.
/// </summary>
public sealed class CallingAssemblyTests
{
    public static TheoryData<string> EntryPoints =>
    [
        nameof(CallingAssembly.AddAutoServices),
        nameof(CallingAssembly.AddAutoServicesWithOptions),
        nameof(CallingAssembly.AddAutoServicesWithPerformanceOptimizations),
        nameof(CallingAssembly.AddAutoServicesWithCustomOptimizations),
        nameof(CallingAssembly.AddAutoServicesWithPlugins),
        nameof(CallingAssembly.AddAutoServicesWithPlugin),
        nameof(CallingAssembly.ConfigureAutoServicesApply),
        nameof(CallingAssembly.ConfigureAutoServicesFromCurrentAssembly),
        nameof(CallingAssembly.ConfigureAutoServicesFromNoAssemblies)
    ];

    [Theory, MemberData(nameof(EntryPoints))]
    public void Entry_point_without_assemblies_scans_the_calling_assembly(string entryPoint)
    {
        var services = new ServiceCollection();
        var plugin = new TestPlugin("p");

        _ = entryPoint switch
        {
            nameof(CallingAssembly.AddAutoServices) => CallingAssembly.AddAutoServices(services),
            nameof(CallingAssembly.AddAutoServicesWithOptions) => CallingAssembly.AddAutoServicesWithOptions(services),
            nameof(CallingAssembly.AddAutoServicesWithPerformanceOptimizations) => CallingAssembly.AddAutoServicesWithPerformanceOptimizations(services),
            nameof(CallingAssembly.AddAutoServicesWithCustomOptimizations) => CallingAssembly.AddAutoServicesWithCustomOptimizations(services, new MemoryAssemblyScanCache()),
            nameof(CallingAssembly.AddAutoServicesWithPlugins) => CallingAssembly.AddAutoServicesWithPlugins(services, plugin),
            nameof(CallingAssembly.AddAutoServicesWithPlugin) => CallingAssembly.AddAutoServicesWithPlugin(services, plugin),
            nameof(CallingAssembly.ConfigureAutoServicesApply) => CallingAssembly.ConfigureAutoServicesApply(services),
            nameof(CallingAssembly.ConfigureAutoServicesFromNoAssemblies) => CallingAssembly.ConfigureAutoServicesFromNoAssemblies(services),
            _ => CallingAssembly.ConfigureAutoServicesFromCurrentAssembly(services)
        };

        Assert.Single(services.For<ISingletonClock>());
        Assert.All(services, d => Assert.Equal(Fixture.Basic, (d.IsKeyedService ? d.KeyedImplementationType : d.ImplementationType)!.Assembly));
        if (entryPoint.Contains("Plugin", StringComparison.Ordinal))
            Assert.Contains($"Discover:{Fixture.Basic.GetName().Name}", plugin.Calls);
    }
}

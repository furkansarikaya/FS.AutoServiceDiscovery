using System.Runtime.CompilerServices;
using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Performance;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;

/// <summary>
/// Entry points called from inside this fixture assembly without naming an assembly, so the "calling assembly" the
/// library falls back to must be this assembly. NoInlining keeps these frames on the stack.
/// </summary>
public static class CallingAssembly
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection ConfigureAutoServicesFromCurrentAssembly(IServiceCollection services) =>
        services.ConfigureAutoServicesFromCurrentAssembly().Apply();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServices(IServiceCollection services) => services.AddAutoServices();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServicesWithOptions(IServiceCollection services) =>
        services.AddAutoServices(o => o.EnablePerformanceOptimizations = false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServicesWithPerformanceOptimizations(IServiceCollection services) =>
        services.AddAutoServicesWithPerformanceOptimizations();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServicesWithCustomOptimizations(IServiceCollection services, IAssemblyScanCache cache) =>
        services.AddAutoServicesWithCustomOptimizations(cache);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServicesWithPlugins(IServiceCollection services, IServiceDiscoveryPlugin plugin) =>
        services.AddAutoServicesWithPlugins([plugin]);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServicesWithPlugin(IServiceCollection services, IServiceDiscoveryPlugin plugin) =>
        services.AddAutoServicesWithPlugin(plugin);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection ConfigureAutoServicesApply(IServiceCollection services) =>
        services.ConfigureAutoServices().WithProfile("Production").Apply();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection ConfigureAutoServicesFromNoAssemblies(IServiceCollection services) =>
        services.ConfigureAutoServicesFromAssemblies().Apply();
}

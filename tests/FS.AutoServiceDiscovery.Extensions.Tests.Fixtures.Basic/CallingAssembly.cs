using System.Runtime.CompilerServices;
using FS.AutoServiceDiscovery.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;

/// <summary>
/// Entry points called from inside this fixture assembly, so the "calling assembly" the library falls back to is
/// this assembly, not the test assembly. NoInlining keeps these frames on the stack.
/// </summary>
public static class CallingAssembly
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection ConfigureAutoServicesFromCurrentAssembly(IServiceCollection services) =>
        services.ConfigureAutoServicesFromCurrentAssembly().Apply();
}

using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Conditional;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Decorators;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.GenericAttributes;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Generics;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Scopes;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Verification;
using Xunit.Sdk;
using Xunit.v3;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Infrastructure;

/// <summary>
/// The two ways one discovery pipeline gets its candidate types: from the fixture assembly's generated manifest (no
/// scan cache), or by a reflection scan through the process-wide assembly scan cache (a manifest bypasses the cache,
/// so this path turns manifests off). Tests that run over both pin that neither the manifest nor the cache changes
/// what is registered.
/// </summary>
public enum DiscoveryPath
{
    /// <summary>Generated manifest, no scan cache (<c>EnablePerformanceOptimizations = false</c>).</summary>
    Standard,

    /// <summary>Reflection scan through the process-wide default scan cache.</summary>
    Optimized
}

/// <summary>Runs a theory once per <see cref="DiscoveryPath"/>.</summary>
public sealed class BothPathsAttribute : DataAttribute
{
    public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(MethodInfo testMethod, DisposalTracker disposalTracker) =>
        new([new TheoryDataRow<DiscoveryPath>(DiscoveryPath.Standard), new TheoryDataRow<DiscoveryPath>(DiscoveryPath.Optimized)]);

    public override bool SupportsDiscoveryEnumeration() => true;
}

public static class Fixture
{
    public static Assembly Basic => BasicFixture.Assembly;
    public static Assembly Generics => GenericsFixture.Assembly;
    public static Assembly Decorators => DecoratorsFixture.Assembly;
    public static Assembly Conditional => ConditionalFixture.Assembly;
    public static Assembly Scopes => ScopesFixture.Assembly;
    public static Assembly GenericAttributes => GenericAttributesFixture.Assembly;
    public static Assembly Verification => VerificationFixture.Assembly;
}

public static class Discover
{
    /// <summary>
    /// Calls <c>AddAutoServices</c> on the given path. Assemblies are always passed explicitly (the no-assembly
    /// overload falls back to the calling assembly, which is resolved from inside the library).
    /// </summary>
    public static IServiceCollection AddAutoServices(this IServiceCollection services, DiscoveryPath path,
        Assembly assembly, Action<AutoServiceOptions>? configure = null)
    {
        return services.AddAutoServices(options =>
        {
            configure?.Invoke(options);
            options.EnablePerformanceOptimizations = path == DiscoveryPath.Optimized;
            options.UseGeneratedManifests = path == DiscoveryPath.Standard;
        }, assembly);
    }

    /// <summary>
    /// Options for a reflection scan: fixture assemblies carry a generated manifest, which bypasses the scan cache;
    /// tests about the scan cache or the reflection scan itself turn it off.
    /// </summary>
    public static Action<AutoServiceOptions> ReflectionScan(Action<AutoServiceOptions>? configure = null) => options =>
    {
        options.UseGeneratedManifests = false;
        configure?.Invoke(options);
    };

    public static ServiceCollection Scan(DiscoveryPath path, Assembly assembly, Action<AutoServiceOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddAutoServices(path, assembly, configure);
        return services;
    }

    /// <summary>Descriptors registered for <typeparamref name="TService"/> (non-keyed and keyed).</summary>
    public static List<ServiceDescriptor> For<TService>(this IServiceCollection services) =>
        services.Where(d => d.ServiceType == typeof(TService)).ToList();

    public static List<ServiceDescriptor> For(this IServiceCollection services, Type serviceType) =>
        services.Where(d => d.ServiceType == serviceType).ToList();

    /// <summary>Implementation types registered against any service type, keyed or not.</summary>
    public static bool RegistersImplementation(this IServiceCollection services, Type implementationType) =>
        services.Any(d => (d.IsKeyedService ? d.KeyedImplementationType : d.ImplementationType) == implementationType);

    public static ServiceProvider BuildStrict(this IServiceCollection services) =>
        services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
}

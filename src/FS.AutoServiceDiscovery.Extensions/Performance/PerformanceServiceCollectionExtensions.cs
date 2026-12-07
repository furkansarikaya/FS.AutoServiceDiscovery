using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.Configuration;
using FS.AutoServiceDiscovery.Extensions.Discovery;
using Microsoft.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions.Performance;

/// <summary>
/// Discovery entry points that force the assembly scan cache on, and access to the process-wide default cache.
/// They run the same pipeline as <see cref="ServiceCollectionExtensions.AddAutoServices(IServiceCollection, Action{AutoServiceOptions}?, Assembly[])"/>.
/// </summary>
public static class PerformanceServiceCollectionExtensions
{
    /// <summary>
    /// Discovers services with <see cref="AutoServiceOptions.EnablePerformanceOptimizations"/> forced on: assembly scans
    /// go through <see cref="AutoServiceOptions.CustomCache"/>, or the process-wide default cache.
    /// </summary>
    /// <param name="services">The service collection to add services to.</param>
    /// <param name="configureOptions">Optional configuration of the discovery options.</param>
    /// <param name="assemblies">The assemblies to scan. If none are given, the calling assembly is scanned.</param>
    /// <returns>The service collection for method chaining.</returns>
    [RequiresUnreferencedCode("Auto service discovery uses reflection to scan assemblies and types.")]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServicesWithPerformanceOptimizations(
        this IServiceCollection services,
        Action<AutoServiceOptions>? configureOptions = null,
        params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        return ServiceCollectionExtensions.AddAutoServicesCore(services, options =>
        {
            configureOptions?.Invoke(options);
            options.EnablePerformanceOptimizations = true;
        }, assemblies.Length == 0 ? [Assembly.GetCallingAssembly()] : assemblies);
    }

    /// <summary>
    /// Discovers services through the given assembly scan cache (it takes precedence over
    /// <see cref="AutoServiceOptions.CustomCache"/>).
    /// </summary>
    /// <param name="services">The service collection to add services to.</param>
    /// <param name="cache">The assembly scan cache to use.</param>
    /// <param name="configureOptions">Optional configuration of the discovery options.</param>
    /// <param name="assemblies">The assemblies to scan. If none are given, the calling assembly is scanned.</param>
    /// <returns>The service collection for method chaining.</returns>
    [RequiresUnreferencedCode("Auto service discovery uses reflection to scan assemblies and types.")]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServicesWithCustomOptimizations(
        this IServiceCollection services,
        IAssemblyScanCache cache,
        Action<AutoServiceOptions>? configureOptions = null,
        params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(assemblies);
        return ServiceCollectionExtensions.AddAutoServicesCore(services, options =>
        {
            configureOptions?.Invoke(options);
            options.EnablePerformanceOptimizations = true;
            options.CustomCache = cache;
        }, assemblies.Length == 0 ? [Assembly.GetCallingAssembly()] : assemblies);
    }

    /// <summary>
    /// Gets the statistics of the process-wide default assembly scan cache.
    /// </summary>
    /// <returns>A snapshot of the default cache statistics.</returns>
    public static CacheStatistics GetCacheStatistics()
    {
        return DiscoveryEngine.DefaultCache.GetStatistics();
    }

    /// <summary>
    /// Clears the process-wide default assembly scan cache and the per-type attribute metadata cache.
    /// </summary>
    public static void ClearAllCaches()
    {
        DiscoveryEngine.DefaultCache.ClearCache();
        TypeMetadata.ClearCache();
    }
}

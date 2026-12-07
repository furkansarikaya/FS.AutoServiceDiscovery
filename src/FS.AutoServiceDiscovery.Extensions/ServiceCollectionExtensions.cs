using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using FS.AutoServiceDiscovery.Extensions.Configuration;
using FS.AutoServiceDiscovery.Extensions.Discovery;
using Microsoft.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions;

/// <summary>
/// Attribute-based service discovery for <see cref="IServiceCollection"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Automatically discovers and registers services marked with ServiceRegistrationAttribute
    /// from the specified assemblies using default options.
    /// </summary>
    /// <param name="services">The service collection to add services to</param>
    /// <param name="assemblies">The assemblies to scan for services. If none provided, uses the calling assembly</param>
    /// <returns>The service collection for method chaining</returns>
    [RequiresUnreferencedCode("Auto service discovery uses reflection to scan assemblies and types.")]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServices(this IServiceCollection services,
        params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        return AddAutoServicesCore(services, null, assemblies.Length == 0 ? [Assembly.GetCallingAssembly()] : assemblies);
    }

    /// <summary>
    /// Discovers and registers the services of the given assemblies: <c>[ServiceRegistration]</c>,
    /// <c>[OpenGenericRegistration]</c> and <c>[DecoratorService]</c> classes, filtered by the options.
    /// </summary>
    /// <param name="services">The service collection to add services to</param>
    /// <param name="configureOptions">Optional configuration action for customizing discovery behavior</param>
    /// <param name="assemblies">The assemblies to scan for services. If none are given, the assembly that calls this method is scanned</param>
    /// <returns>The service collection for method chaining</returns>
    [RequiresUnreferencedCode("Auto service discovery uses reflection to scan assemblies and types.")]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServices(this IServiceCollection services,
        Action<AutoServiceOptions>? configureOptions = null,
        params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        return AddAutoServicesCore(services, configureOptions, assemblies.Length == 0 ? [Assembly.GetCallingAssembly()] : assemblies);
    }

    /// <summary>
    /// Shared body of the public entry points. <paramref name="assemblies"/> is never empty: each public entry point
    /// substitutes its own caller (<see cref="Assembly.GetCallingAssembly"/> only sees the immediate caller, so it
    /// must be called in the public method itself, which must not be inlined).
    /// </summary>
    [RequiresUnreferencedCode("Auto service discovery uses reflection to scan assemblies and types.")]
    internal static IServiceCollection AddAutoServicesCore(IServiceCollection services,
        Action<AutoServiceOptions>? configureOptions, Assembly[] assemblies)
    {
        var options = new AutoServiceOptions();
        configureOptions?.Invoke(options);

        return DiscoveryEngine.Register(services, new DiscoveryRequest { Options = options, Assemblies = assemblies });
    }
}

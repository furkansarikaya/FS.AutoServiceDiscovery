using System.Reflection;
using System.Runtime.CompilerServices;
using FS.AutoServiceDiscovery.Extensions.Configuration;
using FS.AutoServiceDiscovery.Extensions.Discovery;
using Microsoft.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions.Architecture;

/// <summary>
/// Extension methods for integrating service discovery plugins into the dependency injection container.
/// These methods provide a clean, fluent API for registering and configuring plugins while maintaining
/// backward compatibility with the existing auto-discovery functionality.
/// 
/// The plugin system architecture follows the Open/Closed Principle - the core discovery system
/// is closed for modification but open for extension through plugins. This allows new discovery
/// strategies to be added without changing the fundamental behavior of the library.
/// </summary>
public static class PluginServiceCollectionExtensions
{
    /// <summary>
    /// Adds auto service discovery with support for custom plugins, providing extensibility
    /// for specialized discovery scenarios that go beyond the standard attribute-based approach.
    /// 
    /// This method represents the "full power" version of auto discovery, where you can:
    /// 1. Use all standard auto-discovery features (attributes, profiles, conditions)
    /// 2. Add custom plugins for specialized discovery logic
    /// 3. Control the order in which different discovery strategies are applied
    /// 4. Get detailed validation feedback about the entire discovery process
    /// 
    /// The plugin integration works by running each plugin against appropriate assemblies,
    /// collecting all discovered services, validating the results for conflicts or issues,
    /// and then registering everything in the proper order.
    /// 
    /// Think of this method as orchestrating a team of specialists (plugins) who each
    /// contribute their expertise to the overall service discovery process.
    /// </summary>
    /// <param name="services">The service collection to register discovered services with.</param>
    /// <param name="plugins">
    /// The collection of plugins to use for service discovery. Plugins will be executed
    /// in priority order (lower Priority values first), allowing for controlled layering
    /// of discovery strategies.
    /// </param>
    /// <param name="configureOptions">
    /// Optional configuration for the discovery process. This configuration applies to
    /// both the core discovery and all plugins, ensuring consistent behavior across
    /// all discovery strategies.
    /// </param>
    /// <param name="assemblies">
    /// The assemblies to scan for services. Each plugin will have the opportunity to
    /// process assemblies that pass its CanProcessAssembly filter.
    /// </param>
    /// <returns>The service collection for method chaining.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when plugin validation fails with critical errors that prevent safe registration.
    /// The exception will include details about which plugins failed and why.
    /// </exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServicesWithPlugins(
        this IServiceCollection services,
        IEnumerable<IServiceDiscoveryPlugin> plugins,
        Action<AutoServiceOptions>? configureOptions = null,
        params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        return AddAutoServicesWithPluginsCore(services, plugins, configureOptions,
            assemblies.Length == 0 ? [Assembly.GetCallingAssembly()] : assemblies);
    }

    private static IServiceCollection AddAutoServicesWithPluginsCore(IServiceCollection services,
        IEnumerable<IServiceDiscoveryPlugin> plugins, Action<AutoServiceOptions>? configureOptions, Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(plugins);

        var options = new AutoServiceOptions();
        configureOptions?.Invoke(options);

        return DiscoveryEngine.Register(services, new DiscoveryRequest
        {
            Options = options,
            Assemblies = assemblies,
            Plugins = plugins.ToList()
        });
    }

    /// <summary>
    /// Adds a single plugin to the auto discovery process, providing a convenient method
    /// for scenarios where only one custom plugin is needed.
    /// 
    /// This method is perfect for applications that need just one specialized discovery
    /// strategy in addition to the standard attribute-based discovery. It provides
    /// the same power as the multi-plugin version but with a simpler API surface.
    /// </summary>
    /// <param name="services">The service collection to register discovered services with.</param>
    /// <param name="plugin">The single plugin to use for specialized service discovery.</param>
    /// <param name="configureOptions">Optional configuration for the discovery process.</param>
    /// <param name="assemblies">The assemblies to scan for services.</param>
    /// <returns>The service collection for method chaining.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServicesWithPlugin(
        this IServiceCollection services,
        IServiceDiscoveryPlugin plugin,
        Action<AutoServiceOptions>? configureOptions = null,
        params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        ArgumentNullException.ThrowIfNull(assemblies);
        return AddAutoServicesWithPluginsCore(services, [plugin], configureOptions,
            assemblies.Length == 0 ? [Assembly.GetCallingAssembly()] : assemblies);
    }

    /// <summary>
    /// Registers a plugin type that will be instantiated and used for service discovery.
    /// This method provides a convenient way to register plugins using dependency injection,
    /// allowing plugins to have their own dependencies injected during construction.
    /// 
    /// This approach is particularly useful when plugins need access to configuration,
    /// logging, or other services during their operation. The plugin will be constructed
    /// using the service provider, allowing for full dependency injection support.
    /// </summary>
    /// <typeparam name="TPlugin">
    /// The type of plugin to register. Must implement IServiceDiscoveryPlugin and have
    /// a constructor that can be satisfied by the dependency injection container.
    /// </typeparam>
    /// <param name="services">The service collection to register the plugin with.</param>
    /// <param name="configureOptions">Optional configuration for the discovery process.</param>
    /// <param name="assemblies">The assemblies to scan for services.</param>
    /// <returns>The service collection for method chaining.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddAutoServicesWithPlugin<TPlugin>(
        this IServiceCollection services,
        Action<AutoServiceOptions>? configureOptions = null,
        params Assembly[] assemblies)
        where TPlugin : class, IServiceDiscoveryPlugin
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        if (assemblies.Length == 0)
        {
            assemblies = [Assembly.GetCallingAssembly()];
        }

        // Register the plugin type if not already registered
        if (services.All(s => s.ServiceType != typeof(TPlugin)))
        {
            services.AddTransient<TPlugin>();
        }

        // Build a temporary service provider to resolve the plugin
        var tempServiceProvider = services.BuildServiceProvider();
        var plugin = tempServiceProvider.GetRequiredService<TPlugin>();

        return AddAutoServicesWithPluginsCore(services, [plugin], configureOptions, assemblies);
    }
}

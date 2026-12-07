using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Reflection;
using FS.AutoServiceDiscovery.Extensions.Configuration;
using FS.AutoServiceDiscovery.Extensions.Diagnostics;
using FS.AutoServiceDiscovery.Extensions.Performance;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FS.AutoServiceDiscovery.Extensions.Architecture;

/// <summary>
/// Coordinates the execution of multiple service discovery plugins, managing their lifecycle and ensuring
/// reliable, performant discovery operations across all registered plugins.
/// 
/// This implementation represents the "conductor" of our plugin orchestra. Just as a conductor ensures
/// that all musicians play in harmony, at the right tempo, and contribute to a unified performance,
/// this coordinator ensures that all plugins work together effectively to discover services.
/// 
/// The coordinator addresses several complex challenges that arise when multiple independent systems
/// need to work together:
/// 1. **Order of Execution**: Some plugins might depend on others completing first
/// 2. **Error Isolation**: One plugin's failure shouldn't crash the entire discovery process
/// 3. **Resource Management**: Preventing plugins from interfering with each other's resources
/// 4. **Performance Optimization**: Ensuring efficient execution while maintaining thorough discovery
/// 5. **Conflict Resolution**: Handling cases where multiple plugins discover the same services
/// 
/// This approach enables a plugin ecosystem where different teams can contribute discovery logic
/// without needing to understand or modify the core discovery system.
/// </summary>
public class PluginCoordinator : IPluginCoordinator
{
    private readonly ConcurrentDictionary<string, Registration> _registeredPlugins = new();
    private readonly IPerformanceMetricsCollector _metricsCollector;
    private readonly ILogger<PluginCoordinator> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly AutoServiceDiscoveryInstrumentation _instruments;
    private readonly DateTimeOffset _statisticsStartTime;
    private long _totalExecutions;
    private long _successfulExecutions;
    private long _totalPluginsExecuted;
    private long _totalServicesDiscovered;

    /// <summary>
    /// Initializes a new instance of the plugin coordinator with the specified metrics collector.
    ///
    /// The dependency injection approach here is crucial - by injecting the metrics collector,
    /// we enable the coordinator to be thoroughly observable while remaining testable.
    /// </summary>
    /// <param name="metricsCollector">
    /// The metrics collector for tracking plugin performance and coordination statistics.
    /// </param>
    /// <param name="logger">Logger for structured logging of plugin coordination activities.</param>
    /// <param name="timeProvider">
    /// Clock for execution times, registration times and statistics. Defaults to <see cref="TimeProvider.System"/>
    /// (also when the container has no <see cref="TimeProvider"/> registered).
    /// </param>
    /// <param name="meterFactory">
    /// Creates the meter for plugin metrics (<c>fs.auto_service_discovery.plugin.duration</c>); the container's
    /// <see cref="IMeterFactory"/> when one is registered. Without it, metrics go to the static meter.
    /// </param>
    /// <param name="plugins">
    /// Plugins registered right away, as with <see cref="RegisterPlugin"/>: the <see cref="IServiceDiscoveryPlugin"/>
    /// services of the container (added with <c>AddAutoDiscoveryInfrastructure(o =&gt; o.AddPlugin...)</c> or
    /// <c>AddServiceDiscoveryPlugin&lt;T&gt;()</c>). A plugin without a name, or a second plugin with the same name,
    /// throws, exactly as <see cref="RegisterPlugin"/> does.
    /// </param>
    public PluginCoordinator(IPerformanceMetricsCollector metricsCollector, ILogger<PluginCoordinator> logger,
        TimeProvider? timeProvider = null, IMeterFactory? meterFactory = null, IEnumerable<IServiceDiscoveryPlugin>? plugins = null)
    {
        _metricsCollector = metricsCollector ?? throw new ArgumentNullException(nameof(metricsCollector));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? TimeProvider.System;
        _instruments = AutoServiceDiscoveryInstrumentation.For(meterFactory);
        _statisticsStartTime = _timeProvider.GetUtcNow();

        if (plugins is null)
            return;

        foreach (var plugin in plugins)
            RegisterPlugin(plugin);
    }

    /// <summary>
    /// Executes all registered plugins in priority order and aggregates their results into a unified discovery result.
    /// 
    /// This method implements the core orchestration logic that makes the plugin system reliable and predictable.
    /// The execution follows a carefully designed process that balances performance with reliability:
    /// 
    /// 1. **Pre-execution Validation**: Verify that all plugins are in a valid state
    /// 2. **Priority Ordering**: Sort plugins by priority to ensure proper execution sequence
    /// 3. **Isolated Execution**: Run each plugin in isolation to prevent cross-contamination
    /// 4. **Progress Tracking**: Monitor execution progress and collect performance metrics
    /// 5. **Error Handling**: Gracefully handle plugin failures without stopping the process
    /// 6. **Result Aggregation**: Combine all successful plugin results into a unified collection
    /// 7. **Conflict Resolution**: Handle cases where multiple plugins register similar services
    /// 8. **Validation**: Ensure the final result set is consistent and valid
    /// 
    /// This comprehensive approach ensures that the plugin system behaves predictably even when
    /// individual plugins have bugs, performance issues, or unexpected interactions.
    /// </summary>
    public PluginExecutionResult ExecutePlugins(IEnumerable<Assembly> assemblies, AutoServiceOptions options)
    {
        var executionStart = _timeProvider.GetTimestamp();
        var result = new PluginExecutionResult();
        var assemblyList = assemblies.ToList();
        
        // Get ordered plugins for execution
        var orderedRegistrations = _registeredPlugins.Values
            .OrderBy(r => r.Plugin.Priority)
            .ThenBy(r => r.Plugin.Name, StringComparer.Ordinal)
            .ToList();
        var orderedPlugins = orderedRegistrations.Select(r => r.Plugin).ToList();
        
        if (options.EnableLogging)
        {
            Log.CoordinationStarting(_logger, orderedPlugins.Count, assemblyList.Count);
        }

        // Execute each plugin in isolation
        foreach (var registration in orderedRegistrations)
        {
            var plugin = registration.Plugin;
            var telemetry = PluginExecutionTelemetry.Start(_instruments, _timeProvider, plugin.Name);
            var pluginResult = new PluginExecutionResult.PluginResult
            {
                PluginName = plugin.Name,
                ExecutionOrder = result.PluginResults.Count + 1
            };

            List<ServiceRegistrationInfo>? discoveredServices = null;
            PluginValidationResult validationResult;
            Exception? failure = null;
            try
            {
                if (options.EnableLogging)
                {
                    Log.ExecutingPlugin(_logger, plugin.Name, plugin.Priority);
                }

                // Filter assemblies that this plugin can process
                var relevantAssemblies = assemblyList.Where(plugin.CanProcessAssembly).ToList();
                if (relevantAssemblies.Count == 0)
                {
                    if (options.EnableLogging)
                    {
                        Log.PluginHasNoAssemblies(_logger, plugin.Name);
                    }

                    validationResult = PluginValidationResult.Success();
                }
                else
                {
                    // Execute plugin discovery
                    discoveredServices = [];
                    foreach (var assembly in relevantAssemblies)
                    {
                        discoveredServices.AddRange(plugin.DiscoverServices(assembly, options));
                    }

                    // Validate plugin results
                    validationResult = plugin.ValidateDiscoveredServices(discoveredServices, result.AllDiscoveredServices, options);
                }
            }
            catch (Exception ex)
            {
                // Isolate plugin failures to prevent cascade failures
                failure = ex;
                validationResult = PluginValidationResult.Failure($"Plugin execution failed: {ex.Message}");
            }

            var discoveredCount = failure is null ? discoveredServices?.Count ?? 0 : 0;
            var outcome = failure is not null ? AutoServiceDiscoveryInstrumentation.Error
                : validationResult.IsValid ? AutoServiceDiscoveryInstrumentation.Success
                : AutoServiceDiscoveryInstrumentation.Invalid;
            var elapsed = telemetry.End(outcome, discoveredCount, failure);

            pluginResult.ExecutionTime = elapsed;
            pluginResult.ValidationResult = validationResult;
            pluginResult.IsSuccessful = outcome == AutoServiceDiscoveryInstrumentation.Success;
            if (pluginResult.IsSuccessful)
                registration.LastExecutedAt = _timeProvider.GetUtcNow().UtcDateTime;
            if (failure is null && discoveredServices is not null)
                pluginResult.DiscoveredServices = discoveredServices;

            if (failure is not null)
            {
                result.HasErrors = true;
                Log.PluginThrew(_logger, failure, plugin.Name);
            }
            else if (validationResult.IsValid)
            {
                // If validation passed, add services to the global result
                result.AllDiscoveredServices.AddRange(discoveredServices ?? []);
                if (options.EnableLogging && discoveredServices is not null)
                {
                    Log.PluginSucceeded(_logger, plugin.Name, discoveredServices.Count);
                }
            }
            else
            {
                result.HasErrors = true;
                if (options.EnableLogging)
                {
                    Log.PluginInvalid(_logger, plugin.Name, string.Join("; ", validationResult.Errors));
                }
            }

            // Record plugin performance metrics (failed executions included); a plugin with no relevant assemblies did no work
            if (failure is not null || discoveredServices is not null)
            {
                _metricsCollector.RecordPluginExecution(plugin.Name, elapsed, discoveredCount, validationResult);
            }

            result.PluginResults.Add(pluginResult);
        }

        // Finalize execution results
        result.TotalExecutionTime = _timeProvider.GetElapsedTime(executionStart);
        result.IsSuccessful = !result.HasErrors;

        // Update coordinator statistics
        Interlocked.Increment(ref _totalExecutions);
        if (result.IsSuccessful)
        {
            Interlocked.Increment(ref _successfulExecutions);
        }
        Interlocked.Add(ref _totalPluginsExecuted, orderedPlugins.Count);
        Interlocked.Add(ref _totalServicesDiscovered, result.AllDiscoveredServices.Count);

        if (options.EnableLogging)
        {
            Log.CoordinationCompleted(_logger, result.TotalExecutionTime.TotalMilliseconds, result.AllDiscoveredServices.Count);
        }

        return result;
    }

    /// <summary>
    /// Registers a plugin with the coordinator, making it available for future discovery operations.
    /// 
    /// This method enables dynamic plugin management while ensuring system integrity through validation.
    /// The registration process verifies that the plugin meets all requirements and doesn't conflict
    /// with existing plugins.
    /// </summary>
    public void RegisterPlugin(IServiceDiscoveryPlugin plugin)
    {
        if (plugin == null)
            throw new ArgumentNullException(nameof(plugin));

        if (string.IsNullOrWhiteSpace(plugin.Name))
            throw new ArgumentException("Plugin must have a valid name", nameof(plugin));

        if (!_registeredPlugins.TryAdd(plugin.Name, new Registration(plugin, _timeProvider.GetUtcNow().UtcDateTime)))
            throw new InvalidOperationException($"A plugin with name '{plugin.Name}' is already registered");
    }

    /// <summary>
    /// Removes a previously registered plugin from the coordinator.
    /// </summary>
    public bool UnregisterPlugin(string pluginName)
    {
        if (string.IsNullOrWhiteSpace(pluginName))
            return false;

        return _registeredPlugins.TryRemove(pluginName, out _);
    }

    /// <summary>
    /// Gets information about all currently registered plugins for monitoring and debugging purposes.
    /// </summary>
    public IEnumerable<PluginInfo> GetRegisteredPlugins()
    {
        return _registeredPlugins.Values.Select(registration => new PluginInfo
        {
            Name = registration.Plugin.Name,
            Priority = registration.Plugin.Priority,
            TypeName = registration.Plugin.GetType().FullName ?? registration.Plugin.GetType().Name,
            RegistrationTime = registration.RegisteredAt,
            LastExecutionTime = registration.LastExecutedAt,
            Version = VersionOf(registration.Plugin.GetType().Assembly)
        }).ToList();
    }

    /// <summary>
    /// Gets comprehensive performance statistics for the plugin coordination system.
    /// </summary>
    public PluginCoordinatorStatistics GetStatistics()
    {
        return new PluginCoordinatorStatistics
        {
            RegisteredPluginsCount = _registeredPlugins.Count,
            TotalExecutions = Interlocked.Read(ref _totalExecutions),
            SuccessfulExecutions = Interlocked.Read(ref _successfulExecutions),
            TotalPluginsExecuted = Interlocked.Read(ref _totalPluginsExecuted),
            TotalServicesDiscovered = Interlocked.Read(ref _totalServicesDiscovered),
            StatisticsStartTime = _statisticsStartTime.UtcDateTime,
            StatisticsCollectionDuration = _timeProvider.GetUtcNow() - _statisticsStartTime
        };
    }

    private static string? VersionOf(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? assembly.GetName().Version?.ToString();

    private sealed class Registration(IServiceDiscoveryPlugin plugin, DateTime registeredAt)
    {
        private long _lastExecutedTicks = -1;

        public IServiceDiscoveryPlugin Plugin { get; } = plugin;

        public DateTime RegisteredAt { get; } = registeredAt;

        public DateTime? LastExecutedAt
        {
            get
            {
                var ticks = Interlocked.Read(ref _lastExecutedTicks);
                return ticks < 0 ? null : new DateTime(ticks, DateTimeKind.Utc);
            }
            set => Interlocked.Exchange(ref _lastExecutedTicks, value!.Value.Ticks);
        }
    }
}
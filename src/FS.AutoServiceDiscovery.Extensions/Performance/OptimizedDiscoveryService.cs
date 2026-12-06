using System.Diagnostics.Metrics;
using System.Reflection;
using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Architecture.Conventions;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.Configuration;
using FS.AutoServiceDiscovery.Extensions.Diagnostics;
using FS.AutoServiceDiscovery.Extensions.Discovery;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FS.AutoServiceDiscovery.Extensions.Performance;

/// <summary>
/// Default <see cref="IOptimizedDiscoveryService"/>: the discovery pipeline of <c>AddAutoServices</c> without the
/// registration stages, wired to the container's infrastructure components.
/// </summary>
public class OptimizedDiscoveryService : IOptimizedDiscoveryService
{
    /// <summary>
    /// Operation name under which assembly scan cache lookups are recorded in
    /// <see cref="IPerformanceMetricsCollector.RecordCacheOperation"/>.
    /// </summary>
    public const string CacheLookupOperation = "AssemblyScanLookup";

    private readonly IAssemblyScanCache _assemblyCache;
    private readonly IPluginCoordinator _pluginCoordinator;
    private readonly INamingConventionResolver _conventionResolver;
    private readonly IPerformanceMetricsCollector _metricsCollector;
    private readonly ILogger<OptimizedDiscoveryService> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly IMeterFactory? _meterFactory;

    /// <summary>Creates the service from the infrastructure components.</summary>
    /// <param name="assemblyCache">Scan cache used when <see cref="AutoServiceOptions.EnablePerformanceOptimizations"/> is on and no <see cref="AutoServiceOptions.CustomCache"/> is set.</param>
    /// <param name="pluginCoordinator">Runs the registered plugins after attribute discovery.</param>
    /// <param name="conventionResolver">Naming conventions consulted before the built-in conventions.</param>
    /// <param name="metricsCollector">Receives assembly scan and discovery metrics.</param>
    /// <param name="logger">Logger for discovery messages (used when <see cref="AutoServiceOptions.EnableLogging"/> is on).</param>
    /// <param name="timeProvider">
    /// Clock for <see cref="OptimizedDiscoveryResult.StartTime"/> and <see cref="OptimizedDiscoveryResult.TotalExecutionTime"/>.
    /// Defaults to <see cref="TimeProvider.System"/> (also when the container has no <see cref="TimeProvider"/>
    /// registered). The discovery pipeline itself measures with <see cref="AutoServiceOptions.TimeProvider"/>.
    /// </param>
    /// <param name="meterFactory">
    /// Creates the meter for discovery metrics when <see cref="AutoServiceOptions.MeterFactory"/> is not set (the
    /// container's <see cref="IMeterFactory"/>, if any); without either, metrics go to the static meter.
    /// </param>
    public OptimizedDiscoveryService(
        IAssemblyScanCache assemblyCache,
        IPluginCoordinator pluginCoordinator,
        INamingConventionResolver conventionResolver,
        IPerformanceMetricsCollector metricsCollector,
        ILogger<OptimizedDiscoveryService> logger,
        TimeProvider? timeProvider = null,
        IMeterFactory? meterFactory = null)
    {
        _assemblyCache = assemblyCache ?? throw new ArgumentNullException(nameof(assemblyCache));
        _pluginCoordinator = pluginCoordinator ?? throw new ArgumentNullException(nameof(pluginCoordinator));
        _conventionResolver = conventionResolver ?? throw new ArgumentNullException(nameof(conventionResolver));
        _metricsCollector = metricsCollector ?? throw new ArgumentNullException(nameof(metricsCollector));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? TimeProvider.System;
        _meterFactory = meterFactory;
    }

    /// <inheritdoc />
    public Task<OptimizedDiscoveryResult> DiscoverServicesAsync(IEnumerable<Assembly> assemblies, AutoServiceOptions options)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        ArgumentNullException.ThrowIfNull(options);

        var start = _timeProvider.GetTimestamp();
        ILogger logger = options.EnableLogging ? _logger : NullLogger.Instance;
        var assemblyList = assemblies.ToList();
        var run = DiscoveryRun.Start(AutoServiceDiscoveryInstrumentation.Discover, options, assemblyList.Count, logger, _meterFactory);
        var result = new OptimizedDiscoveryResult
        {
            StartTime = _timeProvider.GetUtcNow().UtcDateTime,
            Options = options
        };

        try
        {
            var discovery = DiscoveryEngine.Discover(new DiscoveryRequest
            {
                Options = options,
                Assemblies = assemblyList,
                NamingConventions = _conventionResolver,
                DefaultCache = _assemblyCache
            }, run);

            foreach (var scan in discovery.Scans)
            {
                if (scan.Cache != ScanCacheResult.Disabled)
                    _metricsCollector.RecordCacheOperation(CacheLookupOperation, scan.FromCache, scan.LookupDuration);

                if (scan.FromCache)
                {
                    result.CachedAssemblies.Add(scan.Assembly);
                    continue;
                }

                result.ProcessedAssemblies.Add(scan.Assembly);
                _metricsCollector.RecordAssemblyScan(scan.Assembly.GetName().Name ?? "Unknown", scan.ScanDuration, scan.Candidates.Count, true);
            }

            result.AllDiscoveredServices.AddRange(discovery.Services.SelectMany(s => s.ToInfos()));
            result.AllDiscoveredServices.AddRange(discovery.Decorators.Select(d => d.ToInfo()));

            if (!options.SkipDiscovery && _pluginCoordinator.GetRegisteredPlugins().Any())
            {
                var pluginResult = _pluginCoordinator.ExecutePlugins(assemblyList, options);
                result.PluginExecutionResult = pluginResult;
                result.AllDiscoveredServices.AddRange(pluginResult.AllDiscoveredServices);
            }

            run.Discovered = result.AllDiscoveredServices.Count;
            run.Complete(options.SkipDiscovery ? AutoServiceDiscoveryInstrumentation.Skipped : AutoServiceDiscoveryInstrumentation.Success);
            result.IsSuccessful = true;
            result.TotalExecutionTime = _timeProvider.GetElapsedTime(start);
            _metricsCollector.RecordServiceRegistration(result.AllDiscoveredServices.Count, result.TotalExecutionTime, 0);

            logger.LogInformation(
                "Optimized discovery completed in {ElapsedMs:F1}ms. Found {TotalCount} services ({CachedCount} assemblies from cache, {FreshCount} scanned)",
                result.TotalExecutionTime.TotalMilliseconds, result.AllDiscoveredServices.Count,
                result.CachedAssemblies.Count, result.ProcessedAssemblies.Count);
        }
        catch (Exception ex)
        {
            run.Complete(AutoServiceDiscoveryInstrumentation.Error, ex);
            result.TotalExecutionTime = _timeProvider.GetElapsedTime(start);
            result.IsSuccessful = false;
            result.ErrorMessage = ex.Message;
            result.Exception = ex;
            logger.LogError(ex, "Optimized discovery failed after {ElapsedMs:F1}ms", result.TotalExecutionTime.TotalMilliseconds);
        }

        return Task.FromResult(result);
    }

    /// <inheritdoc />
    public PerformanceMetricsSummary GetPerformanceStatistics()
    {
        return _metricsCollector.GetMetricsSummary();
    }

    /// <inheritdoc />
    public void Reset()
    {
        _assemblyCache.ClearCache();
        TypeMetadata.ClearCache();
        _metricsCollector.ResetMetrics();
    }
}

using System.Collections.Concurrent;
using FS.AutoServiceDiscovery.Extensions.Architecture;

namespace FS.AutoServiceDiscovery.Extensions.Performance;

/// <summary>
/// Collects and aggregates performance metrics for the auto-discovery system with thread-safe operations.
/// 
/// This implementation serves as the "data recorder" for our system - like a black box in an airplane,
/// it continuously captures important performance data that can be analyzed later to understand system
/// behavior, identify performance bottlenecks, and optimize the discovery process.
/// 
/// The collector uses several important design patterns:
/// 1. **Thread Safety**: All operations are thread-safe for concurrent discovery scenarios
/// 2. **Efficient Aggregation**: Metrics are pre-aggregated to minimize memory usage and improve query performance
/// 3. **Structured Data**: Metrics are organized into logical categories for easy analysis
/// 4. **Minimal Overhead**: The collection process is designed to have minimal impact on discovery performance
/// 
/// This approach enables comprehensive observability without significantly impacting the performance
/// of the system being observed.
/// </summary>
public class PerformanceMetricsCollector : IPerformanceMetricsCollector
{
    // Thread-safe collections for storing metrics
    private readonly ConcurrentDictionary<string, AssemblyMetrics> _assemblyMetrics = new();
    private readonly ConcurrentDictionary<string, CacheMetrics> _cacheMetrics = new();
    private readonly ConcurrentDictionary<string, PluginMetrics> _pluginMetrics = new();
    private readonly ConcurrentDictionary<string, CustomMetric> _customMetrics = new();
    
    // Overall system metrics
    private long _totalServiceRegistrations = 0;
    private long _totalRegistrationTicks = 0; // durations are summed in ticks: millisecond sums lose sub-millisecond scans
    private long _totalFailedRegistrations = 0;
    private readonly TimeProvider _timeProvider;
    private DateTime _startTime;

    /// <summary>
    /// Creates an empty collector.
    /// </summary>
    /// <param name="timeProvider">
    /// Clock for the collection period and scan times. Defaults to <see cref="TimeProvider.System"/> (also when the
    /// container has no <see cref="TimeProvider"/> registered).
    /// </param>
    public PerformanceMetricsCollector(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _startTime = UtcNow;
    }

    private DateTime UtcNow => _timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Records assembly scanning performance with thread-safe aggregation.
    /// 
    /// Assembly scanning metrics are crucial because scanning is often the most expensive part
    /// of the discovery process. By tracking these metrics, we can identify problematic assemblies
    /// and optimize scanning strategies.
    /// </summary>
    public void RecordAssemblyScan(string assemblyName, TimeSpan scanDuration, int servicesFound, bool wasSuccessful)
    {
        var metrics = _assemblyMetrics.GetOrAdd(assemblyName, _ => new AssemblyMetrics { AssemblyName = assemblyName });
        
        // Thread-safe updates using Interlocked operations
        Interlocked.Increment(ref metrics.ScanCount);
        Interlocked.Add(ref metrics.TotalScanTicks, scanDuration.Ticks);
        Interlocked.Add(ref metrics.TotalServicesFound, servicesFound);
        
        if (wasSuccessful)
        {
            Interlocked.Increment(ref metrics.SuccessfulScans);
        }
        else
        {
            Interlocked.Increment(ref metrics.FailedScans);
        }

        // Update last scan time (this is a simple assignment, which is atomic for DateTime)
        metrics.LastScanTime = UtcNow;
    }

    /// <summary>
    /// Records cache operation performance for monitoring cache effectiveness.
    /// 
    /// Cache metrics help us understand how effectively our caching strategy is working
    /// and whether cache configuration needs adjustment.
    /// </summary>
    public void RecordCacheOperation(string operation, bool wasHit, TimeSpan operationDuration)
    {
        var metrics = _cacheMetrics.GetOrAdd(operation, _ => new CacheMetrics { OperationType = operation });
        
        Interlocked.Increment(ref metrics.OperationCount);
        Interlocked.Add(ref metrics.TotalOperationTicks, operationDuration.Ticks);
        
        if (wasHit)
        {
            Interlocked.Increment(ref metrics.HitCount);
        }
        else
        {
            Interlocked.Increment(ref metrics.MissCount);
        }
    }

    /// <summary>
    /// Records plugin execution performance for monitoring plugin health and effectiveness.
    /// 
    /// Plugin metrics are essential for understanding the contribution and performance
    /// characteristics of individual plugins in the discovery ecosystem.
    /// </summary>
    public void RecordPluginExecution(string pluginName, TimeSpan executionDuration, int servicesDiscovered, PluginValidationResult validationResult)
    {
        var metrics = _pluginMetrics.GetOrAdd(pluginName, _ => new PluginMetrics { PluginName = pluginName });
        
        Interlocked.Increment(ref metrics.ExecutionCount);
        Interlocked.Add(ref metrics.TotalExecutionTicks, executionDuration.Ticks);
        Interlocked.Add(ref metrics.TotalServicesDiscovered, servicesDiscovered);
        
        if (validationResult.IsValid)
        {
            Interlocked.Increment(ref metrics.SuccessfulExecutions);
        }
        else
        {
            Interlocked.Increment(ref metrics.FailedExecutions);
        }
        
        Interlocked.Add(ref metrics.TotalErrors, validationResult.Errors.Count);
        Interlocked.Add(ref metrics.TotalWarnings, validationResult.Warnings.Count);
    }

    /// <summary>
    /// Records service registration performance for monitoring the final step of the discovery process.
    /// </summary>
    public void RecordServiceRegistration(int serviceCount, TimeSpan registrationDuration, int failedRegistrations)
    {
        Interlocked.Add(ref _totalServiceRegistrations, serviceCount);
        Interlocked.Add(ref _totalRegistrationTicks, registrationDuration.Ticks);
        Interlocked.Add(ref _totalFailedRegistrations, failedRegistrations);
    }

    /// <summary>
    /// Records custom metrics for specialized monitoring needs; they appear in
    /// <see cref="PerformanceMetricsSummary.CustomMetrics"/>.
    /// 
    /// This flexibility allows plugins and extensions to contribute their own metrics
    /// without requiring changes to the core collector interface. The tags of the first recording of a metric name
    /// are kept (copied); later tags are ignored.
    /// </summary>
    public void RecordCustomMetric(string metricName, double value, Dictionary<string, string>? tags = null)
    {
        var metric = _customMetrics.GetOrAdd(metricName, static (name, firstTags) => new CustomMetric
        {
            Name = name,
            Tags = firstTags is null ? [] : new Dictionary<string, string>(firstTags)
        }, tags);
        
        Interlocked.Increment(ref metric.RecordCount);
        Update(ref metric.TotalValue, value, static (total, v) => total + v);
        Update(ref metric.MinValue, value, Math.Min);
        Update(ref metric.MaxValue, value, Math.Max);
    }

    /// <summary>Lock-free read-modify-write of a double.</summary>
    private static void Update(ref double location, double value, Func<double, double, double> combine)
    {
        var current = Volatile.Read(ref location);
        while (true)
        {
            var updated = combine(current, value);
            var observed = Interlocked.CompareExchange(ref location, updated, current);
            if (observed.Equals(current))
                return;
            current = observed;
        }
    }

    /// <summary>
    /// Retrieves a comprehensive summary of all collected metrics for analysis and reporting.
    /// 
    /// This method aggregates all collected data into a structured format that's easy to
    /// analyze and export to monitoring systems.
    /// </summary>
    public PerformanceMetricsSummary GetMetricsSummary()
    {
        var summary = new PerformanceMetricsSummary
        {
            CollectionStartTime = _startTime,
            CollectionEndTime = UtcNow
        };

        // Aggregate assembly metrics
        summary.AssemblyMetrics = _assemblyMetrics.Values.Select(m => new PerformanceMetricsSummary.AssemblySummary
        {
            AssemblyName = m.AssemblyName,
            ScanCount = m.ScanCount,
            AverageScanTimeMs = m.ScanCount > 0 ? Milliseconds(m.TotalScanTicks) / m.ScanCount : 0,
            TotalServicesFound = m.TotalServicesFound,
            SuccessRate = m.ScanCount > 0 ? (double)m.SuccessfulScans / m.ScanCount * 100 : 0,
            LastScanTime = m.LastScanTime
        }).ToList();

        // Aggregate cache metrics
        summary.CacheMetrics = _cacheMetrics.Values.Select(m => new PerformanceMetricsSummary.CacheSummary
        {
            OperationType = m.OperationType,
            OperationCount = m.OperationCount,
            HitRate = m.OperationCount > 0 ? (double)m.HitCount / m.OperationCount * 100 : 0,
            AverageOperationTimeMs = m.OperationCount > 0 ? Milliseconds(m.TotalOperationTicks) / m.OperationCount : 0
        }).ToList();

        // Aggregate plugin metrics
        summary.PluginMetrics = _pluginMetrics.Values.Select(m => new PerformanceMetricsSummary.PluginSummary
        {
            PluginName = m.PluginName,
            ExecutionCount = m.ExecutionCount,
            AverageExecutionTimeMs = m.ExecutionCount > 0 ? Milliseconds(m.TotalExecutionTicks) / m.ExecutionCount : 0,
            TotalServicesDiscovered = m.TotalServicesDiscovered,
            SuccessRate = m.ExecutionCount > 0 ? (double)m.SuccessfulExecutions / m.ExecutionCount * 100 : 0,
            AverageErrorsPerExecution = m.ExecutionCount > 0 ? (double)m.TotalErrors / m.ExecutionCount : 0,
            AverageWarningsPerExecution = m.ExecutionCount > 0 ? (double)m.TotalWarnings / m.ExecutionCount : 0
        }).ToList();

        summary.CustomMetrics = _customMetrics.Values.Select(m =>
        {
            var count = Interlocked.Read(ref m.RecordCount);
            return new PerformanceMetricsSummary.CustomMetricSummary
            {
                Name = m.Name,
                RecordCount = count,
                Total = Volatile.Read(ref m.TotalValue),
                Minimum = count > 0 ? Volatile.Read(ref m.MinValue) : 0,
                Maximum = count > 0 ? Volatile.Read(ref m.MaxValue) : 0,
                Tags = new Dictionary<string, string>(m.Tags)
            };
        }).OrderBy(m => m.Name, StringComparer.Ordinal).ToList();

        // Overall system metrics
        summary.TotalServiceRegistrations = _totalServiceRegistrations;
        summary.AverageRegistrationTimeMs = _totalServiceRegistrations > 0 ? Milliseconds(_totalRegistrationTicks) / _totalServiceRegistrations : 0;
        summary.RegistrationFailureRate = _totalServiceRegistrations > 0 ? (double)_totalFailedRegistrations / _totalServiceRegistrations * 100 : 0;

        return summary;
    }

    /// <summary>
    /// Resets all collected metrics, starting fresh collection from this point.
    /// </summary>
    public void ResetMetrics()
    {
        _assemblyMetrics.Clear();
        _cacheMetrics.Clear();
        _pluginMetrics.Clear();
        _customMetrics.Clear();
        
        _totalServiceRegistrations = 0;
        _totalRegistrationTicks = 0;
        _totalFailedRegistrations = 0;
        _startTime = UtcNow;
    }

    private static double Milliseconds(long ticks) => (double)ticks / TimeSpan.TicksPerMillisecond;

    // Internal metric storage classes
    private class AssemblyMetrics
    {
        public string AssemblyName = string.Empty;
        public long ScanCount = 0;
        public long TotalScanTicks = 0;
        public long TotalServicesFound = 0;
        public long SuccessfulScans = 0;
        public long FailedScans = 0;
        public DateTime LastScanTime = DateTime.MinValue;
    }

    private class CacheMetrics
    {
        public string OperationType = string.Empty;
        public long OperationCount = 0;
        public long TotalOperationTicks = 0;
        public long HitCount = 0;
        public long MissCount = 0;
    }

    private class PluginMetrics
    {
        public string PluginName = string.Empty;
        public long ExecutionCount = 0;
        public long TotalExecutionTicks = 0;
        public long TotalServicesDiscovered = 0;
        public long SuccessfulExecutions = 0;
        public long FailedExecutions = 0;
        public long TotalErrors = 0;
        public long TotalWarnings = 0;
    }

    private class CustomMetric
    {
        public string Name = string.Empty;
        public long RecordCount = 0;
        public double TotalValue;
        public double MinValue = double.PositiveInfinity;
        public double MaxValue = double.NegativeInfinity;
        public Dictionary<string, string> Tags = new();
    }
}
using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Performance;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Performance;

/// <summary>
/// <see cref="PerformanceMetricsCollector"/> aggregation. Durations are passed in explicitly, so every value is
/// deterministic; timestamps are only checked for ordering.
/// </summary>
public sealed class PerformanceMetricsCollectorTests
{
    [Fact]
    public void Assembly_scans_are_aggregated_per_assembly()
    {
        var collector = new PerformanceMetricsCollector();
        collector.RecordAssemblyScan("A", TimeSpan.FromMilliseconds(10), 4, true);
        collector.RecordAssemblyScan("A", TimeSpan.FromMilliseconds(30), 2, false);
        collector.RecordAssemblyScan("B", TimeSpan.FromMilliseconds(5), 1, true);

        var summary = collector.GetMetricsSummary();

        var a = Assert.Single(summary.AssemblyMetrics, m => m.AssemblyName == "A");
        Assert.Equal(2, a.ScanCount);
        Assert.Equal(20, a.AverageScanTimeMs);
        Assert.Equal(6, a.TotalServicesFound);
        Assert.Equal(50, a.SuccessRate);
        Assert.Equal(3, a.AverageServicesPerScan);
        Assert.NotEqual(DateTime.MinValue, a.LastScanTime);
        Assert.Equal("A", summary.SlowestAssembly!.AssemblyName);
    }

    [Fact]
    public void Cache_operations_are_aggregated_per_operation()
    {
        var collector = new PerformanceMetricsCollector();
        collector.RecordCacheOperation("Get", true, TimeSpan.FromMilliseconds(2));
        collector.RecordCacheOperation("Get", true, TimeSpan.FromMilliseconds(4));
        collector.RecordCacheOperation("Get", false, TimeSpan.FromMilliseconds(6));
        collector.RecordCacheOperation("Set", true, TimeSpan.FromMilliseconds(1));

        var summary = collector.GetMetricsSummary();

        var get = Assert.Single(summary.CacheMetrics, m => m.OperationType == "Get");
        Assert.Equal(3, get.OperationCount);
        Assert.Equal(200.0 / 3, get.HitRate, 10);
        Assert.Equal(100.0 / 3, get.MissRate, 10);
        Assert.Equal(4, get.AverageOperationTimeMs);
        Assert.Equal("Set", summary.MostEffectiveCache!.OperationType);
    }

    [Fact]
    public void Plugin_executions_are_aggregated_per_plugin()
    {
        var collector = new PerformanceMetricsCollector();
        collector.RecordPluginExecution("P", TimeSpan.FromMilliseconds(8), 3, PluginValidationResult.Success());
        collector.RecordPluginExecution("P", TimeSpan.FromMilliseconds(12), 1,
            PluginValidationResult.Failure("e1").AddError("e2").AddWarning("w"));

        var plugin = Assert.Single(collector.GetMetricsSummary().PluginMetrics);

        Assert.Equal("P", plugin.PluginName);
        Assert.Equal(2, plugin.ExecutionCount);
        Assert.Equal(10, plugin.AverageExecutionTimeMs);
        Assert.Equal(4, plugin.TotalServicesDiscovered);
        Assert.Equal(50, plugin.SuccessRate);
        Assert.Equal(1, plugin.AverageErrorsPerExecution);
        Assert.Equal(2, plugin.AverageServicesPerExecution);
    }

    [Fact]
    public void Service_registrations_are_aggregated()
    {
        var collector = new PerformanceMetricsCollector();
        collector.RecordServiceRegistration(10, TimeSpan.FromMilliseconds(40), 1);
        collector.RecordServiceRegistration(10, TimeSpan.FromMilliseconds(60), 3);

        var summary = collector.GetMetricsSummary();

        Assert.Equal(20, summary.TotalServiceRegistrations);
        Assert.Equal(5, summary.AverageRegistrationTimeMs);
        Assert.Equal(20, summary.RegistrationFailureRate);
        Assert.True(summary.CollectionEndTime >= summary.CollectionStartTime);
    }

    [Fact]
    public void ResetMetrics_clears_everything()
    {
        var collector = new PerformanceMetricsCollector();
        collector.RecordAssemblyScan("A", TimeSpan.FromMilliseconds(1), 1, true);
        collector.RecordCacheOperation("Get", true, TimeSpan.Zero);
        collector.RecordPluginExecution("P", TimeSpan.Zero, 1, PluginValidationResult.Success());
        collector.RecordServiceRegistration(1, TimeSpan.FromMilliseconds(1), 0);
        collector.RecordCustomMetric("m", 1.5, new Dictionary<string, string> { ["k"] = "v" });

        collector.ResetMetrics();

        var summary = collector.GetMetricsSummary();
        Assert.Empty(summary.AssemblyMetrics);
        Assert.Empty(summary.CacheMetrics);
        Assert.Empty(summary.PluginMetrics);
        Assert.Equal(0, summary.TotalServiceRegistrations);
        Assert.Equal(0, summary.AverageRegistrationTimeMs);
        Assert.Equal(0, summary.RegistrationFailureRate);
    }

    [Fact]
    public void Custom_metric_tracks_count_total_min_and_max()
    {
        var collector = new PerformanceMetricsCollector();

        collector.RecordCustomMetric("m", 0);
        collector.RecordCustomMetric("m", 5.25);
        collector.RecordCustomMetric("m", 2.5);

        Assert.Equal((3L, 7.75, 0d, 5.25), Custom(collector, "m"));
        Assert.Null(Custom(collector, "other"));
    }

    [Fact]
    public void Custom_metric_handles_negative_values()
    {
        var collector = new PerformanceMetricsCollector();

        collector.RecordCustomMetric("m", -3);
        collector.RecordCustomMetric("m", -1);

        Assert.Equal((2L, -4d, -3d, -1d), Custom(collector, "m"));
    }

    [Fact]
    public void Custom_metric_min_and_max_are_exact_under_concurrent_recording()
    {
        var collector = new PerformanceMetricsCollector();
        const int count = 20_000;

        Parallel.For(1, count + 1, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => collector.RecordCustomMetric("m", i));

        Assert.Equal((count, count * (count + 1) / 2d, 1d, count), Custom(collector, "m"));
    }

    [Fact]
    public void Custom_metrics_appear_in_the_summary_with_the_tags_of_their_first_recording()
    {
        var collector = new PerformanceMetricsCollector();
        var tags = new Dictionary<string, string> { ["source"] = "first" };
        collector.RecordCustomMetric("zeta", 4, tags);
        collector.RecordCustomMetric("zeta", 2, new Dictionary<string, string> { ["source"] = "second" });
        collector.RecordCustomMetric("alpha", 1);
        tags["source"] = "changed later";

        var metrics = collector.GetMetricsSummary().CustomMetrics;

        Assert.Equal(["alpha", "zeta"], metrics.Select(m => m.Name));
        var zeta = metrics[1];
        Assert.Equal((2L, 6d, 2d, 4d, 3d), (zeta.RecordCount, zeta.Total, zeta.Minimum, zeta.Maximum, zeta.Average));
        Assert.Equal(new Dictionary<string, string> { ["source"] = "first" }, zeta.Tags);
        Assert.Empty(metrics[0].Tags);
        Assert.Equal(0, new PerformanceMetricsSummary.CustomMetricSummary().Average);
    }

    [Fact]
    public void Sub_millisecond_durations_keep_their_precision()
    {
        var collector = new PerformanceMetricsCollector();
        var quarter = TimeSpan.FromMicroseconds(250);
        collector.RecordAssemblyScan("A", quarter, 1, true);
        collector.RecordCacheOperation("Get", true, quarter);
        collector.RecordPluginExecution("P", quarter, 1, PluginValidationResult.Success());
        collector.RecordServiceRegistration(1, quarter, 0);

        var summary = collector.GetMetricsSummary();

        Assert.Equal(0.25, Assert.Single(summary.AssemblyMetrics).AverageScanTimeMs);
        Assert.Equal(0.25, Assert.Single(summary.CacheMetrics).AverageOperationTimeMs);
        Assert.Equal(0.25, Assert.Single(summary.PluginMetrics).AverageExecutionTimeMs);
        Assert.Equal(0.25, summary.AverageRegistrationTimeMs);
    }

    [Fact]
    public void Plugin_warnings_are_averaged_per_execution()
    {
        var collector = new PerformanceMetricsCollector();
        var warned = PluginValidationResult.Success();
        warned.AddWarning("w1");
        warned.AddWarning("w2");
        collector.RecordPluginExecution("P", TimeSpan.Zero, 0, warned);
        collector.RecordPluginExecution("P", TimeSpan.Zero, 0, PluginValidationResult.Success());

        Assert.Equal(1, Assert.Single(collector.GetMetricsSummary().PluginMetrics).AverageWarningsPerExecution);
    }

    private static (long, double, double, double)? Custom(PerformanceMetricsCollector collector, string name) =>
        collector.GetMetricsSummary().CustomMetrics.SingleOrDefault(m => m.Name == name) is { } m
            ? (m.RecordCount, m.Total, m.Minimum, m.Maximum)
            : null;

    [Fact]
    public void Empty_summary_has_no_slowest_or_most_effective_entries()
    {
        var summary = new PerformanceMetricsCollector().GetMetricsSummary();

        Assert.Null(summary.SlowestAssembly);
        Assert.Null(summary.SlowestPlugin);
        Assert.Null(summary.MostEffectiveCache);
    }

    [Fact]
    public void NoOp_collector_records_nothing()
    {
        var collector = new NoOpPerformanceMetricsCollector();
        collector.RecordAssemblyScan("A", TimeSpan.FromMilliseconds(1), 1, true);
        collector.RecordCacheOperation("Get", true, TimeSpan.Zero);
        collector.RecordPluginExecution("P", TimeSpan.Zero, 1, PluginValidationResult.Success());
        collector.RecordServiceRegistration(1, TimeSpan.Zero, 0);
        collector.RecordCustomMetric("m", 1);
        collector.ResetMetrics();

        var summary = collector.GetMetricsSummary();

        Assert.Empty(summary.AssemblyMetrics);
        Assert.Empty(summary.CacheMetrics);
        Assert.Empty(summary.PluginMetrics);
        Assert.Empty(summary.CustomMetrics);
        Assert.Equal(0, summary.TotalServiceRegistrations);
    }

    // ── PerformanceMetricsSummary ──

    [Theory]
    [InlineData(81, 9, "Excellent")]
    [InlineData(81, 10, "Good")]
    [InlineData(61, 49, "Good")]
    [InlineData(61, 50, "Fair")]
    [InlineData(41, 500, "Fair")]
    [InlineData(40, 0, "Poor")]
    public void Cache_effectiveness_rating(double hitRate, double averageMs, string expected)
    {
        var cache = new PerformanceMetricsSummary.CacheSummary { HitRate = hitRate, AverageOperationTimeMs = averageMs };

        Assert.Equal(expected, cache.EffectivenessRating);
    }

    [Theory]
    [InlineData(96, 0.09, "Healthy")]
    [InlineData(96, 0.1, "Warning")]
    [InlineData(86, 0.49, "Warning")]
    [InlineData(86, 0.5, "Critical")]
    [InlineData(85, 0, "Critical")]
    public void Plugin_health_status(double successRate, double averageErrors, string expected)
    {
        var plugin = new PerformanceMetricsSummary.PluginSummary { SuccessRate = successRate, AverageErrorsPerExecution = averageErrors };

        Assert.Equal(expected, plugin.HealthStatus);
    }

    [Fact]
    public void Text_report_lists_each_section_that_has_data()
    {
        var start = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var summary = new PerformanceMetricsSummary
        {
            CollectionStartTime = start,
            CollectionEndTime = start.AddMinutes(3),
            TotalServiceRegistrations = 12,
            AverageRegistrationTimeMs = 1.5,
            RegistrationFailureRate = 0,
            AssemblyMetrics = [new() { AssemblyName = "Fast", AverageScanTimeMs = 1 }, new() { AssemblyName = "Slow", AverageScanTimeMs = 9 }],
            PluginMetrics = [new() { PluginName = "Plug", AverageExecutionTimeMs = 2, SuccessRate = 100 }],
            CacheMetrics = [new() { OperationType = "Get", HitRate = 90 }],
            CustomMetrics = [new() { Name = "probe", RecordCount = 2, Total = 3, Minimum = 1, Maximum = 2 }]
        };

        var report = summary.GenerateTextReport();

        Assert.Equal(TimeSpan.FromMinutes(3), summary.CollectionDuration);
        Assert.Contains("Collection Period: 2026-01-02 03:04:05 to 2026-01-02 03:07:05", report);
        Assert.Contains("Total Services Registered: 12", report);
        Assert.Contains("Assemblies Scanned: 2", report);
        Assert.Contains("Slowest Assembly: Slow", report);
        Assert.Contains("Slowest Plugin: Plug", report);
        Assert.Contains("Most Effective Cache: Get", report);
        Assert.Contains("Custom Metrics:", report);
        Assert.Contains("probe: count 2, avg 1", report);
    }

    [Fact]
    public void Text_report_without_details_has_only_the_overview()
    {
        var report = new PerformanceMetricsSummary().GenerateTextReport();

        Assert.Contains("Service Registration Overview:", report);
        Assert.DoesNotContain("Assembly Scanning Performance:", report);
        Assert.DoesNotContain("Plugin Performance:", report);
        Assert.DoesNotContain("Cache Performance:", report);
        Assert.DoesNotContain("Custom Metrics:", report);
    }
}

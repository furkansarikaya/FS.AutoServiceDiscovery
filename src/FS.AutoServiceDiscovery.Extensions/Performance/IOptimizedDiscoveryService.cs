using System.Reflection;
using FS.AutoServiceDiscovery.Extensions.Configuration;

namespace FS.AutoServiceDiscovery.Extensions.Performance;

/// <summary>
/// Runs discovery without registering anything and reports what it found, with cache and timing details.
/// Registered by <c>AddAutoDiscoveryInfrastructure</c>; it uses the container's assembly scan cache, naming
/// conventions, plugin coordinator and metrics collector.
/// </summary>
public interface IOptimizedDiscoveryService
{
    /// <summary>
    /// Discovers the services of <paramref name="assemblies"/> with the same pipeline as <c>AddAutoServices</c>
    /// (scan, filters, service-type resolution), then runs the plugins registered with the plugin coordinator.
    /// Discovery is synchronous: the returned task is already completed.
    /// </summary>
    /// <param name="assemblies">The assemblies to scan.</param>
    /// <param name="options">The discovery options.</param>
    /// <returns>
    /// The discovered registrations (decorators included, with <see cref="ServiceRegistrationInfo.IsDecorator"/> set).
    /// Failures are reported through <see cref="OptimizedDiscoveryResult.IsSuccessful"/> rather than thrown.
    /// </returns>
    Task<OptimizedDiscoveryResult> DiscoverServicesAsync(IEnumerable<Assembly> assemblies, AutoServiceOptions options);

    /// <summary>Gets the metrics recorded by the container's metrics collector.</summary>
    /// <returns>The metrics summary.</returns>
    PerformanceMetricsSummary GetPerformanceStatistics();

    /// <summary>Clears the assembly scan cache, the per-type metadata cache and the recorded metrics.</summary>
    void Reset();
}

using System.Globalization;
using System.Text;
using FS.AutoServiceDiscovery.Extensions.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions.Reporting;

/// <summary>Which kind of discovery produced a <see cref="DiscoveryReport"/>.</summary>
public enum DiscoveryOperation
{
    /// <summary>The services were added to an <see cref="IServiceCollection"/> (every <c>AddAutoServices*</c> entry point and <c>Apply()</c>).</summary>
    Register,

    /// <summary><c>IOptimizedDiscoveryService.DiscoverServicesAsync</c>: nothing was registered, the report lists what would be.</summary>
    Discover
}

/// <summary>A service type registration made (or, for <see cref="DiscoveryOperation.Discover"/>, found) by discovery.</summary>
/// <param name="ServiceType">The registered service type (an open generic definition for open generic registrations).</param>
/// <param name="ImplementationType">The implementation class.</param>
/// <param name="Lifetime">The lifetime it was registered with.</param>
/// <param name="ServiceKey">The service key, or null for a non-keyed registration.</param>
/// <param name="Rule">The rule that chose <paramref name="ServiceType"/>.</param>
/// <param name="Order">The registration order of the attribute.</param>
public sealed record ReportedRegistration(Type ServiceType, Type ImplementationType, ServiceLifetime Lifetime, object? ServiceKey,
    ServiceTypeRule Rule, int Order);

/// <summary>A class discovery left out, and why.</summary>
/// <param name="Type">The class (for <see cref="DiscoverySkipReason.DecoratorTargetMissing"/> and <see cref="DiscoverySkipReason.InvalidDecorator"/>, the decorator).</param>
/// <param name="Reason">The reason; <see cref="DiscoverySkipReasons.ToTag"/> gives the telemetry tag value.</param>
public sealed record SkippedCandidate(Type Type, DiscoverySkipReason Reason);

/// <summary>A decorator wrapped around a service.</summary>
/// <param name="ServiceType">The decorated service type.</param>
/// <param name="DecoratorType">The decorator class.</param>
/// <param name="Order">The decorator order (lower wraps first).</param>
public sealed record AppliedDecorator(Type ServiceType, Type DecoratorType, int Order);

/// <summary>An assembly discovery scanned.</summary>
/// <param name="Assembly">The assembly.</param>
/// <param name="CacheResult">How the assembly scan cache was used, or <see cref="ScanCacheResult.Generated"/> when the
/// candidates came from the assembly's generated manifest.</param>
/// <param name="Duration">How long the scan took, cache lookup included.</param>
public sealed record ScannedAssembly(System.Reflection.Assembly Assembly, ScanCacheResult CacheResult, TimeSpan Duration)
{
    /// <summary>The assembly's simple name.</summary>
    public string Name => Assembly.GetName().Name ?? "unknown";
}

/// <summary>
/// What one discovery did: the services it registered and how their service types were chosen, the classes it skipped
/// and why, decorators, assemblies scanned, scope validation and the duration. Immutable.
/// </summary>
/// <remarks>
/// Obtain it with <c>AutoServiceOptions.OnDiscoveryCompleted</c> (fluent: <c>OnDiscoveryCompleted(...)</c>). The callback
/// runs once per discovery, after the services are registered and the scope validation ran, also when a fluent
/// <c>When(...)</c> condition skipped the discovery (<see cref="DiscoverySkipped"/>); it does not run when discovery
/// throws. Discovery collects the lists only when a callback is set. The duration is measured with
/// <c>AutoServiceOptions.TimeProvider</c>.
/// </remarks>
public sealed class DiscoveryReport
{
    internal DiscoveryReport(DiscoveryOperation operation, TimeSpan duration, bool discoverySkipped, IReadOnlyList<ScannedAssembly> assemblies,
        IReadOnlyList<ReportedRegistration> services, IReadOnlyList<ReportedRegistration> duplicatesPrevented,
        IReadOnlyList<SkippedCandidate> skipped, IReadOnlyList<AppliedDecorator> decorators, ScopeValidationResult? scopeValidation)
    {
        Operation = operation;
        Duration = duration;
        DiscoverySkipped = discoverySkipped;
        Assemblies = assemblies;
        Services = services;
        DuplicatesPrevented = duplicatesPrevented;
        Skipped = skipped;
        Decorators = decorators;
        ScopeValidation = scopeValidation;
    }

    /// <summary>The kind of discovery.</summary>
    public DiscoveryOperation Operation { get; }

    /// <summary>How long discovery took, measured with <c>AutoServiceOptions.TimeProvider</c>.</summary>
    public TimeSpan Duration { get; }

    /// <summary>True when a fluent <c>When(...)</c> condition was not satisfied: nothing was discovered or registered.</summary>
    public bool DiscoverySkipped { get; }

    /// <summary>The assemblies scanned, in the order they were given.</summary>
    public IReadOnlyList<ScannedAssembly> Assemblies { get; }

    /// <summary>
    /// One entry per service type added to the collection, in registration order (plugin services included). For
    /// <see cref="DiscoveryOperation.Discover"/>, the service types that would be added.
    /// </summary>
    public IReadOnlyList<ReportedRegistration> Services { get; }

    /// <summary>Registrations <c>TryAdd</c> left out because the service type was already registered.</summary>
    public IReadOnlyList<ReportedRegistration> DuplicatesPrevented { get; }

    /// <summary>The classes left out, each with the reason (the vocabulary of the <c>skip.reason</c> telemetry tag).</summary>
    public IReadOnlyList<SkippedCandidate> Skipped { get; }

    /// <summary>
    /// The decorators applied, in application order. For <see cref="DiscoveryOperation.Discover"/>, the decorators found.
    /// </summary>
    public IReadOnlyList<AppliedDecorator> Decorators { get; }

    /// <summary>
    /// The scope validation result, or null when <c>EnableScopeValidation</c> is off (or discovery was skipped). Treat it
    /// as read-only.
    /// </summary>
    public ScopeValidationResult? ScopeValidation { get; }

    /// <summary>A one-line summary.</summary>
    public override string ToString() => DiscoverySkipped
        ? $"Discovery skipped (a When(...) condition was not satisfied) in {Format(Duration)}"
        : string.Create(CultureInfo.InvariantCulture,
            $"Discovery {Operation}: {Services.Count} services, {Decorators.Count} decorators, {Skipped.Count} skipped, {Assemblies.Count} assemblies in {Format(Duration)}");

    /// <summary>A multi-line, human-readable report with every list.</summary>
    public string GenerateTextReport()
    {
        var report = new StringBuilder();
        report.AppendLine("=== Discovery Report ===");
        report.AppendLine(CultureInfo.InvariantCulture, $"Operation: {Operation}");
        report.AppendLine(CultureInfo.InvariantCulture, $"Duration: {Format(Duration)}");
        if (DiscoverySkipped)
        {
            report.AppendLine("Discovery skipped: a When(...) condition was not satisfied.");
            return report.ToString();
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"Assemblies scanned: {Assemblies.Count}");
        foreach (var assembly in Assemblies)
            report.AppendLine(CultureInfo.InvariantCulture, $"  {assembly.Name} (cache: {assembly.CacheResult}, {Format(assembly.Duration)})");

        report.AppendLine(CultureInfo.InvariantCulture, $"Services: {Services.Count}");
        foreach (var service in Services)
            report.AppendLine(CultureInfo.InvariantCulture, $"  {Describe(service)}");

        if (DuplicatesPrevented.Count > 0)
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"Duplicates prevented (TryAdd): {DuplicatesPrevented.Count}");
            foreach (var service in DuplicatesPrevented)
                report.AppendLine(CultureInfo.InvariantCulture, $"  {Describe(service)}");
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"Decorators: {Decorators.Count}");
        foreach (var decorator in Decorators)
            report.AppendLine(CultureInfo.InvariantCulture, $"  {decorator.DecoratorType.Name} decorates {decorator.ServiceType.Name} (order {decorator.Order})");

        report.AppendLine(CultureInfo.InvariantCulture, $"Skipped: {Skipped.Count}");
        foreach (var skipped in Skipped)
            report.AppendLine(CultureInfo.InvariantCulture, $"  {skipped.Type.Name}: {skipped.Reason.ToTag()}");

        if (ScopeValidation is { } scopes)
        {
            report.AppendLine(CultureInfo.InvariantCulture,
                $"Scope validation: {(scopes.IsValid ? "valid" : "invalid")}, {scopes.Violations.Count} violations, {scopes.Warnings.Count} warnings");
            foreach (var violation in scopes.Violations)
                report.AppendLine(CultureInfo.InvariantCulture, $"  violation: {violation.Message}");
            foreach (var warning in scopes.Warnings)
                report.AppendLine(CultureInfo.InvariantCulture, $"  warning: {warning.Message}");
        }

        return report.ToString();
    }

    private static string Describe(ReportedRegistration service)
    {
        var key = service.ServiceKey is null ? "" : $", key: {service.ServiceKey}";
        return $"{service.ServiceType.Name} -> {service.ImplementationType.Name} ({service.Lifetime}{key}, rule: {service.Rule})";
    }

    private static string Format(TimeSpan duration) => duration.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture) + "ms";
}

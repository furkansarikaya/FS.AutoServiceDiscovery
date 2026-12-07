using System.Diagnostics.Metrics;
using FS.AutoServiceDiscovery.Extensions.Caching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Configuration;

/// <summary>
/// Configuration options for automatic service discovery and registration with performance optimization settings.
/// </summary>
/// <example>
/// <code>
/// services.AddAutoServices(options =>
/// {
///     options.Profile = "Production";
///     options.EnableLogging = true;
///     options.EnablePerformanceOptimizations = true;
///     options.UseTryAddByDefault = true;
///     options.EnableScopeValidation = true;
/// }, Assembly.GetExecutingAssembly());
/// </code>
/// </example>
/// <remarks>
/// This class centralizes all configuration for the service discovery process including
/// profile-based filtering, performance tuning, scope validation, and TryAdd defaults.
/// </remarks>
/// <seealso cref="ServiceRegistrationInfo"/>
public class AutoServiceOptions
{
    /// <summary>
    /// Gets or sets the active profile for profile-based service registration.
    /// Services marked with specific profiles will only be registered when this profile matches.
    /// </summary>
    public string? Profile { get; set; }
    
    /// <summary>
    /// Gets or sets whether the application is running in a test environment.
    /// Services marked with IgnoreInTests = true will be skipped during registration.
    /// Default is false.
    /// </summary>
    public bool IsTestEnvironment { get; set; } = false;

    /// <summary>
    /// Gets or sets the environment name <c>[ConditionalService]</c> conditions see
    /// (<see cref="Attributes.IConditionalContext.Environment"/>). When null (the default) it is the value of the
    /// <c>ASPNETCORE_ENVIRONMENT</c> variable, else <c>DOTNET_ENVIRONMENT</c>, else <c>Testing</c> when
    /// <see cref="IsTestEnvironment"/> is set, else <c>Production</c>. Fluent <c>WithEnvironment(name)</c> sets it.
    /// </summary>
    public string? EnvironmentName { get; set; }

    /// <summary>Reads environment variables for <see cref="EnvironmentName"/>; tests replace it instead of changing the process environment.</summary>
    internal Func<string, string?>? EnvironmentVariableReader { get; set; }
    
    /// <summary>
    /// Gets or sets whether discovery writes log messages (to <see cref="LoggerFactory"/>, or else to an
    /// <see cref="ILoggerFactory"/> instance registered in the service collection). When false, nothing is logged.
    /// Default is true.
    /// </summary>
    public bool EnableLogging { get; set; } = true;
    
    /// <summary>
    /// Gets or sets the logger factory discovery logs to. When null, an <see cref="ILoggerFactory"/> instance
    /// registered in the service collection (e.g. <c>services.AddSingleton&lt;ILoggerFactory&gt;(factory)</c>) is used;
    /// a factory registered by type, as <c>AddLogging()</c> does, cannot be used before the container is built, so
    /// discovery then does not log. Ignored when <see cref="EnableLogging"/> is false.
    /// </summary>
    public ILoggerFactory? LoggerFactory { get; set; }

    /// <summary>
    /// Gets or sets the clock discovery measures durations with (log messages, metrics and spans). Default is
    /// <see cref="TimeProvider.System"/>; tests can pass a fake provider to get exact, repeatable durations.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public TimeProvider TimeProvider
    {
        get;
        set => field = value ?? throw new ArgumentNullException(nameof(value));
    } = TimeProvider.System;

    /// <summary>
    /// Gets or sets the meter factory discovery creates its <see cref="Meter"/> with
    /// (<see cref="Diagnostics.AutoServiceDiscoveryTelemetry.MeterName"/>, one set of instruments per factory). When
    /// null, metrics go to a process-wide static meter of the same name. A factory keeps the measurements of one host
    /// or test apart from the others.
    /// </summary>
    public IMeterFactory? MeterFactory { get; set; }

    /// <summary>
    /// Gets or sets a callback that receives the <see cref="Reporting.DiscoveryReport"/> of every discovery that uses
    /// these options: registered services and the rule that chose their service type, skipped classes with the reason,
    /// decorators, scanned assemblies, scope validation and duration. Called once per discovery, after registration,
    /// also when a fluent <c>When(...)</c> condition skipped the discovery; not called when discovery throws. The report
    /// is collected only when this is set. Default is null.
    /// </summary>
    public Action<Reporting.DiscoveryReport>? OnDiscoveryCompleted { get; set; }

    /// <summary>
    /// Gets or sets the configuration instance used for conditional service registration.
    /// Required for services that use <see cref="Attributes.ConditionalServiceAttribute"/>.
    /// </summary>
    public IConfiguration? Configuration { get; set; }

    /// <summary>
    /// Gets or sets named conditions that <see cref="Attributes.IServiceCondition"/> implementations can query with
    /// <see cref="Attributes.IConditionalContext.EvaluateCustomCondition"/>. Each receives the same context.
    /// Names are case-sensitive.
    /// </summary>
    public Dictionary<string, Func<Attributes.IConditionalContext, bool>> CustomConditions { get; set; } = new(StringComparer.Ordinal);
    
    /// <summary>
    /// Gets or sets whether assembly scans go through the assembly scan cache: <see cref="CustomCache"/> when set,
    /// otherwise a process-wide in-memory cache. Only the raw candidate types are cached; every other option is
    /// applied after the cache, so it never changes what is registered. Default is true.
    /// </summary>
    public bool EnablePerformanceOptimizations { get; set; } = true;
    
    /// <summary>
    /// Gets or sets whether several assemblies may be scanned in parallel. Only discoveries of four or more
    /// assemblies are parallelized; registrations come out in the same order either way. Default is true.
    /// </summary>
    public bool EnableParallelProcessing { get; set; } = true;
    
    /// <summary>
    /// Gets or sets the assembly scan cache to use instead of the process-wide default cache. Used only when
    /// <see cref="EnablePerformanceOptimizations"/> is true.
    /// </summary>
    public IAssemblyScanCache? CustomCache { get; set; }
    
    /// <summary>
    /// Gets or sets the maximum number of assemblies scanned at the same time when
    /// <see cref="EnableParallelProcessing"/> is true. Null means the number of processors; 1 scans sequentially.
    /// Values below 1 are rejected with an <see cref="ArgumentOutOfRangeException"/> when discovery runs.
    /// </summary>
    public int? MaxDegreeOfParallelism { get; set; }

    /// <summary>
    /// Gets or sets the lifetime of services whose <see cref="Attributes.ServiceRegistrationAttribute"/> or
    /// <see cref="Attributes.OpenGenericRegistrationAttribute"/> was declared without a lifetime. Default is Scoped.
    /// </summary>
    public ServiceLifetime DefaultLifetime { get; set; } = ServiceLifetime.Scoped;

    /// <summary>
    /// Gets or sets whether to use TryAdd pattern globally for all service registrations.
    /// When true, all services use TryAdd to prevent duplicate registrations.
    /// Individual services can override this with their attribute settings.
    /// </summary>
    /// <remarks>
    /// When enabled globally, all service registrations will use
    /// ServiceCollectionDescriptorExtensions.TryAdd
    /// unless explicitly overridden at the attribute level.
    /// This is useful for modular applications where assemblies may be scanned multiple times.
    /// </remarks>
    public bool UseTryAddByDefault { get; set; } = false;

    /// <summary>
    /// Gets or sets whether to enable scope validation after service registration.
    /// When enabled, validates that service lifetimes don't create captive dependency issues
    /// (e.g., a Singleton depending on a Scoped service).
    /// Default is false.
    /// </summary>
    /// <remarks>
    /// Scope validation analyzes constructor dependencies to detect potential lifetime mismatches.
    /// It is recommended to enable this during development and testing.
    /// </remarks>
    public bool EnableScopeValidation { get; set; } = false;

    /// <summary>
    /// Gets or sets whether to throw an exception when a scope violation is detected.
    /// When false, violations are logged as warnings but do not prevent application startup.
    /// Default is false.
    /// </summary>
    /// <remarks>
    /// Setting this to true is recommended for CI/CD pipelines to catch captive dependency
    /// issues before deployment.
    /// </remarks>
    public bool ThrowOnScopeViolation { get; set; } = false;

    /// <summary>
    /// Gets or sets type exclusion filters applied during discovery.
    /// Types matching any filter will be excluded from registration.
    /// Primarily used by the Fluent API.
    /// </summary>
    public List<Func<Type, bool>> TypeExcludeFilters { get; set; } = [];

    /// <summary>
    /// Gets or sets type inclusion filters applied during discovery.
    /// When set, only types matching the filters will be registered.
    /// Primarily used by the Fluent API.
    /// </summary>
    public List<Func<Type, bool>> TypeIncludeFilters { get; set; } = [];

    /// <summary>
    /// Set by the fluent configuration when one of its <c>When(...)</c> conditions is not satisfied: discovery then
    /// registers nothing (attribute discovery and plugins alike).
    /// </summary>
    internal bool SkipDiscovery { get; set; }

    /// <summary>
    /// Whether an assembly's generated manifest (<see cref="SourceGeneration.GeneratedManifestRegistry"/>) replaces the
    /// reflection scan. Always true outside tests; tests turn it off per run to compare both scans or to exercise the
    /// scan cache, which a manifest bypasses.
    /// </summary>
    internal bool UseGeneratedManifests { get; set; } = true;
}
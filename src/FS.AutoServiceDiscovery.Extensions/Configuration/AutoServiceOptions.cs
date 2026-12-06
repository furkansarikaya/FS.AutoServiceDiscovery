using FS.AutoServiceDiscovery.Extensions.Caching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
    /// Gets or sets whether discovery writes log messages (to the <c>ILoggerFactory</c> instance registered in the
    /// service collection). When false, nothing is logged. Default is true.
    /// </summary>
    public bool EnableLogging { get; set; } = true;
    
    /// <summary>
    /// Gets or sets the configuration instance used for conditional service registration.
    /// Required for services that use <see cref="Attributes.ConditionalServiceAttribute"/>.
    /// </summary>
    public IConfiguration? Configuration { get; set; }
    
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
    /// Gets or sets whether to enable detailed performance metrics collection.
    /// When enabled, detailed timing and cache statistics will be collected and can be accessed
    /// through the GetCacheStatistics method.
    /// Default is false (to minimize overhead in production).
    /// </summary>
    public bool EnablePerformanceMetrics { get; set; } = false;
    
    /// <summary>
    /// Gets or sets whether to enable plugin registration.
    /// When enabled, plugins can be registered and discovered.
    /// Default is false.
    /// </summary>
    public bool EnablePlugins { get; set; } = false;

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
}
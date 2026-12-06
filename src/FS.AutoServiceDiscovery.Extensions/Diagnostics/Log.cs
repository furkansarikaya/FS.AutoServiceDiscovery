using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Diagnostics;

/// <summary>
/// Every log message of the library, source-generated (<see cref="LoggerMessageAttribute"/>): templates are parsed at
/// compile time and nothing is formatted or boxed unless the level is enabled. Event ids: 1xx discovery, 2xx assembly
/// scan, 3xx registration and decorators, 4xx plugins, 5xx scope validation, 6xx plugin coordinator and optimized
/// discovery service.
/// </summary>
internal static partial class Log
{
    // ── 1xx discovery ──

    [LoggerMessage(EventId = 100, Level = LogLevel.Information,
        Message = "Service discovery skipped: a When(...) condition of the fluent configuration is not satisfied.")]
    public static partial void DiscoverySkipped(ILogger logger);

    [LoggerMessage(EventId = 101, Level = LogLevel.Information,
        Message = "Service discovery completed in {Duration:F1}ms. Registered {Count} services from {AssemblyCount} assemblies.")]
    public static partial void DiscoveryCompleted(ILogger logger, double duration, int count, int assemblyCount);

    [LoggerMessage(EventId = 102, Level = LogLevel.Warning,
        Message = "Failed to evaluate conditional for {TypeName}. Treating as not registered.")]
    public static partial void ConditionFailed(ILogger logger, Exception exception, string typeName);

    [LoggerMessage(EventId = 103, Level = LogLevel.Warning,
        Message = "Decorator '{DecoratorType}' does not implement decorated service type '{ServiceType}'. Skipping.")]
    public static partial void InvalidDecorator(ILogger logger, string decoratorType, string serviceType);

    [LoggerMessage(EventId = 104, Level = LogLevel.Debug,
        Message = "No open generic service type found for '{ImplementationType}'. Skipping.")]
    public static partial void NoOpenGenericServiceType(ILogger logger, string implementationType);

    [LoggerMessage(EventId = 105, Level = LogLevel.Warning,
        Message = "'{ImplementationType}' is a generic type definition marked with [ServiceRegistration]. Skipping; use [OpenGenericRegistration] to register it as an open generic.")]
    public static partial void GenericDefinitionSkipped(ILogger logger, string implementationType);

    [LoggerMessage(EventId = 106, Level = LogLevel.Warning,
        Message = "'{ImplementationType}' carries both the plain and the generic form of [{Attribute}]. Skipping; keep one.")]
    public static partial void AmbiguousAttribute(ILogger logger, string implementationType, string attribute);

    [LoggerMessage(EventId = 107, Level = LogLevel.Warning,
        Message = "'{ImplementationType}' does not implement its explicit service type '{ServiceType}'. Skipping.")]
    public static partial void InvalidServiceType(ILogger logger, string implementationType, string serviceType);

    // ── 2xx assembly scan ──

    [LoggerMessage(EventId = 200, Level = LogLevel.Debug, Message = "Using cached scan of {AssemblyName} ({Count} candidate types)")]
    public static partial void ScanCacheHit(ILogger logger, string assemblyName, int count);

    [LoggerMessage(EventId = 201, Level = LogLevel.Debug, Message = "Scanned {AssemblyName} in {Duration:F1}ms, found {Count} candidate types")]
    public static partial void Scanned(ILogger logger, string assemblyName, double duration, int count);

    [LoggerMessage(EventId = 202, Level = LogLevel.Warning,
        Message = "Assembly '{AssemblyName}' has type loading issues. Some types may be skipped.")]
    public static partial void TypeLoadIssues(ILogger logger, string? assemblyName);

    [LoggerMessage(EventId = 203, Level = LogLevel.Debug,
        Message = "Read {AssemblyName} from its generated manifest in {Duration:F1}ms, found {Count} candidate types")]
    public static partial void ScannedFromManifest(ILogger logger, string assemblyName, double duration, int count);

    [LoggerMessage(EventId = 204, Level = LogLevel.Warning,
        Message = "The generated manifest of {AssemblyName} could not be read. Scanning the assembly by reflection.")]
    public static partial void ManifestFailed(ILogger logger, Exception exception, string assemblyName);

    // ── 3xx registration and decorators ──

    [LoggerMessage(EventId = 300, Level = LogLevel.Debug, Message = "Registered: {ServiceType} -> {ImplementationType} ({Lifetime}, Order: {Order})")]
    public static partial void Registered(ILogger logger, string serviceType, string implementationType, ServiceLifetime lifetime, int order);

    [LoggerMessage(EventId = 301, Level = LogLevel.Debug, Message = "TryAdd skipped duplicate: {ServiceType}")]
    public static partial void DuplicateSkipped(ILogger logger, string serviceType);

    [LoggerMessage(EventId = 302, Level = LogLevel.Warning,
        Message = "Cannot apply decorator '{DecoratorType}': no existing registration for '{ServiceType}'.")]
    public static partial void DecoratorTargetMissing(ILogger logger, string decoratorType, string serviceType);

    [LoggerMessage(EventId = 303, Level = LogLevel.Debug, Message = "Decorated: {ServiceType} with {DecoratorType}")]
    public static partial void Decorated(ILogger logger, string serviceType, string decoratorType);

    // ── 4xx plugins (discovery pipeline) ──

    [LoggerMessage(EventId = 400, Level = LogLevel.Information,
        Message = "Starting plugin-based service discovery with {PluginCount} plugins across {AssemblyCount} assemblies...")]
    public static partial void PluginDiscoveryStarting(ILogger logger, int pluginCount, int assemblyCount);

    [LoggerMessage(EventId = 401, Level = LogLevel.Information, Message = "Executing plugin: {PluginName} (Priority: {Priority})")]
    public static partial void ExecutingPlugin(ILogger logger, string pluginName, int priority);

    [LoggerMessage(EventId = 402, Level = LogLevel.Information, Message = "  Plugin {PluginName} discovered {Count} services in {AssemblyName}")]
    public static partial void PluginDiscoveredInAssembly(ILogger logger, string pluginName, int count, string? assemblyName);

    [LoggerMessage(EventId = 403, Level = LogLevel.Error, Message = "Plugin {PluginName} encountered an error during discovery")]
    public static partial void PluginFailed(ILogger logger, Exception exception, string pluginName);

    [LoggerMessage(EventId = 404, Level = LogLevel.Error, Message = "Plugin {PluginName} validation error: {Error}")]
    public static partial void PluginValidationError(ILogger logger, string pluginName, string error);

    [LoggerMessage(EventId = 405, Level = LogLevel.Warning, Message = "Plugin {PluginName} validation warning: {Warning}")]
    public static partial void PluginValidationWarning(ILogger logger, string pluginName, string warning);

    [LoggerMessage(EventId = 406, Level = LogLevel.Information, Message = "Plugin {PluginName}: {Info}")]
    public static partial void PluginValidationInfo(ILogger logger, string pluginName, string info);

    // ── 5xx scope validation ──

    [LoggerMessage(EventId = 500, Level = LogLevel.Warning, Message = "Scope Warning: {Message}")]
    public static partial void ScopeWarning(ILogger logger, string message);

    [LoggerMessage(EventId = 501, Level = LogLevel.Error, Message = "Scope Violation: {Message}")]
    public static partial void ScopeViolation(ILogger logger, string message);

    // ── 6xx plugin coordinator and optimized discovery service ──

    [LoggerMessage(EventId = 600, Level = LogLevel.Information,
        Message = "Starting plugin coordination with {PluginCount} plugins across {AssemblyCount} assemblies...")]
    public static partial void CoordinationStarting(ILogger logger, int pluginCount, int assemblyCount);

    [LoggerMessage(EventId = 601, Level = LogLevel.Debug, Message = "Plugin {PluginName} has no relevant assemblies to process")]
    public static partial void PluginHasNoAssemblies(ILogger logger, string pluginName);

    [LoggerMessage(EventId = 602, Level = LogLevel.Error, Message = "Plugin {PluginName} threw exception during execution")]
    public static partial void PluginThrew(ILogger logger, Exception exception, string pluginName);

    [LoggerMessage(EventId = 603, Level = LogLevel.Information, Message = "Plugin {PluginName} discovered {Count} services successfully")]
    public static partial void PluginSucceeded(ILogger logger, string pluginName, int count);

    [LoggerMessage(EventId = 604, Level = LogLevel.Warning, Message = "Plugin {PluginName} validation failed: {Errors}")]
    public static partial void PluginInvalid(ILogger logger, string pluginName, string errors);

    [LoggerMessage(EventId = 605, Level = LogLevel.Information,
        Message = "Plugin coordination completed in {ElapsedMs:F1}ms. Total services discovered: {Count}")]
    public static partial void CoordinationCompleted(ILogger logger, double elapsedMs, int count);

    [LoggerMessage(EventId = 606, Level = LogLevel.Information,
        Message = "Optimized discovery completed in {ElapsedMs:F1}ms. Found {TotalCount} services ({CachedCount} assemblies from cache, {FreshCount} scanned)")]
    public static partial void OptimizedDiscoveryCompleted(ILogger logger, double elapsedMs, int totalCount, int cachedCount, int freshCount);

    [LoggerMessage(EventId = 607, Level = LogLevel.Error, Message = "Optimized discovery failed after {ElapsedMs:F1}ms")]
    public static partial void OptimizedDiscoveryFailed(ILogger logger, Exception exception, double elapsedMs);
}

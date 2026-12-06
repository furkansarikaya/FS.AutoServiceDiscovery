using System.Reflection;
using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Architecture.Conventions;
using FS.AutoServiceDiscovery.Extensions.Attributes;
using FS.AutoServiceDiscovery.Extensions.Caching;
using FS.AutoServiceDiscovery.Extensions.Configuration;
using FS.AutoServiceDiscovery.Extensions.Diagnostics;
using FS.AutoServiceDiscovery.Extensions.Reporting;
using FS.AutoServiceDiscovery.Extensions.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FS.AutoServiceDiscovery.Extensions.Discovery;

/// <summary>What one discovery run works on, besides the options.</summary>
internal sealed class DiscoveryRequest
{
    public required AutoServiceOptions Options { get; init; }

    public required IReadOnlyList<Assembly> Assemblies { get; init; }

    /// <summary>Run after attribute discovery, in <see cref="IServiceDiscoveryPlugin.Priority"/> order.</summary>
    public IReadOnlyList<IServiceDiscoveryPlugin> Plugins { get; init; } = [];

    /// <summary>Consulted after an explicit service type and before the built-in conventions.</summary>
    public INamingConventionResolver? NamingConventions { get; init; }

    /// <summary>Scan cache used when performance optimizations are on and no custom cache is set.</summary>
    public IAssemblyScanCache DefaultCache { get; init; } = DiscoveryEngine.DefaultCache;
}

/// <summary>Output of the discovery stages that do not touch a service collection.</summary>
internal sealed class DiscoveryResult(AssemblyScan[] scans, List<DiscoveredService> services, List<DiscoveredDecorator> decorators)
{
    public AssemblyScan[] Scans { get; } = scans;

    public List<DiscoveredService> Services { get; } = services;

    public List<DiscoveredDecorator> Decorators { get; } = decorators;
}

/// <summary>
/// The one discovery pipeline behind every public entry point:
/// assemblies → candidate types (scan cache) → per-type metadata (cached per type) → filters (type filters, profile,
/// test environment, conditions) → service-type resolution → plugins → registration (keyed, TryAdd) → decorators →
/// scope validation.
/// </summary>
internal static class DiscoveryEngine
{
    internal const string LoggerCategory = "FS.AutoServiceDiscovery";
    internal const string PluginLoggerCategory = "FS.AutoServiceDiscovery.Plugins";

    /// <summary>Process-wide scan cache used when no other cache is configured.</summary>
    internal static readonly MemoryAssemblyScanCache DefaultCache = new();

    /// <summary>Runs the whole pipeline against <paramref name="services"/>.</summary>
    public static IServiceCollection Register(IServiceCollection services, DiscoveryRequest request)
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = request.Options;
        var logger = CreateLogger(services, options, LoggerCategory);
        var run = DiscoveryRun.Start(AutoServiceDiscoveryInstrumentation.Register, options, request.Assemblies.Count, logger);

        try
        {
            if (options.SkipDiscovery)
            {
                Log.DiscoverySkipped(logger);
                run.Complete(AutoServiceDiscoveryInstrumentation.Skipped);
                return services;
            }

            var discovery = Discover(request, run);

            var serviceList = discovery.Services;
            var decoratorList = discovery.Decorators;
            if (request.Plugins.Count > 0)
            {
                var pluginLogger = CreateLogger(services, options, PluginLoggerCategory);
                RunPlugins(request, discovery, run, pluginLogger, out var pluginServices, out var pluginDecorators);
                serviceList = [.. serviceList, .. pluginServices];
                decoratorList = [.. decoratorList, .. pluginDecorators];
            }

            run.Discovered = serviceList.Count + decoratorList.Count;
            foreach (var service in serviceList.OrderBy(s => s.Order))
                run.Registered += ServiceRegistrar.Register(services, service, run);

            foreach (var decorator in decoratorList.OrderBy(d => d.Order))
            {
                if (ServiceRegistrar.Decorate(services, decorator, run))
                    run.DecoratorsApplied++;
            }

            if (options.EnableScopeValidation)
                ValidateScopes(services, options, run);

            var elapsed = run.Complete(AutoServiceDiscoveryInstrumentation.Success);
            Log.DiscoveryCompleted(logger, elapsed.TotalMilliseconds, run.Registered, request.Assemblies.Count);

            return services;
        }
        catch (Exception ex)
        {
            run.Complete(AutoServiceDiscoveryInstrumentation.Error, ex);
            throw;
        }
    }

    /// <summary>
    /// Scan, filter and resolve: everything up to (not including) plugins and registration. Counts skipped classes on
    /// <paramref name="run"/>; the caller completes the run.
    /// </summary>
    public static DiscoveryResult Discover(DiscoveryRequest request, DiscoveryRun run)
    {
        var options = request.Options;
        if (options.MaxDegreeOfParallelism is < 1)
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxDegreeOfParallelism,
                $"{nameof(AutoServiceOptions.MaxDegreeOfParallelism)} must be at least 1.");

        if (options.SkipDiscovery)
            return new DiscoveryResult([], [], []);

        var cache = options.EnablePerformanceOptimizations ? options.CustomCache ?? request.DefaultCache : null;
        var scans = AssemblyScanner.Scan(request.Assemblies, cache, options.EnableParallelProcessing,
            options.MaxDegreeOfParallelism, run);

        var services = new List<DiscoveredService>();
        var decorators = new List<DiscoveredDecorator>();
        var filter = new CandidateFilter(options, run);

        foreach (var scan in scans)
        {
            foreach (var type in scan.Candidates)
            {
                var metadata = TypeMetadata.For(type);
                if (metadata.Kind is null || !filter.Accepts(metadata))
                    continue;

                switch (metadata.Kind)
                {
                    case CandidateKind.Decorator:
                        AddDecorator(metadata, decorators, run);
                        break;
                    case CandidateKind.OpenGeneric:
                        AddOpenGeneric(metadata, request, services, run);
                        break;
                    default:
                        AddService(metadata, request, services, run);
                        break;
                }
            }
        }

        return new DiscoveryResult(scans, services, decorators);
    }

    private static void AddDecorator(TypeMetadata metadata, List<DiscoveredDecorator> decorators, DiscoveryRun run)
    {
        var attribute = metadata.Decorator!;
        if (metadata.IsAmbiguous)
        {
            Log.AmbiguousAttribute(run.Logger, metadata.Type.Name, nameof(DecoratorServiceAttribute));
            run.Skip(DiscoverySkipReason.AmbiguousAttribute);
            return;
        }

        if (!attribute.DecoratedServiceType.IsAssignableFrom(metadata.Type))
        {
            Log.InvalidDecorator(run.Logger, metadata.Type.Name, attribute.DecoratedServiceType.Name);
            run.Skip(DiscoverySkipReason.InvalidDecorator);
            return;
        }

        decorators.Add(new DiscoveredDecorator(metadata.Type, attribute.DecoratedServiceType, attribute.Order, attribute.Profile));
    }

    private static void AddOpenGeneric(TypeMetadata metadata, DiscoveryRequest request, List<DiscoveredService> services, DiscoveryRun run)
    {
        var attribute = metadata.OpenGeneric!;
        var serviceType = ServiceTypeResolver.ResolveOpenGeneric(metadata, attribute.ServiceType, request.NamingConventions);
        if (serviceType is null)
        {
            Log.NoOpenGenericServiceType(run.Logger, metadata.Type.Name);
            run.Skip(DiscoverySkipReason.NoServiceType);
            return;
        }

        services.Add(new DiscoveredService(metadata.Type, [serviceType], attribute.Lifetime ?? request.Options.DefaultLifetime, attribute.Order, ServiceKey: null,
            attribute.UseTryAdd || request.Options.UseTryAddByDefault, attribute.Profile, IgnoreInTests: false, metadata.Conditions));
    }

    private static void AddService(TypeMetadata metadata, DiscoveryRequest request, List<DiscoveredService> services, DiscoveryRun run)
    {
        var attribute = metadata.Registration!;
        if (metadata.Type.IsGenericTypeDefinition)
        {
            Log.GenericDefinitionSkipped(run.Logger, metadata.Type.Name);
            run.Skip(DiscoverySkipReason.GenericDefinition);
            return;
        }

        if (metadata.IsAmbiguous)
        {
            Log.AmbiguousAttribute(run.Logger, metadata.Type.Name, nameof(ServiceRegistrationAttribute));
            run.Skip(DiscoverySkipReason.AmbiguousAttribute);
            return;
        }

        IReadOnlyList<Type> serviceTypes = attribute.ServiceTypes is { Length: > 0 } explicitTypes
            ? explicitTypes
            : [ServiceTypeResolver.ResolveService(metadata, attribute.ServiceType, request.NamingConventions)];

        // An explicit service type the class does not implement can never be resolved: the container rejects the
        // descriptor when it is built. Skip the class here, as for a decorator, where it can be reported.
        if (attribute.ServiceType is not null || attribute.ServiceTypes is { Length: > 0 })
        {
            foreach (var serviceType in serviceTypes)
            {
                if (serviceType.IsAssignableFrom(metadata.Type))
                    continue;

                Log.InvalidServiceType(run.Logger, metadata.Type.Name, serviceType.Name);
                run.Skip(DiscoverySkipReason.InvalidServiceType);
                return;
            }
        }

        services.Add(new DiscoveredService(metadata.Type, serviceTypes, attribute.Lifetime ?? request.Options.DefaultLifetime, attribute.Order, attribute.ServiceKey,
            attribute.UseTryAdd || request.Options.UseTryAddByDefault, attribute.Profile, attribute.IgnoreInTests, metadata.Conditions));
    }

    private static void RunPlugins(DiscoveryRequest request, DiscoveryResult discovery, DiscoveryRun run, ILogger logger,
        out List<DiscoveredService> pluginServices, out List<DiscoveredDecorator> pluginDecorators)
    {
        var options = request.Options;
        var allServices = discovery.Services.SelectMany(s => s.ToInfos())
            .Concat(discovery.Decorators.Select(d => d.ToInfo()))
            .ToList();
        pluginServices = [];
        pluginDecorators = [];

        Log.PluginDiscoveryStarting(logger, request.Plugins.Count, request.Assemblies.Count);

        foreach (var plugin in request.Plugins.OrderBy(p => p.Priority).ThenBy(p => p.Name, StringComparer.Ordinal))
        {
            Log.ExecutingPlugin(logger, plugin.Name, plugin.Priority);

            var discovered = new List<ServiceRegistrationInfo>();
            var telemetry = PluginExecutionTelemetry.Start(run.Instruments, run.TimeProvider, plugin.Name, run.SpanContext);
            PluginValidationResult validation;
            try
            {
                foreach (var assembly in request.Assemblies)
                {
                    if (!plugin.CanProcessAssembly(assembly))
                        continue;

                    var found = plugin.DiscoverServices(assembly, options).ToList();
                    discovered.AddRange(found);
                    if (found.Count > 0)
                        Log.PluginDiscoveredInAssembly(logger, plugin.Name, found.Count, assembly.GetName().Name);
                }

                validation = plugin.ValidateDiscoveredServices(discovered, allServices, options);
            }
            catch (Exception ex)
            {
                telemetry.End(AutoServiceDiscoveryInstrumentation.Error, discovered.Count, ex);
                Log.PluginFailed(logger, ex, plugin.Name);
                throw new InvalidOperationException($"Plugin '{plugin.Name}' encountered an error during discovery: {ex.Message}", ex);
            }

            telemetry.End(validation.IsValid ? AutoServiceDiscoveryInstrumentation.Success : AutoServiceDiscoveryInstrumentation.Invalid,
                discovered.Count);
            LogValidation(logger, plugin.Name, validation);
            if (!validation.IsValid)
                throw new InvalidOperationException($"Plugin '{plugin.Name}' validation failed: {string.Join("; ", validation.Errors)}");

            allServices.AddRange(discovered);
            foreach (var info in discovered)
            {
                if (info.IsDecorator)
                    pluginDecorators.Add(new DiscoveredDecorator(info.ImplementationType, info.DecoratedServiceType ?? info.ServiceType, info.Order, info.Profile));
                else
                    pluginServices.Add(new DiscoveredService(info.ImplementationType, [info.ServiceType], info.Lifetime, info.Order,
                        info.ServiceKey, info.UseTryAdd || options.UseTryAddByDefault, info.Profile, info.IgnoreInTests, info.ConditionalAttributes));
            }
        }
    }

    private static void LogValidation(ILogger logger, string pluginName, PluginValidationResult result)
    {
        foreach (var error in result.Errors)
            Log.PluginValidationError(logger, pluginName, error);
        foreach (var warning in result.Warnings)
            Log.PluginValidationWarning(logger, pluginName, warning);
        foreach (var info in result.Information)
            Log.PluginValidationInfo(logger, pluginName, info);
    }

    private static void ValidateScopes(IServiceCollection services, AutoServiceOptions options, DiscoveryRun run)
    {
        var logger = run.Logger;
        var start = run.TimeProvider.GetTimestamp();
        var result = ScopeValidator.ValidateScopes(services);

        var instruments = run.Instruments;
        if (instruments.ScopeValidationDuration.Enabled)
            instruments.ScopeValidationDuration.Record(run.TimeProvider.GetElapsedTime(start).TotalSeconds);
        if (result.Violations.Count > 0)
            instruments.ScopeViolations.Add(result.Violations.Count);
        if (result.Warnings.Count > 0)
            instruments.ScopeWarnings.Add(result.Warnings.Count);

        foreach (var warning in result.Warnings)
            Log.ScopeWarning(logger, warning.Message);
        foreach (var violation in result.Violations)
            Log.ScopeViolation(logger, violation.Message);

        if (!result.IsValid && options.ThrowOnScopeViolation)
        {
            var messages = string.Join(Environment.NewLine, result.Violations.Select(v => v.Message));
            throw new InvalidOperationException(
                $"Scope validation failed with {result.Violations.Count} violation(s):{Environment.NewLine}{messages}");
        }
    }

    /// <summary>
    /// The logger discovery writes to: none when logging is disabled, otherwise one from the
    /// <see cref="ILoggerFactory"/> instance registered in <paramref name="services"/>.
    /// </summary>
    internal static ILogger CreateLogger(IServiceCollection services, AutoServiceOptions options, string category)
    {
        if (!options.EnableLogging)
            return NullLogger.Instance;

        // 1. The factory given in the options. 2. An ILoggerFactory instance already in the collection (a factory
        // registered by type is not built: that would need a service provider during registration). 3. Nothing.
        var factory = options.LoggerFactory
                      ?? services.LastOrDefault(d => d.ServiceType == typeof(ILoggerFactory) && !d.IsKeyedService)
                          ?.ImplementationInstance as ILoggerFactory;
        return factory?.CreateLogger(category) ?? NullLogger.Instance;
    }

    /// <summary>The option-dependent filters, applied after the scan cache.</summary>
    private sealed class CandidateFilter(AutoServiceOptions options, DiscoveryRun run)
    {
        private IConditionalContext? _conditionalContext;

        public bool Accepts(TypeMetadata metadata)
        {
            var type = metadata.Type;
            if (options.TypeExcludeFilters.Count > 0 && options.TypeExcludeFilters.Any(f => f(type)))
                return Reject(DiscoverySkipReason.TypeExcluded);

            if (options.TypeIncludeFilters.Count > 0 && !options.TypeIncludeFilters.Any(f => f(type)))
                return Reject(DiscoverySkipReason.TypeNotIncluded);

            if (!ProfileMatches(metadata.Profile, options.Profile))
                return Reject(DiscoverySkipReason.ProfileMismatch);

            if (options.IsTestEnvironment && metadata.Registration is { IgnoreInTests: true })
                return Reject(DiscoverySkipReason.TestExcluded);

            return metadata.Conditions.Length == 0 || ConditionsHold(metadata) || Reject(DiscoverySkipReason.ConditionFailed);
        }

        private bool ConditionsHold(TypeMetadata metadata)
        {
            _conditionalContext ??= CreateConditionalContext(options);
            foreach (var condition in metadata.Conditions)
            {
                try
                {
                    if (!condition.EvaluateCondition(_conditionalContext))
                        return false;
                }
                catch (Exception ex)
                {
                    Log.ConditionFailed(run.Logger, ex, metadata.Type.Name);
                    return false;
                }
            }

            return true;
        }

        private static bool ProfileMatches(string? profile, string? activeProfile) =>
            string.IsNullOrEmpty(activeProfile) || string.IsNullOrEmpty(profile) ||
            string.Equals(profile, activeProfile, StringComparison.OrdinalIgnoreCase);

        private bool Reject(DiscoverySkipReason reason)
        {
            run.Skip(reason);
            return false;
        }

        private static ConditionalContext CreateConditionalContext(AutoServiceOptions options)
        {
            var environmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                                  ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
                                  ?? (options.IsTestEnvironment ? "Testing" : "Production");
            var context = new ConditionalContext(options.Configuration, environmentName);
            foreach (var (name, condition) in options.CustomConditions)
                context.RegisterCustomCondition(name, () => condition(context));
            return context;
        }
    }
}

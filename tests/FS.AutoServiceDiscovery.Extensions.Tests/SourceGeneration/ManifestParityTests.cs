using FS.AutoServiceDiscovery.Extensions.Architecture;
using FS.AutoServiceDiscovery.Extensions.Architecture.Conventions;
using FS.AutoServiceDiscovery.Extensions.Discovery;
using FS.AutoServiceDiscovery.Extensions.Reporting;
using FS.AutoServiceDiscovery.Extensions.Tests.Plugins;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Tests.SourceGeneration;

/// <summary>
/// Every fixture assembly carries a generated manifest. Each scenario runs the whole pipeline twice, once from the
/// manifests and once with a forced reflection scan, and requires the same service collection (service type,
/// implementation, lifetime, key, order), the same report, the same plugin input and the same log messages.
/// </summary>
public sealed class ManifestParityTests
{
    private static readonly Assembly[] AllFixtures =
    [
        Fixture.Basic, Fixture.Generics, Fixture.Decorators, Fixture.Conditional, Fixture.Scopes, Fixture.GenericAttributes,
        Fixture.Verification
    ];

    private sealed record Scenario(Assembly[] Assemblies, Action<AutoServiceOptions>? Configure = null, bool WithPlugin = false,
        bool WithConvention = false);

    private static readonly Dictionary<string, Scenario> Scenarios = BuildScenarios();

    private static Dictionary<string, Scenario> BuildScenarios()
    {
        var scenarios = new Dictionary<string, Scenario>(StringComparer.Ordinal);
        foreach (var assembly in AllFixtures)
        {
            var name = assembly.GetName().Name!.Split('.').Last();
            scenarios[name] = new Scenario([assembly]);
            scenarios[name + "/production"] = new Scenario([assembly], o => o.Profile = "Production");
            scenarios[name + "/development"] = new Scenario([assembly], o => o.Profile = "Development");
            scenarios[name + "/blue"] = new Scenario([assembly], o => o.Profile = "Blue");
            scenarios[name + "/tests"] = new Scenario([assembly], o => o.IsTestEnvironment = true);
            scenarios[name + "/tryadd+singleton"] = new Scenario([assembly], o =>
            {
                o.UseTryAddByDefault = true;
                o.DefaultLifetime = ServiceLifetime.Singleton;
            });
            scenarios[name + "/scopes"] = new Scenario([assembly], o => o.EnableScopeValidation = true);
            scenarios[name + "/filters"] = new Scenario([assembly], o =>
            {
                o.TypeExcludeFilters.Add(t => t.Name.Contains("Decorator", StringComparison.Ordinal));
                o.TypeIncludeFilters.Add(t => t.Name.Length % 3 != 0);
            });
            scenarios[name + "/plugin+convention"] = new Scenario([assembly], WithPlugin: true, WithConvention: true);
        }

        scenarios["Conditional/redis"] = new Scenario([Fixture.Conditional], o => o.Configuration = TestConfiguration.From(
            ("Cache:Provider", "Redis"), ("Features:Premium", "true"), ("Billing:Enabled", "true")));
        scenarios["Conditional/memory+tenants"] = new Scenario([Fixture.Conditional], o =>
        {
            o.Configuration = TestConfiguration.From(("Cache:Provider", "Memory"), ("Tenants:Enabled", "true"));
            o.CustomConditions["tenant-ready"] = _ => true;
        });
        scenarios["All/sequential"] = new Scenario(AllFixtures, o => o.EnableParallelProcessing = false);
        scenarios["All/parallel+scopes"] = new Scenario(AllFixtures, o =>
        {
            o.EnableScopeValidation = true;
            o.MaxDegreeOfParallelism = 4;
        }, WithPlugin: true, WithConvention: true);
        return scenarios;
    }

    public static TheoryData<string> ScenarioNames => new(Scenarios.Keys.Order(StringComparer.Ordinal));

    [Theory]
    [MemberData(nameof(ScenarioNames))]
    public void Manifest_and_reflection_scans_discover_the_same(string scenario)
    {
        var generated = Run(Scenarios[scenario], useManifests: true);
        var reflected = Run(Scenarios[scenario], useManifests: false);

        Assert.All(generated.Report.Assemblies, a => Assert.Equal(ScanCacheResult.Generated, a.CacheResult));
        Assert.All(reflected.Report.Assemblies, a => Assert.Equal(ScanCacheResult.Disabled, a.CacheResult));
        Assert.Equal(reflected.Report.Assemblies.Select(a => a.Assembly), generated.Report.Assemblies.Select(a => a.Assembly));

        Assert.Equal(reflected.Descriptors, generated.Descriptors);
        Assert.Equal(reflected.Report.Operation, generated.Report.Operation);
        Assert.Equal(reflected.Report.Services, generated.Report.Services);
        Assert.Equal(reflected.Report.DuplicatesPrevented, generated.Report.DuplicatesPrevented);
        Assert.Equal(reflected.Report.Skipped, generated.Report.Skipped);
        Assert.Equal(reflected.Report.Decorators, generated.Report.Decorators);
        Assert.Equal(Describe(reflected.Report.ScopeValidation), Describe(generated.Report.ScopeValidation));
        Assert.Equal(reflected.PluginInput, generated.PluginInput);
        Assert.Equal(reflected.Logs, generated.Logs);
    }

    [Fact]
    public void Every_fixture_type_with_a_discovery_attribute_is_in_its_manifest()
    {
        foreach (var assembly in AllFixtures)
        {
            Assert.True(FS.AutoServiceDiscovery.Extensions.SourceGeneration.GeneratedManifestRegistry.TryGetCandidates(assembly, out var fromManifest, out var failure));
            Assert.Null(failure);
            var byReflection = assembly.GetTypes().Where(t => TypeMetadata.IsCandidate(t) && TypeMetadata.For(t).Kind is not null);
            Assert.Equal(byReflection, fromManifest.Select(m => m.Type));
        }
    }

    private sealed record Outcome(List<string> Descriptors, DiscoveryReport Report, List<string> PluginInput, List<string> Logs);

    private static Outcome Run(Scenario scenario, bool useManifests)
    {
        DiscoveryReport? report = null;
        var logs = new CapturingLoggerFactory();
        var options = new AutoServiceOptions
        {
            EnablePerformanceOptimizations = false,
            UseGeneratedManifests = useManifests,
            LoggerFactory = logs,
            OnDiscoveryCompleted = r => report = r
        };
        scenario.Configure?.Invoke(options);

        var pluginInput = new List<string>();
        var plugin = new TestPlugin("parity")
        {
            Discover = (assembly, _) => assembly == Fixture.Basic
                ? [new ServiceRegistrationInfo { ServiceType = typeof(IDisposable), ImplementationType = typeof(MemoryStream), Lifetime = ServiceLifetime.Transient }]
                : [],
            Validate = (_, all) =>
            {
                pluginInput.AddRange(all.Select(Describe));
                return PluginValidationResult.Success();
            }
        };

        var services = new ServiceCollection();
        DiscoveryEngine.Register(services, new DiscoveryRequest
        {
            Options = options,
            Assemblies = scenario.Assemblies,
            Plugins = scenario.WithPlugin ? [plugin] : [],
            NamingConventions = scenario.WithConvention ? new NamingConventionResolver([new LastInterfaceConvention()]) : null
        });

        // Scan lines name the source (event 201 reflection, 203 manifest) and durations differ; everything else must match.
        var messages = logs.Entries.Where(e => e.EventId is not (101 or 201 or 203)).Select(e => $"{e.Level}|{e.EventId}|{e.Message}").ToList();
        return new Outcome(services.Select(Describe).ToList(), report!, pluginInput, messages);
    }

    private static string Describe(ServiceDescriptor d) =>
        $"{d.ServiceType}|{d.Lifetime}|{(d.IsKeyedService ? d.ServiceKey : "-")}|{d.ConstructedType()}|" +
        $"{((d.IsKeyedService ? d.KeyedImplementationFactory is null : d.ImplementationFactory is null) ? "type" : "factory")}|" +
        $"{(d.IsKeyedService ? d.KeyedImplementationInstance : d.ImplementationInstance)?.GetType()}";

    private static string Describe(ServiceRegistrationInfo info) =>
        $"{info.ServiceType}|{info.ImplementationType}|{info.Lifetime}|{info.Order}|{info.Profile}|{info.IgnoreInTests}|{info.ServiceKey}|" +
        $"{info.UseTryAdd}|{info.IsDecorator}|{info.DecoratedServiceType}|" +
        string.Join(",", info.ConditionalAttributes.Select(c => c.GetType().Name + ":" + c.ConfigurationKey + "=" + c.ExpectedValue + ":" + c.ConditionType));

    private static string Describe(Extensions.Validation.ScopeValidationResult? result) => result is null
        ? "none"
        : string.Join("\n", result.Violations.Select(v => v.Message).Concat(result.Warnings.Select(w => w.Message)));

    /// <summary>Order-sensitive on purpose: picks the last user interface, so the interface order must match too.</summary>
    private sealed class LastInterfaceConvention : INamingConvention
    {
        public string Name => "last-interface";

        public int Priority => 1;

        public Type? ResolveServiceType(Type implementationType, IEnumerable<Type> availableInterfaces) =>
            availableInterfaces.Where(i => !i.IsGenericType).LastOrDefault();

        public bool CanApplyTo(Type implementationType) => implementationType.Name.Length % 2 == 0;
    }
}

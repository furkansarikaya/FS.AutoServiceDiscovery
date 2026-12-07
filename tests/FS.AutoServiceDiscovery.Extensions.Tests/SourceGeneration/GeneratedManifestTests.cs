using System.Reflection.Emit;
using System.Runtime.Loader;
using FS.AutoServiceDiscovery.Extensions.Discovery;
using FS.AutoServiceDiscovery.Extensions.Reporting;
using FS.AutoServiceDiscovery.Extensions.SourceGeneration;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Tests.SourceGeneration;

public sealed class GeneratedManifestTests
{
    [Fact]
    public void A_manifest_replaces_the_reflection_scan_and_runs_the_module_initializer_of_an_assembly_that_ran_no_code()
    {
        // A fresh copy of the fixture: no code of it has run (so its module initializer has not registered the
        // manifest yet) and none of its types has been looked at by reflection.
        var context = new AssemblyLoadContext("manifest-" + Guid.NewGuid(), isCollectible: true);
        try
        {
            var copy = context.LoadFromAssemblyPath(Fixture.Basic.Location);
            var logs = new CapturingLoggerFactory();
            DiscoveryReport? report = null;

            var services = new ServiceCollection().AddAutoServices(o =>
            {
                o.LoggerFactory = logs;
                o.OnDiscoveryCompleted = r => report = r;
            }, copy);

            Assert.Equal(ScanCacheResult.Generated, Assert.Single(report!.Assemblies).CacheResult);
            Assert.Contains(logs.Entries, e => e.EventId == 203 && e.Message.StartsWith("Read FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic from its generated manifest", StringComparison.Ordinal));
            Assert.DoesNotContain(logs.Entries, e => e.EventId == 201);
            Assert.Contains(services, d => d.ServiceType.FullName == typeof(ISingletonClock).FullName && d.ServiceType != typeof(ISingletonClock));

            // Only the private nested class, which generated code cannot name, had its attributes read by reflection.
            var reflected = copy.GetTypes().Where(TypeMetadata.IsCached).Select(t => t.FullName);
            Assert.Equal(["FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Unification.NestedHost+PrivateWorker"], reflected);

            var reflectionScan = new ServiceCollection().AddAutoServices(Discover.ReflectionScan(o => o.EnablePerformanceOptimizations = false), copy);
            Assert.Equal(services.Count, reflectionScan.Count);
            Assert.Contains(copy.GetTypes(), t => t.Name == "SingletonClock" && TypeMetadata.IsCached(t));
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void A_manifest_that_cannot_be_read_falls_back_to_the_reflection_scan_with_a_warning()
    {
        var assembly = NewDynamicAssembly();
        GeneratedManifestRegistry.Register(assembly, new Manifest(() => throw new TypeLoadException("broken")));
        var logs = new CapturingLoggerFactory();
        DiscoveryReport? report = null;

        new ServiceCollection().AddAutoServices(o =>
        {
            o.LoggerFactory = logs;
            o.EnablePerformanceOptimizations = false;
            o.OnDiscoveryCompleted = r => report = r;
        }, assembly);

        Assert.Equal(ScanCacheResult.Disabled, Assert.Single(report!.Assemblies).CacheResult);
        var warning = Assert.Single(logs.Entries, e => e.EventId == 204);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.IsType<TypeLoadException>(warning.Exception);
        Assert.Contains(assembly.GetName().Name!, warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Manifest_entries_go_through_the_same_candidate_rules_and_are_read_once()
    {
        var assembly = NewDynamicAssembly();
        var reads = 0;
        GeneratedManifestRegistry.Register(assembly, new Manifest(() =>
        {
            reads++;
            return
            [
                new GeneratedServiceType(typeof(ISingletonClock), [new ServiceRegistrationAttribute(ServiceLifetime.Singleton)]),
                new GeneratedServiceType(typeof(AbstractBase), [new ServiceRegistrationAttribute(ServiceLifetime.Singleton)]),
                new GeneratedServiceType(typeof(OnlyConditional), [new ConditionalServiceAttribute("a", "b")]),
                new GeneratedServiceType(typeof(OpenGenericOnClosed), [new OpenGenericRegistrationAttribute(ServiceLifetime.Scoped)]),
                new GeneratedServiceType(typeof(PlainHelper), null),
                new GeneratedServiceType(typeof(TransientIdGenerator), null),
                new GeneratedServiceType(typeof(SingletonClock), [new ServiceRegistrationAttribute(ServiceLifetime.Scoped) { Order = -1 }])
            ];
        }));

        var first = new ServiceCollection().AddAutoServices(o => o.EnablePerformanceOptimizations = false, assembly);
        var second = new ServiceCollection().AddAutoServices(o => o.EnablePerformanceOptimizations = false, assembly);

        Assert.Equal(1, reads);
        // The manifest's attributes win: SingletonClock is Scoped here, Singleton in its source.
        Assert.Equal([(typeof(ISingletonClock), ServiceLifetime.Scoped), (typeof(ITransientIdGenerator), ServiceLifetime.Transient)],
            first.Select(d => (d.ServiceType, d.Lifetime)));
        Assert.Equal(first.Select(d => d.ServiceType), second.Select(d => d.ServiceType));
    }

    [Fact]
    public void Registry_and_entries_reject_null()
    {
        Assert.Throws<ArgumentNullException>(() => GeneratedManifestRegistry.Register(null!, new Manifest(() => [])));
        Assert.Throws<ArgumentNullException>(() => GeneratedManifestRegistry.Register(typeof(GeneratedManifestTests).Assembly, null!));
        Assert.Throws<ArgumentNullException>(() => new GeneratedServiceType(null!, null));
        Assert.Null(new GeneratedServiceType(typeof(PlainHelper), null).Attributes);
    }

    [Fact]
    public void Assemblies_without_a_manifest_are_scanned_by_reflection()
    {
        Assert.False(GeneratedManifestRegistry.TryGetCandidates(typeof(GeneratedManifestTests).Assembly, out var candidates, out var failure));
        Assert.Empty(candidates);
        Assert.Null(failure);
        Assert.False(GeneratedManifestRegistry.TryGetCandidates(NewDynamicAssembly(), out _, out _));
    }

    private static AssemblyBuilder NewDynamicAssembly() =>
        AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("ManifestTest" + Guid.NewGuid().ToString("N")), AssemblyBuilderAccess.RunAndCollect);

    private sealed class Manifest(Func<IReadOnlyList<GeneratedServiceType>> types) : IGeneratedServiceManifest
    {
        public IReadOnlyList<GeneratedServiceType> GetServiceTypes() => types();
    }

    private abstract class AbstractBase;

    private sealed class OnlyConditional;

    private sealed class OpenGenericOnClosed;
}

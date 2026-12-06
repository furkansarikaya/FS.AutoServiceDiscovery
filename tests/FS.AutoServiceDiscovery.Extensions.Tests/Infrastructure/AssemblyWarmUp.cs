using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

[assembly: AssemblyFixture(typeof(FS.AutoServiceDiscovery.Extensions.Tests.Infrastructure.AssemblyWarmUp))]

namespace FS.AutoServiceDiscovery.Extensions.Tests.Infrastructure;

/// <summary>
/// Pushes every fixture assembly through both discovery paths, the fluent builder and the DI container (and Roslyn
/// through the source generator and the analyzer) once before any test starts. The first discovery pays for JIT,
/// reflection metadata and container code generation; without this fixture that cost lands on whichever test happens
/// to run first, so its duration changes from run to run.
/// Only the warm-up's own service collections are touched; the process-wide scan caches it fills hold the same
/// unfiltered scan results any test would produce.
/// </summary>
public sealed class AssemblyWarmUp : IAsyncLifetime
{
    public ValueTask InitializeAsync()
    {
        Assembly[] assemblies = [Fixture.Basic, Fixture.Generics, Fixture.Decorators, Fixture.Conditional, Fixture.Scopes];
        var configuration = TestConfiguration.From(("Cache:Provider", "Redis"));

        foreach (var path in Enum.GetValues<DiscoveryPath>())
        {
            foreach (var assembly in assemblies)
            {
                var services = new ServiceCollection();
                services.AddSingleton<ILoggerFactory>(new CapturingLoggerFactory());
                services.AddAutoServices(path, assembly, o =>
                {
                    o.Configuration = configuration;
                    o.EnableScopeValidation = true;
                    o.UseTryAddByDefault = path == DiscoveryPath.Optimized;
                    o.TypeExcludeFilters.Add(_ => false);
                });

                using var provider = services.BuildServiceProvider();
                using var scope = provider.CreateScope();
                foreach (var descriptor in services.Where(d => !d.ServiceType.IsGenericTypeDefinition))
                {
                    if (descriptor.IsKeyedService)
                        scope.ServiceProvider.GetKeyedService(descriptor.ServiceType, descriptor.ServiceKey);
                    else
                        scope.ServiceProvider.GetService(descriptor.ServiceType);
                }
            }
        }

        new ServiceCollection().ConfigureAutoServices()
            .FromAssemblies(Fixture.Basic)
            .ExcludeNamespaces("Warm.Up*")
            .WithValidation(_ => Extensions.Configuration.FluentConfiguration.ConfigurationValidationResult.Success())
            .Apply();

        try { new ServiceCollection().AddAutoServices(DiscoveryPath.Standard, Fixture.Scopes, o => { o.EnableScopeValidation = true; o.ThrowOnScopeViolation = true; }); }
        catch (InvalidOperationException) { }

        // Roslyn: the first compilation, generator run and emit JIT-compile a large part of the compiler.
        SourceGeneration.ServiceManifestGeneratorTests.WarmUp();
        SourceGeneration.AttributeUsageAnalyzerTests.WarmUp();

        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

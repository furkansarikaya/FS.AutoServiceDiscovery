using System.Collections.Immutable;
using FS.AutoServiceDiscovery.Extensions.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace FS.AutoServiceDiscovery.Extensions.Tests.SourceGeneration;

/// <summary>
/// Compiles test sources in memory against a small, shared reference set (the runtime's core assemblies, the DI
/// abstractions and the library) and runs the generator or the analyzer on them. References are loaded once per
/// process; every compilation is a few KB of source, so generator tests stay in the millisecond range.
/// </summary>
internal static class GeneratorHost
{
    public static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Latest);

    private static readonly Lazy<ImmutableArray<MetadataReference>> FrameworkReferences = new(() =>
    {
        HashSet<string> names =
            ["System.Runtime", "System.Private.CoreLib", "System.Collections", "netstandard", "Microsoft.Extensions.DependencyInjection.Abstractions"];
        return [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(path => names.Contains(Path.GetFileNameWithoutExtension(path)))
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))];
    });

    private static readonly Lazy<MetadataReference> LibraryReference =
        new(() => MetadataReference.CreateFromFile(typeof(ServiceRegistrationAttribute).Assembly.Location));

    public static CSharpCompilation Compile(string source, string assemblyName = "Consumer", bool withLibrary = true) =>
        CSharpCompilation.Create(assemblyName, [CSharpSyntaxTree.ParseText(source, ParseOptions, path: "Source.cs")],
            withLibrary ? FrameworkReferences.Value.Add(LibraryReference.Value) : FrameworkReferences.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    public static GeneratorDriver CreateDriver(IReadOnlyDictionary<string, string>? properties = null) =>
        CSharpGeneratorDriver.Create([new ServiceManifestGenerator().AsSourceGenerator()], parseOptions: ParseOptions,
            optionsProvider: new OptionsProvider(properties ?? new Dictionary<string, string>()),
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

    /// <summary>Runs the generator; returns the driver (for incremental runs), the result and the updated compilation.</summary>
    public static (GeneratorDriver Driver, GeneratorRunResult Result, Compilation Output) Generate(Compilation compilation,
        IReadOnlyDictionary<string, string>? properties = null)
    {
        var driver = CreateDriver(properties).RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        Assert.Empty(diagnostics);
        return (driver, Assert.Single(driver.GetRunResult().Results), output);
    }

    /// <summary>The generated manifest source, or null when the generator wrote none.</summary>
    public static string? Manifest(GeneratorRunResult result) =>
        result.GeneratedSources.SingleOrDefault(s => s.HintName == "ServiceManifest.g.cs").SourceText?.ToString();

    /// <summary>Runs <see cref="AttributeUsageAnalyzer"/> on <paramref name="compilation"/>.</summary>
    public static Task<ImmutableArray<Diagnostic>> Analyze(Compilation compilation) =>
        compilation.WithAnalyzers([new AttributeUsageAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

    public static void AssertNoErrors(Compilation compilation) =>
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()));

    private sealed class OptionsProvider(IReadOnlyDictionary<string, string> properties) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options(properties);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;
    }

    private sealed class Options(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value) =>
            values.TryGetValue(key, out value);
    }
}

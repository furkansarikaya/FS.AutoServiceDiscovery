using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FS.AutoServiceDiscovery.Extensions.Generators;

/// <summary>
/// Writes the compile-time discovery manifest of the assembly being compiled: every non-abstract class carrying
/// <c>[ServiceRegistration]</c>, <c>[OpenGenericRegistration]</c> or <c>[DecoratorService]</c> (any form, derived
/// attributes included) with its discovery and condition attributes, registered with
/// <c>GeneratedManifestRegistry</c> by a module initializer. Discovery then reads the assembly from the manifest instead
/// of <c>Assembly.GetTypes()</c> and attribute reflection.
/// </summary>
/// <remarks>
/// A class generated code cannot name (a private or protected nested class, a file-local class) or whose attributes it
/// cannot construct (an argument names such a type) is listed by its metadata name and its attributes are read by
/// reflection at run time, for that class only. Nothing is generated when the compilation does not reference the
/// library or the MSBuild property <c>AutoServiceDiscoveryGenerateManifest</c> is <c>false</c>.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class ServiceManifestGenerator : IIncrementalGenerator
{
    /// <summary>The MSBuild property that turns the manifest off (<c>false</c>).</summary>
    public const string OptOutProperty = "build_property.AutoServiceDiscoveryGenerateManifest";

    /// <summary>Tracking name of the per-class step (rendered entries).</summary>
    public const string EntriesStep = "Entries";

    /// <summary>Tracking name of the step that reads the opt-out property.</summary>
    public const string EnabledStep = "Enabled";

    /// <summary>Tracking name of the step that reads the assembly name (null without the library).</summary>
    public const string TargetStep = "Target";

    /// <summary>Tracking name of the combined input of the output.</summary>
    public const string ManifestStep = "Manifest";

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var enabled = context.AnalyzerConfigOptionsProvider
            .Select(static (options, _) => !(options.GlobalOptions.TryGetValue(OptOutProperty, out var value) &&
                                             string.Equals(value.Trim(), "false", StringComparison.OrdinalIgnoreCase)))
            .WithTrackingName(EnabledStep);

        var target = context.CompilationProvider
            .Select(static (compilation, _) => compilation.GetTypeByMetadataName(KnownSymbols.RegistryMetadataName) is null
                ? null
                : compilation.AssemblyName ?? "")
            .WithTrackingName(TargetStep);

        var entries = context.SyntaxProvider
            .CreateSyntaxProvider(static (node, _) => IsAttributedClass(node), static (syntax, token) => Build(syntax, token))
            .Where(static entry => entry is not null)
            .Select(static (entry, _) => entry!)
            .WithTrackingName(EntriesStep);

        var manifest = entries.Collect().Combine(target).Combine(enabled).WithTrackingName(ManifestStep);
        context.RegisterSourceOutput(manifest, static (output, input) =>
        {
            var ((collected, assemblyName), isEnabled) = input;
            if (isEnabled && assemblyName is not null)
                output.AddSource("ServiceManifest.g.cs", Render(assemblyName, collected));
        });
    }

    private static bool IsAttributedClass(SyntaxNode node) =>
        node is ClassDeclarationSyntax { AttributeLists.Count: > 0 } ||
        node is RecordDeclarationSyntax { AttributeLists.Count: > 0 } record && !record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword);

    private static ManifestEntry? Build(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        if (context.SemanticModel.GetDeclaredSymbol(context.Node, cancellationToken) is not INamedTypeSymbol type ||
            type.TypeKind != TypeKind.Class || type.IsAbstract || type.IsStatic)
            return null;

        var attributes = new List<AttributeData>();
        var isCandidate = false;
        foreach (var attribute in type.GetAttributes())
        {
            var role = KnownSymbols.RoleOf(attribute.AttributeClass);
            if (role == AttributeRole.None)
                continue;

            attributes.Add(attribute);
            isCandidate |= role != AttributeRole.Condition;
        }

        if (!isCandidate)
            return null;

        var metadataName = CodeRenderer.MetadataName(type);
        var renderer = new CodeRenderer(context.SemanticModel.Compilation);
        var rendered = renderer.CanNameDefinition(type) ? attributes.Select(renderer.Attribute).ToArray() : null;

        const string entryType = KnownSymbols.SourceGenerationNamespace + ".GeneratedServiceType";
        if (rendered is null || rendered.Any(a => a is null))
        {
            // Generated code cannot name the class or construct one of its attributes: reflection resolves the class
            // (within this assembly) and reads its attributes at run time.
            return new ManifestEntry(metadataName,
                $"new {entryType}(global::System.Type.GetType({SymbolDisplay.FormatLiteral(metadataName, quote: true)}, throwOnError: true)!, null)");
        }

        var builder = new StringBuilder("new ").Append(entryType).Append("(typeof(").Append(CodeRenderer.TypeOfOperand(type))
            .Append("), new global::System.Attribute[]\n                {\n");
        foreach (var attribute in rendered)
            builder.Append("                    ").Append(attribute).Append(",\n");
        builder.Append("                })");
        return new ManifestEntry(metadataName, builder.ToString());
    }

    private static string Render(string assemblyName, ImmutableArray<ManifestEntry> entries)
    {
        var className = "ServiceManifest_" + new string(assemblyName.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
        var version = typeof(ServiceManifestGenerator).Assembly.GetName().Version?.ToString() ?? "";
        const string ns = KnownSymbols.SourceGenerationNamespace;

        var builder = new StringBuilder();
        builder.Append("// <auto-generated/>\n");
        builder.Append("// Discovery manifest of this assembly, written by FS.AutoServiceDiscovery.Extensions.Generators.\n");
        builder.Append("// Turn it off with <AutoServiceDiscoveryGenerateManifest>false</AutoServiceDiscoveryGenerateManifest>.\n");
        builder.Append("#nullable enable\n");
        builder.Append("#pragma warning disable CS0612, CS0618, CA2255\n\n");
        builder.Append("[assembly: ").Append(ns).Append(".GeneratedServiceManifestAttribute]\n\n");
        builder.Append("namespace FS.AutoServiceDiscovery.Extensions.Generated\n{\n");
        builder.Append("    /// <summary>Compile-time discovery manifest of this assembly.</summary>\n");
        builder.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"FS.AutoServiceDiscovery.Extensions.Generators\", \"").Append(version).Append("\")]\n");
        builder.Append("    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]\n");
        builder.Append("    [global::System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]\n");
        builder.Append("    internal sealed class ").Append(className).Append(" : ").Append(ns).Append(".IGeneratedServiceManifest\n    {\n");
        builder.Append("        [global::System.Runtime.CompilerServices.ModuleInitializer]\n");
        builder.Append("        internal static void Register()\n        {\n");
        builder.Append("            ").Append(ns).Append(".GeneratedManifestRegistry.Register(typeof(").Append(className)
            .Append(").Assembly, new ").Append(className).Append("());\n        }\n\n");
        builder.Append("        /// <inheritdoc />\n");
        builder.Append("        public global::System.Collections.Generic.IReadOnlyList<").Append(ns).Append(".GeneratedServiceType> GetServiceTypes()\n        {\n");
        builder.Append("            return new ").Append(ns).Append(".GeneratedServiceType[]\n            {\n");

        // Partial classes with attributes on several declarations produce one entry per declaration.
        foreach (var entry in entries.GroupBy(e => e.MetadataName).Select(g => g.First()).OrderBy(e => e.MetadataName, StringComparer.Ordinal))
            builder.Append("                ").Append(entry.Code).Append(",\n");

        builder.Append("            };\n        }\n    }\n}\n");
        return builder.ToString();
    }
}

using System.Runtime.Loader;
using FS.AutoServiceDiscovery.Extensions.Generators;
using FS.AutoServiceDiscovery.Extensions.SourceGeneration;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace FS.AutoServiceDiscovery.Extensions.Tests.SourceGeneration;

public sealed class ServiceManifestGeneratorTests
{
    /// <summary>Every attribute form and every way a class can be hard to name from generated code.</summary>
    private const string Source = """
        using System;
        using FS.AutoServiceDiscovery.Extensions.Attributes;
        using Microsoft.Extensions.DependencyInjection;

        [OpenGenericRegistration]
        public sealed class GlobalRepo<T> : App.IRepo<T>;

        namespace Fake
        {
            // Same names as the library attributes, other assembly or nested: not discovery attributes.
            public sealed class ServiceRegistrationAttribute : Attribute;
            public static class Holder { public sealed class DecoratorServiceAttribute : Attribute; }

            [ServiceRegistration]
            public sealed class FakeRegistered;

            [Holder.DecoratorService]
            public sealed class FakeDecorated;
        }

        namespace App
        {
            public interface IClock;
            public interface IPing;
            public interface IRepo<T>;
            public enum Color : short { Red, Green = 5 }

            [ServiceRegistration]
            public sealed class Plain : IClock;

            [ServiceRegistration(ServiceLifetime.Singleton, Order = -3, Profile = "P\"1\n", IgnoreInTests = true, ServiceKey = "k", UseTryAdd = true, ServiceType = typeof(IClock))]
            public sealed class AllProperties : IClock;

            [ServiceRegistration(ServiceLifetime.Scoped, ServiceTypes = new[] { typeof(IClock), typeof(IPing) })]
            public sealed class Many : IClock, IPing;

            [ServiceRegistration(ServiceTypes = null, ServiceKey = null, ServiceType = null)]
            public sealed class Nulls : IPing;

            [ServiceRegistration<IClock>(ServiceLifetime.Transient, ServiceKey = Color.Green)]
            public sealed class Generic : IClock;

            [OpenGenericRegistration(ServiceLifetime.Scoped, ServiceType = typeof(IRepo<>), UseTryAdd = true, Order = 1, Profile = "x")]
            public sealed class Repo<T> : IRepo<T>;

            [OpenGenericRegistration]
            public sealed class @event<TKey, TValue> : IRepo<TKey>;

            [DecoratorService(typeof(IClock), Order = 2, Profile = "d")]
            public sealed class Deco(IClock inner) : IClock { public IClock Inner => inner; }

            [DecoratorService<IPing>]
            public sealed class GenericDeco : IPing;

            [ServiceRegistration]
            [ConditionalService("Feature", "on")]
            [ConditionalService(typeof(Cond))]
            [ConditionalService<Cond>]
            public sealed class Gated : IPing;

            public sealed class Cond : IServiceCondition { public bool Evaluate(IConditionalContext context) => true; }

            public partial class Outer<T>
            {
                [ServiceRegistration]
                public sealed class Inner : IPing;
            }

            [ServiceRegistration]
            public sealed record class Rec : IPing;

            [ServiceRegistration(ServiceLifetime.Singleton)]
            public partial class Split : IPing;

            [ConditionalService("a", "b")]
            public partial class Split;

            public static class Host
            {
                [ServiceRegistration]
                private sealed class Hidden : IPing;

                [ServiceRegistration(ServiceType = typeof(ISecret))]
                internal sealed class UsesPrivate : ISecret;

                [ServiceRegistration(ServiceTypes = new[] { typeof(IPing), typeof(Wrapper<ISecret>) })]
                internal sealed class UsesPrivateArgument : IPing;

                [DecoratorService(typeof(ISecret[]))]
                internal sealed class UsesPrivateArray;

                private interface ISecret;

                public sealed class Wrapper<T>;

                [ServiceRegistration(ServiceLifetime.Scoped)]
                protected internal sealed class ProtectedInternal : IPing;
            }

            [ServiceRegistration]
            file sealed class FileLocal : IPing;

            [Obsolete("gone", true)]
            [ServiceRegistration]
            public sealed class Gone : IPing;

            [Obsolete("old")]
            [ServiceRegistration]
            public sealed class Old : IPing;

            [ServiceRegistration]
            public abstract class Abstract : IPing;

            [ServiceRegistration]
            public static class Static;

            [ConditionalService("a", "b")]
            public sealed class OnlyCondition;

            [Serializable]
            public sealed class NotDiscovered;

            public sealed class MyRegistrationAttribute(ServiceLifetime lifetime, params object?[] values) : ServiceRegistrationAttribute(lifetime)
            {
                public object?[] Values { get; } = values;
                public object? Extra { get; set; }
                public float Single { get; set; }
                public double Double { get; set; }
                public char Character;
                public Type[]? Types { get; set; }
            }

            [MyRegistration(ServiceLifetime.Singleton, 1, -2L, (short)-3, (byte)4, (sbyte)-5, (ushort)6, 7u, 8ul, 1.5f, -2.25d, 'c', "s", true, null,
                typeof(int), typeof(IRepo<>), typeof(IRepo<int>), typeof(int[]), typeof(int?), Color.Green, float.NaN, double.PositiveInfinity,
                float.NegativeInfinity, double.NaN, float.PositiveInfinity, double.NegativeInfinity, new[] { 1, 2 }, long.MinValue, ulong.MaxValue, int.MinValue,
                Extra = 'q', Single = 3.4028235E+38f, Double = 1e-300, Character = '\t', Types = new[] { typeof(string), typeof(Outer<>.Inner) })]
            public sealed class Derived : IPing;
        }
        """;

    private static readonly Lazy<(GeneratorDriver Driver, GeneratorRunResult Result, Compilation Input, Compilation Output)> Generated = new(() =>
    {
        var input = GeneratorHost.Compile(Source);
        var (driver, result, output) = GeneratorHost.Generate(input);
        return (driver, result, input, output);
    });

    private static string ManifestSource => GeneratorHost.Manifest(Generated.Value.Result)!;

    /// <summary>
    /// Called by <see cref="AssemblyWarmUp"/>: builds the shared compilation and runs every Roslyn stage the tests use
    /// (generate, bind, emit, incremental rerun) once, so no test pays for compiling Roslyn itself.
    /// </summary>
    internal static void WarmUp()
    {
        var (driver, _, input, output) = Generated.Value;
        GeneratorHost.AssertNoErrors(output);
        using var stream = new MemoryStream();
        output.Emit(stream);
        driver.RunGenerators(input.AddSyntaxTrees(CSharpSyntaxTree.ParseText("class WarmUp;", GeneratorHost.ParseOptions)));
    }

    [Fact]
    public void Generated_manifest_compiles()
    {
        GeneratorHost.AssertNoErrors(Generated.Value.Input);
        GeneratorHost.AssertNoErrors(Generated.Value.Output);
        Assert.Contains("internal sealed class ServiceManifest_Consumer", ManifestSource, StringComparison.Ordinal);
        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", ManifestSource, StringComparison.Ordinal);
        Assert.Contains("[assembly: global::FS.AutoServiceDiscovery.Extensions.SourceGeneration.GeneratedServiceManifestAttribute]", ManifestSource, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("typeof(global::App.Plain), new global::System.Attribute[]\n                {\n                    new global::FS.AutoServiceDiscovery.Extensions.Attributes.ServiceRegistrationAttribute(),\n                })")]
    [InlineData("new global::FS.AutoServiceDiscovery.Extensions.Attributes.ServiceRegistrationAttribute((global::Microsoft.Extensions.DependencyInjection.ServiceLifetime)(0)) { Order = -3, Profile = \"P\\\"1\\n\", IgnoreInTests = true, ServiceKey = \"k\", UseTryAdd = true, ServiceType = typeof(global::App.IClock) }")]
    [InlineData("{ ServiceTypes = new global::System.Type[] { typeof(global::App.IClock), typeof(global::App.IPing) } }")]
    [InlineData("{ ServiceTypes = null, ServiceKey = null, ServiceType = null }")]
    [InlineData("new global::FS.AutoServiceDiscovery.Extensions.Attributes.ServiceRegistrationAttribute<global::App.IClock>((global::Microsoft.Extensions.DependencyInjection.ServiceLifetime)(2)) { ServiceKey = (global::App.Color)((short)(5)) }")]
    [InlineData("typeof(global::App.Repo<>), new global::System.Attribute[]\n                {\n                    new global::FS.AutoServiceDiscovery.Extensions.Attributes.OpenGenericRegistrationAttribute((global::Microsoft.Extensions.DependencyInjection.ServiceLifetime)(1)) { ServiceType = typeof(global::App.IRepo<>), UseTryAdd = true, Order = 1, Profile = \"x\" }")]
    [InlineData("typeof(global::App.@event<,>)")]
    [InlineData("typeof(global::GlobalRepo<>)")]
    [InlineData("new global::FS.AutoServiceDiscovery.Extensions.Attributes.DecoratorServiceAttribute(typeof(global::App.IClock)) { Order = 2, Profile = \"d\" }")]
    [InlineData("new global::FS.AutoServiceDiscovery.Extensions.Attributes.DecoratorServiceAttribute<global::App.IPing>()")]
    [InlineData("new global::FS.AutoServiceDiscovery.Extensions.Attributes.ServiceRegistrationAttribute(),\n                    new global::FS.AutoServiceDiscovery.Extensions.Attributes.ConditionalServiceAttribute(\"Feature\", \"on\"),\n                    new global::FS.AutoServiceDiscovery.Extensions.Attributes.ConditionalServiceAttribute(typeof(global::App.Cond)),\n                    new global::FS.AutoServiceDiscovery.Extensions.Attributes.ConditionalServiceAttribute<global::App.Cond>(),")]
    [InlineData("typeof(global::App.Outer<>.Inner)")]
    [InlineData("typeof(global::App.Rec)")]
    [InlineData("typeof(global::App.Host.ProtectedInternal)")]
    [InlineData("typeof(global::App.Old)")]
    [InlineData("global::System.Type.GetType(\"App.Host+Hidden\", throwOnError: true)!, null)")]
    [InlineData("global::System.Type.GetType(\"App.Host+UsesPrivate\", throwOnError: true)!, null)")]
    [InlineData("global::System.Type.GetType(\"App.Host+UsesPrivateArgument\", throwOnError: true)!, null)")]
    [InlineData("global::System.Type.GetType(\"App.Host+UsesPrivateArray\", throwOnError: true)!, null)")]
    [InlineData("global::System.Type.GetType(\"App.Gone\", throwOnError: true)!, null)")]
    public void Generated_manifest_contains(string expected) => Assert.Contains(expected, ManifestSource, StringComparison.Ordinal);

    [Fact]
    public void Each_candidate_is_listed_once_and_non_candidates_are_not()
    {
        var listed = ManifestSource.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("new global::FS.AutoServiceDiscovery.Extensions.SourceGeneration.GeneratedServiceType(", StringComparison.Ordinal))
            .ToList();

        Assert.Equal(23, listed.Count);
        Assert.Single(listed, l => l.Contains("App.Split", StringComparison.Ordinal));
        Assert.Contains(listed, l => l.Contains("<Source>F", StringComparison.Ordinal) && l.Contains("__FileLocal", StringComparison.Ordinal));
        Assert.DoesNotContain(listed, l => l.Contains("Fake", StringComparison.Ordinal));
        foreach (var absent in new[] { "Abstract", "Static", "OnlyCondition", "NotDiscovered", "MyRegistrationAttribute", "Cond)", "Wrapper" })
            Assert.DoesNotContain(listed, l => l.Contains("App." + absent, StringComparison.Ordinal));
    }

    /// <summary>
    /// The strongest check of the renderer: load the compiled assembly, ask the manifest for its entries and compare
    /// every attribute it constructs with the attribute the runtime reads from metadata, property by property.
    /// </summary>
    [Fact]
    public void Generated_attributes_equal_the_attributes_reflection_reads()
    {
        using var stream = new MemoryStream();
        var emitted = Generated.Value.Output.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        stream.Position = 0;

        var context = new AssemblyLoadContext("generator-" + Guid.NewGuid(), isCollectible: true);
        try
        {
            var assembly = context.LoadFromStream(stream);
            var manifestType = assembly.GetType("FS.AutoServiceDiscovery.Extensions.Generated.ServiceManifest_Consumer", throwOnError: true)!;
            var manifest = (IGeneratedServiceManifest)Activator.CreateInstance(manifestType)!;
            var entries = manifest.GetServiceTypes();

            var expected = assembly.GetTypes()
                .Where(t => t is { IsClass: true, IsAbstract: false } && DiscoveryAttributes(t).Any(a => a is not ConditionalServiceAttribute))
                .OrderBy(t => t.FullName, StringComparer.Ordinal);
            Assert.Equal(expected, entries.Select(e => e.Type).OrderBy(t => t.FullName, StringComparer.Ordinal));

            var reflected = entries.Where(e => e.Attributes is null).Select(e => e.Type.Name).Order(StringComparer.Ordinal);
            Assert.Equal(["<Source>F" + reflected.First()[9..], "Gone", "Hidden", "UsesPrivate", "UsesPrivateArgument", "UsesPrivateArray"], reflected);
            Assert.EndsWith("__FileLocal", reflected.First(), StringComparison.Ordinal);

            foreach (var entry in entries.Where(e => e.Attributes is not null))
                Assert.Equal(DiscoveryAttributes(entry.Type).Select(Describe), entry.Attributes!.Select(Describe));

            // The derived attribute keeps the exact boxed type of every argument.
            var derived = entries.Single(e => e.Type.Name == "Derived").Attributes!.Single();
            var values = (object?[])derived.GetType().GetProperty("Values")!.GetValue(derived)!;
            Assert.Equal([typeof(int), typeof(long), typeof(short), typeof(byte), typeof(sbyte), typeof(ushort), typeof(uint), typeof(ulong), typeof(float), typeof(double), typeof(char)],
                values.Take(11).Select(v => v!.GetType()));
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void Nothing_is_generated_without_the_library()
    {
        var (_, result, _) = GeneratorHost.Generate(GeneratorHost.Compile("public sealed class Plain;", withLibrary: false));

        Assert.Empty(result.GeneratedSources);
    }

    [Theory]
    [InlineData("false", false)]
    [InlineData(" False ", false)]
    [InlineData("true", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    public void The_msbuild_property_turns_the_manifest_off(string? value, bool generated)
    {
        var properties = value is null ? null : new Dictionary<string, string> { [ServiceManifestGenerator.OptOutProperty] = value };

        var (_, result, _) = GeneratorHost.Generate(GeneratorHost.Compile("public sealed class Plain;"), properties);

        Assert.Equal(generated, GeneratorHost.Manifest(result) is not null);
    }

    [Fact]
    public void An_assembly_without_candidates_gets_an_empty_manifest_named_after_the_assembly()
    {
        var (_, result, output) = GeneratorHost.Generate(GeneratorHost.Compile("public sealed class Plain;", assemblyName: "My-App.Core 2"));

        GeneratorHost.AssertNoErrors(output);
        var source = GeneratorHost.Manifest(result)!;
        Assert.Contains("internal sealed class ServiceManifest_My_App_Core_2 ", source, StringComparison.Ordinal);
        Assert.Contains("GeneratedServiceType[]\n            {\n            };", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Attributes_that_do_not_bind_fall_back_to_reflection()
    {
        // Compile errors: an unknown type in typeof and an argument with no matching constructor. The generator must
        // not throw or emit code that names what it could not bind.
        const string broken = """
            using FS.AutoServiceDiscovery.Extensions.Attributes;
            [ServiceRegistration(ServiceType = typeof(Missing))]
            public sealed class UnknownType;
            [DecoratorService("not a type")]
            public sealed class NoConstructor;
            """;

        var (_, result, _) = GeneratorHost.Generate(GeneratorHost.Compile(broken));

        var source = GeneratorHost.Manifest(result)!;
        Assert.Contains("GetType(\"UnknownType\"", source, StringComparison.Ordinal);
        Assert.Contains("GetType(\"NoConstructor\"", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Unchanged_input_is_served_from_the_incremental_cache()
    {
        var (driver, _, input, _) = Generated.Value;
        var unrelated = CSharpSyntaxTree.ParseText("namespace Other { public sealed class Unrelated; }", GeneratorHost.ParseOptions,
            cancellationToken: TestContext.Current.CancellationToken);

        var rerun = driver.RunGenerators(input.AddSyntaxTrees(unrelated), TestContext.Current.CancellationToken).GetRunResult().Results.Single();

        var entries = rerun.TrackedSteps[ServiceManifestGenerator.EntriesStep].SelectMany(step => step.Outputs).ToList();
        Assert.NotEmpty(entries);
        Assert.All(entries, output => Assert.Contains(output.Reason, new[] { IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged }));
        Assert.All(rerun.TrackedSteps[ServiceManifestGenerator.ManifestStep].SelectMany(step => step.Outputs),
            output => Assert.Equal(IncrementalStepRunReason.Cached, output.Reason));
        Assert.All(rerun.TrackedOutputSteps.SelectMany(pair => pair.Value).SelectMany(step => step.Outputs),
            output => Assert.Equal(IncrementalStepRunReason.Cached, output.Reason));
    }

    [Fact]
    public void A_changed_attribute_regenerates_the_manifest()
    {
        var (driver, _, input, _) = Generated.Value;
        var tree = input.SyntaxTrees.Single();
        var changed = tree.WithChangedText(Microsoft.CodeAnalysis.Text.SourceText.From(Source.Replace("Order = 2, Profile = \"d\"", "Order = 7, Profile = \"d\"", StringComparison.Ordinal)));

        var rerun = driver.RunGenerators(input.ReplaceSyntaxTree(tree, changed), TestContext.Current.CancellationToken).GetRunResult().Results.Single();

        Assert.Contains(rerun.TrackedSteps[ServiceManifestGenerator.EntriesStep].SelectMany(step => step.Outputs),
            output => output.Reason == IncrementalStepRunReason.Modified);
        Assert.Contains("{ Order = 7, Profile = \"d\" }", GeneratorHost.Manifest(rerun), StringComparison.Ordinal);
    }

    [Fact]
    public void Entries_compare_by_value()
    {
        var entry = new ManifestEntry("A", "new X()");

        Assert.Equal(entry, new ManifestEntry("A", "new X()"));
        Assert.Equal(entry.GetHashCode(), new ManifestEntry("A", "new X()").GetHashCode());
        Assert.NotEqual(entry, new ManifestEntry("A", "new Y()"));
        Assert.NotEqual(entry, new ManifestEntry("B", "new X()"));
        Assert.False(entry.Equals(null));
        Assert.False(entry.Equals((object)"A"));
    }

    [Theory]
    [InlineData(float.NaN, "float.NaN")]
    [InlineData(double.NegativeInfinity, "double.NegativeInfinity")]
    [InlineData(0.1f, "0.1F")]
    [InlineData((sbyte)-1, "(sbyte)(-1)")]
    public void Literals_keep_their_type(object value, string expected) => Assert.Equal(expected, CodeRenderer.Literal(value));

    [Fact]
    public void Values_that_are_not_attribute_constants_have_no_literal()
    {
        Assert.Null(CodeRenderer.Literal(1.5m));
        Assert.Null(CodeRenderer.Literal(new object()));
    }

    private static IEnumerable<Attribute> DiscoveryAttributes(Type type) => type.GetCustomAttributes(inherit: false).OfType<Attribute>()
        .Where(a => a is ServiceRegistrationAttribute or OpenGenericRegistrationAttribute or DecoratorServiceAttribute or ConditionalServiceAttribute);

    /// <summary>The attribute's type and every public property and field, arrays expanded, boxed values with their type.</summary>
    private static string Describe(Attribute attribute)
    {
        var type = attribute.GetType();
        var members = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name != nameof(Attribute.TypeId) && p.GetIndexParameters().Length == 0)
            .Select(p => (p.Name, Value: SafeGet(() => p.GetValue(attribute))))
            .Concat(type.GetFields(BindingFlags.Public | BindingFlags.Instance).Select(f => (f.Name, Value: f.GetValue(attribute))))
            .OrderBy(m => m.Name, StringComparer.Ordinal);
        return type + "{" + string.Join(";", members.Select(m => m.Name + "=" + Format(m.Value))) + "}";
    }

    private static object? SafeGet(Func<object?> read)
    {
        try
        {
            return read();
        }
        catch (TargetInvocationException ex)
        {
            return "throws " + ex.InnerException!.GetType().Name;
        }
    }

    private static string Format(object? value) => value switch
    {
        null => "null",
        Array array => "[" + string.Join(",", array.Cast<object?>().Select(Format)) + "]",
        float f => "float:" + f.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        double d => "double:" + d.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        _ => value.GetType().Name + ":" + value
    };
}

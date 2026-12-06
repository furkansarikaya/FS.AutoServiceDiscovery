using FS.AutoServiceDiscovery.Extensions.Generators;
using Microsoft.CodeAnalysis;

namespace FS.AutoServiceDiscovery.Extensions.Tests.SourceGeneration;

public sealed class AttributeUsageAnalyzerTests
{
    /// <summary>Called by <see cref="AssemblyWarmUp"/>: the first analyzer run JIT-compiles the analyzer driver.</summary>
    internal static void WarmUp() =>
        GeneratorHost.Analyze(GeneratorHost.Compile(Prelude + "[ServiceRegistration] public abstract class S;")).GetAwaiter().GetResult();

    private const string Prelude = """
        using System;
        using FS.AutoServiceDiscovery.Extensions.Attributes;
        using Microsoft.Extensions.DependencyInjection;

        public interface IA;
        public interface IB;
        public interface IRepo<T>;
        public interface IOut<out T>;
        public class BaseA : IA;
        public sealed class Cond : IServiceCondition { public bool Evaluate(IConditionalContext context) => true; }
        public sealed class MyRegistrationAttribute : ServiceRegistrationAttribute<IA>;

        """;

    [Theory]
    // ── ASD001: decorator does not implement the decorated type ──
    [InlineData("[DecoratorService(typeof(IA))] public sealed class D;", "ASD001")]
    [InlineData("[DecoratorService<IA>] public sealed class D : IB;", "ASD001")]
    [InlineData("[DecoratorService(typeof(IRepo<>))] public sealed class D<T> : IRepo<T>;", "ASD001")]
    [InlineData("[DecoratorService(typeof(IA))] public sealed class D : IA;")]
    [InlineData("[DecoratorService<IA>] public sealed class D : BaseA;")]
    [InlineData("[DecoratorService(typeof(object))] public sealed class D;")]
    [InlineData("[DecoratorService(typeof(IOut<object>))] public sealed class D : IOut<string>;")]
    [InlineData("[DecoratorService(typeof(IA))] public sealed class D<T> : IA;")]
    // ── ASD002: explicit service type not implemented ──
    [InlineData("[ServiceRegistration(ServiceType = typeof(IB))] public sealed class S : IA;", "ASD002")]
    [InlineData("[ServiceRegistration(ServiceTypes = new[] { typeof(IA), typeof(IB) })] public sealed class S : IA;", "ASD002")]
    [InlineData("[ServiceRegistration(ServiceTypes = new[] { typeof(IA), typeof(IB) })] public sealed class S;", "ASD002", "ASD002")]
    [InlineData("[ServiceRegistration<IB>(ServiceLifetime.Scoped)] public sealed class S : IA;", "ASD002")]
    [InlineData("[MyRegistration] public sealed class S : IB;", "ASD002")]
    [InlineData("[ServiceRegistration<IB>(ServiceTypes = new[] { typeof(IA) })] public sealed class S : IA;")]
    [InlineData("[ServiceRegistration(ServiceTypes = new Type[0], ServiceType = typeof(IA))] public sealed class S : IA;")]
    [InlineData("[ServiceRegistration(ServiceType = typeof(BaseA))] public sealed class S : BaseA;")]
    [InlineData("[ServiceRegistration(ServiceType = typeof(Missing))] public sealed class S;")]
    [InlineData("[ServiceRegistration(ServiceType = null)] public sealed class S;")]
    [InlineData("[ServiceRegistration] public sealed class S;")]
    [InlineData("[MyRegistration] public sealed class S : IA;")]
    // ── ASD003: two forms of one attribute ──
    [InlineData("[ServiceRegistration] [ServiceRegistration<IA>] public sealed class S : IA;", "ASD003")]
    [InlineData("[DecoratorService(typeof(IA))] [DecoratorService<IA>] public sealed class D : IA;", "ASD003")]
    [InlineData("[ServiceRegistration] [MyRegistration] public sealed class S : IA;", "ASD003")]
    // ── ASD004: [ServiceRegistration] on a generic type definition ──
    [InlineData("[ServiceRegistration] public sealed class S<T> : IRepo<T>;", "ASD004")]
    [InlineData("public static class Outer<T> { [ServiceRegistration] public sealed class S : IA; }", "ASD004")]
    [InlineData("[OpenGenericRegistration] public sealed class S<T> : IRepo<T>;")]
    [InlineData("[OpenGenericRegistration] [ServiceRegistration] public sealed class S<T> : IRepo<T>;")]
    [InlineData("[OpenGenericRegistration] [ServiceRegistration(ServiceType = typeof(IB))] public sealed class S : IA;", "ASD002")]
    // ── ASD005: unusable condition type ──
    [InlineData("[ServiceRegistration] [ConditionalService(typeof(IA))] public sealed class S;", "ASD005")]
    [InlineData("[ServiceRegistration] [ConditionalService(typeof(BaseA))] public sealed class S;", "ASD005")]
    [InlineData("public abstract class AbstractCond : IServiceCondition { public abstract bool Evaluate(IConditionalContext c); } [ServiceRegistration] [ConditionalService(typeof(AbstractCond))] public sealed class S;", "ASD005")]
    [InlineData("public sealed class ArgCond(bool b) : IServiceCondition { public bool Evaluate(IConditionalContext c) => b; } [ServiceRegistration] [ConditionalService(typeof(ArgCond))] public sealed class S;", "ASD005")]
    [InlineData("public sealed class PrivateCond : IServiceCondition { private PrivateCond() { } public bool Evaluate(IConditionalContext c) => true; } [ServiceRegistration] [ConditionalService(typeof(PrivateCond))] public sealed class S;", "ASD005")]
    [InlineData("public sealed class GenericCond<T> : IServiceCondition { public bool Evaluate(IConditionalContext c) => true; } [ServiceRegistration] [ConditionalService(typeof(GenericCond<>))] public sealed class S;", "ASD005")]
    [InlineData("public struct StructCond : IServiceCondition { public bool Evaluate(IConditionalContext c) => true; } [ServiceRegistration] [ConditionalService(typeof(StructCond))] public sealed class S;", "ASD005")]
    [InlineData("[ServiceRegistration] [ConditionalService(typeof(Cond))] [ConditionalService<Cond>] [ConditionalService(\"k\", \"v\")] public sealed class S;")]
    [InlineData("[ServiceRegistration] [ConditionalService(typeof(Missing))] public sealed class S;")]
    [InlineData("[ConditionalService(typeof(IA))] public sealed class NotACandidate;", "ASD005")]
    // ── ASD006: never registered ──
    [InlineData("[ServiceRegistration] public abstract class S : IA;", "ASD006")]
    [InlineData("[DecoratorService(typeof(IB))] public static class S;", "ASD006")]
    [InlineData("[ConditionalService(typeof(Cond))] public abstract class S;")]
    [InlineData("public abstract class S;")]
    public async Task Reports(string declarations, params string[] expected)
    {
        var diagnostics = await GeneratorHost.Analyze(GeneratorHost.Compile(Prelude + declarations));

        Assert.Equal(expected, diagnostics.Select(d => d.Id).Order(StringComparer.Ordinal));
        Assert.All(diagnostics, d =>
        {
            Assert.Equal(DiagnosticSeverity.Warning, d.Severity);
            Assert.True(d.Location.IsInSource);
            // Reported on the attribute that causes it.
            Assert.IsType<Microsoft.CodeAnalysis.CSharp.Syntax.AttributeSyntax>(
                d.Location.SourceTree!.GetRoot(TestContext.Current.CancellationToken).FindNode(d.Location.SourceSpan));
        });
    }

    [Fact]
    public async Task Messages_name_the_class_and_the_type()
    {
        var diagnostics = await GeneratorHost.Analyze(GeneratorHost.Compile(Prelude + """
            [DecoratorService(typeof(IA))] public sealed class D;
            [ServiceRegistration(ServiceType = typeof(IB))] public sealed class S : IA;
            [ServiceRegistration] [ServiceRegistration<IA>] public sealed class Twice : IA;
            [ServiceRegistration] public sealed class G<T>;
            [ServiceRegistration] [ConditionalService(typeof(IA))] public sealed class C;
            [ServiceRegistration] public static class St;
            """));

        Assert.Equal(
        [
            "'D' does not implement its decorated service type 'IA'; discovery skips the decorator",
            "'S' does not implement its explicit service type 'IB'; discovery skips the class",
            "'Twice' carries more than one [ServiceRegistration] attribute; discovery skips the class as ambiguous",
            "'G' is a generic type definition; [ServiceRegistration] cannot register it, use [OpenGenericRegistration]",
            "Condition type 'IA' is not a non-abstract class implementing IServiceCondition; the condition fails and discovery does not register 'C'",
            "'St' is static; discovery never registers it"
        ], diagnostics.OrderBy(d => d.Location.SourceSpan.Start).Select(d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task Nothing_is_reported_without_the_library()
    {
        var diagnostics = await GeneratorHost.Analyze(GeneratorHost.Compile("public abstract class S;", withLibrary: false));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public void Every_rule_is_a_documented_warning()
    {
        var analyzer = new AttributeUsageAnalyzer();

        Assert.Equal(["ASD001", "ASD002", "ASD003", "ASD004", "ASD005", "ASD006"], analyzer.SupportedDiagnostics.Select(d => d.Id));
        Assert.All(analyzer.SupportedDiagnostics, d =>
        {
            Assert.Equal(DiagnosticSeverity.Warning, d.DefaultSeverity);
            Assert.True(d.IsEnabledByDefault);
            Assert.NotEmpty(d.Description.ToString(System.Globalization.CultureInfo.InvariantCulture));
        });
    }
}

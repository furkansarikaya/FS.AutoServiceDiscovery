using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace FS.AutoServiceDiscovery.Extensions.Generators;

/// <summary>
/// Reports discovery attributes that discovery would skip at run time (see <see cref="DiagnosticDescriptors"/>). The
/// checks mirror the engine: the same attribute forms, the same precedence (decorator, then open generic on a generic
/// type, then registration) and assignability as <c>Type.IsAssignableFrom</c>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AttributeUsageAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => DiagnosticDescriptors.All;

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (start.Compilation.GetTypeByMetadataName(KnownSymbols.ServiceConditionMetadataName) is { } serviceCondition)
                start.RegisterSymbolAction(symbol => Analyze(symbol, serviceCondition), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, INamedTypeSymbol serviceCondition)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind != TypeKind.Class)
            return;

        var registrations = new List<AttributeData>();
        var openGenerics = new List<AttributeData>();
        var decorators = new List<AttributeData>();
        var conditions = new List<AttributeData>();
        foreach (var attribute in type.GetAttributes())
        {
            var list = KnownSymbols.RoleOf(attribute.AttributeClass) switch
            {
                AttributeRole.Registration => registrations,
                AttributeRole.OpenGeneric => openGenerics,
                AttributeRole.Decorator => decorators,
                AttributeRole.Condition => conditions,
                _ => null
            };
            list?.Add(attribute);
        }

        foreach (var condition in conditions)
            CheckConditionType(context, type, condition, serviceCondition);

        var first = decorators.Concat(openGenerics).Concat(registrations).FirstOrDefault();
        if (first is null)
            return;

        if (type.IsAbstract || type.IsStatic)
        {
            Report(context, DiagnosticDescriptors.NeverRegistered, first, type.Name, type.IsStatic ? "static" : "abstract");
            return;
        }

        if (decorators.Count > 1)
            Report(context, DiagnosticDescriptors.AmbiguousAttribute, decorators[1], type.Name, "DecoratorService");
        if (registrations.Count > 1)
            Report(context, DiagnosticDescriptors.AmbiguousAttribute, registrations[1], type.Name, "ServiceRegistration");

        var isGeneric = KnownSymbols.IsInGeneric(type);
        if (decorators.Count == 1)
        {
            var decorated = KnownSymbols.GenericArgument(decorators[0].AttributeClass) ?? TypeArgument(decorators[0]);
            if (decorated is not null && !IsAssignable(context.Compilation, type, decorated))
                Report(context, DiagnosticDescriptors.DecoratorDoesNotImplementService, decorators[0], type.Name, decorated.ToDisplayString());
        }
        else if (decorators.Count == 0 && !(isGeneric && openGenerics.Count > 0) && registrations.Count == 1)
        {
            if (isGeneric)
            {
                Report(context, DiagnosticDescriptors.GenericServiceRegistration, registrations[0], type.Name);
                return;
            }

            foreach (var serviceType in ExplicitServiceTypes(registrations[0]))
            {
                if (!IsAssignable(context.Compilation, type, serviceType))
                    Report(context, DiagnosticDescriptors.ServiceTypeNotImplemented, registrations[0], type.Name, serviceType.ToDisplayString());
            }
        }
    }

    /// <summary>ServiceTypes when it lists any, otherwise ServiceType, otherwise the generic form's TService.</summary>
    private static IEnumerable<ITypeSymbol> ExplicitServiceTypes(AttributeData registration)
    {
        ITypeSymbol? serviceType = null;
        foreach (var named in registration.NamedArguments)
        {
            if (named.Key == "ServiceTypes" && named.Value is { Kind: TypedConstantKind.Array, IsNull: false } list && list.Values.Length > 0)
                return list.Values.Select(v => v.Value).OfType<ITypeSymbol>().ToArray();
            if (named.Key == "ServiceType")
                serviceType = named.Value.Value as ITypeSymbol;
        }

        serviceType ??= KnownSymbols.GenericArgument(registration.AttributeClass);
        return serviceType is null ? [] : [serviceType];
    }

    /// <summary>The <see cref="System.Type"/> constructor argument (plain decorator and condition forms).</summary>
    private static ITypeSymbol? TypeArgument(AttributeData attribute) =>
        attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Kind == TypedConstantKind.Type
            ? attribute.ConstructorArguments[0].Value as ITypeSymbol
            : null;

    /// <summary><c>serviceType.IsAssignableFrom(type)</c>: identity or an implicit reference conversion.</summary>
    private static bool IsAssignable(Compilation compilation, INamedTypeSymbol type, ITypeSymbol serviceType)
    {
        if (serviceType is IErrorTypeSymbol)
            return true; // the compiler already reports it
        if (serviceType is INamedTypeSymbol { IsUnboundGenericType: true })
            return false;

        var conversion = compilation.ClassifyCommonConversion(type, serviceType);
        return conversion.IsIdentity || conversion is { IsImplicit: true, IsReference: true };
    }

    private static void CheckConditionType(SymbolAnalysisContext context, INamedTypeSymbol type, AttributeData condition,
        INamedTypeSymbol serviceCondition)
    {
        // Only the plain form takes a Type; the generic form's constraints are checked by the compiler.
        if (KnownSymbols.GenericArgument(condition.AttributeClass) is not null || TypeArgument(condition) is not INamedTypeSymbol conditionType ||
            conditionType is IErrorTypeSymbol)
            return;

        string? problem;
        if (conditionType.IsUnboundGenericType)
            problem = "is an open generic type";
        else if (conditionType.TypeKind != TypeKind.Class || conditionType.IsAbstract || conditionType.IsStatic ||
                 !conditionType.AllInterfaces.Contains(serviceCondition, SymbolEqualityComparer.Default))
            problem = "is not a non-abstract class implementing IServiceCondition";
        else if (!conditionType.InstanceConstructors.Any(c => c.Parameters.Length == 0 && c.DeclaredAccessibility == Accessibility.Public))
            problem = "has no public parameterless constructor";
        else
            return;

        Report(context, DiagnosticDescriptors.InvalidConditionType, condition, conditionType.ToDisplayString(), problem, type.Name);
    }

    private static void Report(SymbolAnalysisContext context, DiagnosticDescriptor descriptor, AttributeData attribute, params object[] arguments)
    {
        var location = attribute.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation()
                       ?? context.Symbol.Locations.FirstOrDefault();
        context.ReportDiagnostic(Diagnostic.Create(descriptor, location, arguments));
    }
}

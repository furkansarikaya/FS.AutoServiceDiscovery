using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace FS.AutoServiceDiscovery.Extensions.Generators;

/// <summary>
/// Turns symbols and attribute arguments into C# expressions that compile at the top level of the generated file, or
/// reports that it cannot (the caller then falls back to reflection for that class).
/// </summary>
internal sealed class CodeRenderer(Compilation compilation)
{
    /// <summary>
    /// Whether generated code in the assembly can name <paramref name="type"/>: no error or type parameter, accessible
    /// from the assembly (so no private or protected nested type), not file-local, not obsolete as an error and not
    /// experimental; the same for its type arguments and element types.
    /// </summary>
    public bool CanName(ITypeSymbol type) => type switch
    {
        IErrorTypeSymbol or ITypeParameterSymbol or IDynamicTypeSymbol => false,
        IArrayTypeSymbol array => CanName(array.ElementType),
        INamedTypeSymbol { IsUnboundGenericType: true } unbound => CanNameDefinition(unbound.OriginalDefinition),
        INamedTypeSymbol named => CanNameDefinition(named.OriginalDefinition) &&
                                  (named.ContainingType is null || CanName(named.ContainingType)) &&
                                  named.TypeArguments.All(CanName),
        _ => false
    };

    /// <summary>Whether generated code can call or assign <paramref name="member"/>.</summary>
    public bool CanUse(ISymbol member) =>
        compilation.IsSymbolAccessibleWithin(member, compilation.Assembly) && !IsBlocked(member);

    /// <summary>
    /// Whether generated code can name the type definition in <c>typeof</c> (unbound when generic): accessible from the
    /// assembly, not file-local, not obsolete as an error and not experimental, nor any type it is nested in.
    /// </summary>
    public bool CanNameDefinition(INamedTypeSymbol definition)
    {
        for (var type = definition; type is not null; type = type.ContainingType)
        {
            if (type.IsFileLocal || IsBlocked(type))
                return false;
        }

        return compilation.IsSymbolAccessibleWithin(definition, compilation.Assembly);
    }

    /// <summary>[Obsolete(error: true)] and [Experimental] make a reference a compile error.</summary>
    private static bool IsBlocked(ISymbol symbol)
    {
        foreach (var attribute in symbol.GetAttributes())
        {
            var name = attribute.AttributeClass?.ToDisplayString();
            if (name == "System.ObsoleteAttribute" && attribute.ConstructorArguments.Length == 2 && attribute.ConstructorArguments[1].Value is true)
                return true;
            if (name == "System.Diagnostics.CodeAnalysis.ExperimentalAttribute")
                return true;
        }

        return false;
    }

    /// <summary>The type as written in a cast or array creation.</summary>
    public static string TypeName(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    /// <summary>
    /// The operand of <c>typeof</c>. Generic type definitions (and types nested in one) are written unbound:
    /// <c>global::N.Outer&lt;&gt;.Inner&lt;,&gt;</c>.
    /// </summary>
    public static string TypeOfOperand(ITypeSymbol type) => type switch
    {
        INamedTypeSymbol { IsUnboundGenericType: true } unbound => Unbound(unbound.OriginalDefinition),
        INamedTypeSymbol named when ReferenceEquals(named, named.OriginalDefinition) && IsInGeneric(named) => Unbound(named),
        _ => TypeName(type)
    };

    private static bool IsInGeneric(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.Arity > 0)
                return true;
        }

        return false;
    }

    private static string Unbound(INamedTypeSymbol definition)
    {
        var prefix = definition.ContainingType is { } containing
            ? Unbound(containing.OriginalDefinition) + "."
            : definition.ContainingNamespace.IsGlobalNamespace
                ? "global::"
                : definition.ContainingNamespace.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ".";
        var arity = definition.Arity > 0 ? "<" + new string(',', definition.Arity - 1) + ">" : "";
        return prefix + Identifier(definition.Name) + arity;
    }

    /// <summary>A name as an identifier, <c>@</c>-escaped when it is a keyword.</summary>
    public static string Identifier(string name) =>
        SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;

    /// <summary>
    /// The reflection name <c>Type.GetType</c> resolves within the assembly: <c>N.Outer`1+Inner</c>.
    /// </summary>
    public static string MetadataName(INamedTypeSymbol type)
    {
        if (type.ContainingType is { } containing)
            return MetadataName(containing) + "+" + type.MetadataName;

        return type.ContainingNamespace.IsGlobalNamespace
            ? type.MetadataName
            : type.ContainingNamespace.ToDisplayString() + "." + type.MetadataName;
    }

    /// <summary>
    /// <c>new Attr(args) { Named = value }</c>, constructed as the runtime constructs it from metadata (constructor
    /// arguments cast to the parameter types, so the same overload binds); null when generated code cannot.
    /// </summary>
    public string? Attribute(AttributeData attribute)
    {
        if (attribute.AttributeClass is not { } attributeClass || attribute.AttributeConstructor is not { } constructor ||
            !CanName(attributeClass) || !CanUse(constructor))
            return null;

        var builder = new StringBuilder("new ").Append(TypeName(attributeClass)).Append('(');
        for (var i = 0; i < attribute.ConstructorArguments.Length; i++)
        {
            var parameterType = constructor.Parameters[i].Type;
            var constant = attribute.ConstructorArguments[i];
            if (!CanName(parameterType) || Constant(constant) is not { } argument)
                return null;

            if (i > 0)
                builder.Append(", ");
            if (!constant.IsNull && SymbolEqualityComparer.Default.Equals(constant.Type, parameterType))
                builder.Append(argument);
            else
                builder.Append('(').Append(TypeName(parameterType)).Append(")(").Append(argument).Append(')');
        }

        builder.Append(')');
        if (attribute.NamedArguments.Length == 0)
            return builder.ToString();

        builder.Append(" { ");
        for (var i = 0; i < attribute.NamedArguments.Length; i++)
        {
            var (name, value) = (attribute.NamedArguments[i].Key, attribute.NamedArguments[i].Value);
            if (FindMember(attributeClass, name) is not { } member || !CanUse(member) || Constant(value) is not { } expression)
                return null;

            if (i > 0)
                builder.Append(", ");
            builder.Append(Identifier(name)).Append(" = ").Append(expression);
        }

        return builder.Append(" }").ToString();
    }

    private static ISymbol? FindMember(INamedTypeSymbol type, string name)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var member in current.GetMembers(name))
            {
                if (member is IPropertySymbol or IFieldSymbol)
                    return member;
            }
        }

        return null;
    }

    /// <summary>An attribute argument as an expression of its own type (boxed values keep their type).</summary>
    public string? Constant(TypedConstant constant)
    {
        switch (constant.Kind)
        {
            case TypedConstantKind.Array:
                if (constant.IsNull)
                    return "null";
                if (constant.Type is not IArrayTypeSymbol arrayType || !CanName(arrayType.ElementType))
                    return null;

                var items = new string[constant.Values.Length];
                for (var i = 0; i < items.Length; i++)
                {
                    if (Constant(constant.Values[i]) is not { } item)
                        return null;
                    items[i] = item;
                }

                return "new " + TypeName(arrayType.ElementType) + "[] { " + string.Join(", ", items) + " }";

            case TypedConstantKind.Type:
                if (constant.Value is null)
                    return "null";
                return constant.Value is ITypeSymbol type && CanName(type) ? "typeof(" + TypeOfOperand(type) + ")" : null;

            case TypedConstantKind.Enum:
                return constant.Type is { } enumType && CanName(enumType) && Literal(constant.Value) is { } value
                    ? "(" + TypeName(enumType) + ")(" + value + ")"
                    : null;

            case TypedConstantKind.Primitive:
                return constant.Value is null ? "null" : Literal(constant.Value);

            default:
                return null;
        }
    }

    /// <summary>A literal of exactly the value's type.</summary>
    public static string? Literal(object? value) => value switch
    {
        string text => SymbolDisplay.FormatLiteral(text, quote: true),
        char character => SymbolDisplay.FormatLiteral(character, quote: true),
        bool flag => flag ? "true" : "false",
        int number => number.ToString(CultureInfo.InvariantCulture),
        uint number => number.ToString(CultureInfo.InvariantCulture) + "U",
        long number => number.ToString(CultureInfo.InvariantCulture) + "L",
        ulong number => number.ToString(CultureInfo.InvariantCulture) + "UL",
        sbyte number => "(sbyte)(" + number.ToString(CultureInfo.InvariantCulture) + ")",
        byte number => "(byte)(" + number.ToString(CultureInfo.InvariantCulture) + ")",
        short number => "(short)(" + number.ToString(CultureInfo.InvariantCulture) + ")",
        ushort number => "(ushort)(" + number.ToString(CultureInfo.InvariantCulture) + ")",
        float number => float.IsNaN(number) ? "float.NaN"
            : float.IsPositiveInfinity(number) ? "float.PositiveInfinity"
            : float.IsNegativeInfinity(number) ? "float.NegativeInfinity"
            : number.ToString("R", CultureInfo.InvariantCulture) + "F",
        double number => double.IsNaN(number) ? "double.NaN"
            : double.IsPositiveInfinity(number) ? "double.PositiveInfinity"
            : double.IsNegativeInfinity(number) ? "double.NegativeInfinity"
            : number.ToString("R", CultureInfo.InvariantCulture) + "D",
        _ => null
    };
}

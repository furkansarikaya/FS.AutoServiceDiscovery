using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.Extensions.Configuration;

namespace FS.AutoServiceDiscovery.Extensions.Attributes;

/// <summary>
/// Registers the class only when a condition holds: a configuration value equals an expected value, or an
/// <see cref="IServiceCondition"/> type returns true.
/// </summary>
/// <remarks>
/// Multiple <see cref="ConditionalServiceAttribute"/> instances can be applied to the same class; ALL must be
/// satisfied (AND logic). Conditions apply to <see cref="ServiceRegistrationAttribute"/>,
/// <see cref="OpenGenericRegistrationAttribute"/> and <see cref="DecoratorServiceAttribute"/> classes. A condition that
/// throws is logged as a warning and the class is not registered.
/// </remarks>
/// <example>
/// <code>
/// [ServiceRegistration(ServiceLifetime.Singleton)]
/// [ConditionalService("Cache:Provider", "Redis")]
/// public class RedisCacheService : ICacheService { }
///
/// [ServiceRegistration(ServiceLifetime.Scoped)]
/// [ConditionalService(typeof(ProductionWithNewAuth))]
/// public class NewAuthService : IAuthService { }
/// </code>
/// </example>
/// <seealso cref="IConditionalContext"/>
/// <seealso cref="IServiceCondition"/>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public class ConditionalServiceAttribute : Attribute
{
    private IServiceCondition? _condition;

    /// <summary>
    /// Registers the class when the configuration value at <paramref name="configurationKey"/> equals
    /// <paramref name="expectedValue"/> (case-insensitive).
    /// </summary>
    /// <param name="configurationKey">The configuration key to read, e.g. <c>"Cache:Provider"</c>.</param>
    /// <param name="expectedValue">The value that enables the registration.</param>
    public ConditionalServiceAttribute(string configurationKey, string expectedValue)
    {
        ConfigurationKey = configurationKey ?? throw new ArgumentNullException(nameof(configurationKey));
        ExpectedValue = expectedValue ?? throw new ArgumentNullException(nameof(expectedValue));
    }

    /// <summary>
    /// Registers the class when <see cref="IServiceCondition.Evaluate"/> of <paramref name="conditionType"/> returns
    /// true. The type must be a non-abstract class implementing <see cref="IServiceCondition"/> with a public
    /// parameterless constructor; this is checked on first evaluation.
    /// </summary>
    /// <param name="conditionType">The <see cref="IServiceCondition"/> implementation.</param>
    public ConditionalServiceAttribute(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type conditionType)
    {
        ConditionType = conditionType ?? throw new ArgumentNullException(nameof(conditionType));
    }

    /// <summary>
    /// Gets the configuration key of a key-value condition, or null for a condition type.
    /// </summary>
    public string? ConfigurationKey { get; }

    /// <summary>
    /// Gets the expected configuration value of a key-value condition, or null for a condition type.
    /// </summary>
    public string? ExpectedValue { get; }

    /// <summary>
    /// Gets the <see cref="IServiceCondition"/> implementation, or null for a key-value condition.
    /// </summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public Type? ConditionType { get; }

    /// <summary>
    /// Evaluates the condition against <paramref name="context"/>.
    /// </summary>
    /// <param name="context">Configuration, environment, feature flags and custom conditions.</param>
    /// <returns>True if the class should be registered.</returns>
    /// <exception cref="InvalidOperationException">
    /// <see cref="ConditionType"/> is not a usable <see cref="IServiceCondition"/> or its constructor threw.
    /// </exception>
    public bool EvaluateCondition(IConditionalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (ConditionType is null)
        {
            var configValue = context.Configuration?.GetValue<string>(ConfigurationKey!);
            return string.Equals(configValue, ExpectedValue, StringComparison.OrdinalIgnoreCase);
        }

        // Created once per attribute instance; discovery caches attribute instances per type.
        return LazyInitializer.EnsureInitialized(ref _condition, CreateCondition).Evaluate(context);
    }

    /// <summary>Creates the condition of <see cref="ConditionType"/>; the generic form overrides it with <c>new TCondition()</c>.</summary>
    private protected virtual IServiceCondition CreateCondition()
    {
        var type = ConditionType!;
        if (!typeof(IServiceCondition).IsAssignableFrom(type) || !type.IsClass || type.IsAbstract)
            throw new InvalidOperationException(
                $"Condition type '{type.FullName}' must be a non-abstract class implementing {nameof(IServiceCondition)}.");

        if (type.GetConstructor(Type.EmptyTypes) is null)
            throw new InvalidOperationException(
                $"Condition type '{type.FullName}' must have a public parameterless constructor.");

        try
        {
            return (IServiceCondition)Activator.CreateInstance(type)!;
        }
        catch (TargetInvocationException ex)
        {
            throw new InvalidOperationException(
                $"The constructor of condition type '{type.FullName}' threw: {ex.InnerException!.Message}", ex.InnerException);
        }
    }
}

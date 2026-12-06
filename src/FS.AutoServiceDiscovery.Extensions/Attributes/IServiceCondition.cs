namespace FS.AutoServiceDiscovery.Extensions.Attributes;

/// <summary>
/// A registration condition written in code, referenced by type from
/// <see cref="ConditionalServiceAttribute(Type)"/>. Implementations need a public parameterless constructor; one
/// instance is created per attribute and reused.
/// </summary>
/// <example>
/// <code>
/// public sealed class ProductionWithNewAuth : IServiceCondition
/// {
///     public bool Evaluate(IConditionalContext context) =>
///         context.Environment.IsProduction() &amp;&amp; context.FeatureEnabled("NewAuth");
/// }
///
/// [ServiceRegistration(ServiceLifetime.Scoped)]
/// [ConditionalService(typeof(ProductionWithNewAuth))]
/// public class NewAuthService : IAuthService { }
/// </code>
/// </example>
public interface IServiceCondition
{
    /// <summary>
    /// Decides whether the service carrying the attribute is registered.
    /// </summary>
    /// <param name="context">Configuration, environment, feature flags and custom conditions.</param>
    /// <returns>True to register the service.</returns>
    bool Evaluate(IConditionalContext context);
}

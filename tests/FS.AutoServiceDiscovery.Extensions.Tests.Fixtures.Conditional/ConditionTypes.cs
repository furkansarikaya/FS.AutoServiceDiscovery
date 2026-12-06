namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Conditional.Types;

/// <summary>True in the Staging environment with the Beta feature flag on.</summary>
public sealed class StagingBetaCondition : IServiceCondition
{
    public bool Evaluate(IConditionalContext context) => context.Environment.IsStaging() && context.FeatureEnabled("Beta");
}

/// <summary>Delegates to the "tenant-ready" custom condition of the options.</summary>
public sealed class TenantReadyCondition : IServiceCondition
{
    public bool Evaluate(IConditionalContext context) => context.EvaluateCustomCondition("tenant-ready");
}

/// <summary>Not an <see cref="IServiceCondition"/>.</summary>
public sealed class NotACondition;

/// <summary>No parameterless constructor.</summary>
public sealed class ParameterizedCondition(bool result) : IServiceCondition
{
    public bool Evaluate(IConditionalContext context) => result;
}

public abstract class AbstractCondition : IServiceCondition
{
    public abstract bool Evaluate(IConditionalContext context);
}

public sealed class ThrowingConstructorCondition : IServiceCondition
{
    public ThrowingConstructorCondition() => throw new InvalidOperationException("not configured");

    public bool Evaluate(IConditionalContext context) => true;
}

public interface IBetaDashboard;

[ServiceRegistration(ServiceLifetime.Scoped)]
[ConditionalService(typeof(StagingBetaCondition))]
public sealed class BetaDashboard : IBetaDashboard;

public interface ITenantService;

[ServiceRegistration(ServiceLifetime.Scoped)]
[ConditionalService(typeof(TenantReadyCondition))]
[ConditionalService("Tenants:Enabled", "true")]
public sealed class TenantService : ITenantService;

public interface IMisconfigured;

#pragma warning disable ASD005 // deliberate misuse: the tests pin the run-time skip
[ServiceRegistration(ServiceLifetime.Scoped)]
[ConditionalService(typeof(NotACondition))]
public sealed class NotAConditionService : IMisconfigured;

[ServiceRegistration(ServiceLifetime.Scoped)]
[ConditionalService(typeof(ParameterizedCondition))]
public sealed class ParameterizedConditionService : IMisconfigured;
#pragma warning restore ASD005

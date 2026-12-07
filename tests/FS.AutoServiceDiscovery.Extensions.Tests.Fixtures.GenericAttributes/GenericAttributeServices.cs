namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.GenericAttributes;

/// <summary>Anchor type used by tests to get hold of this fixture assembly.</summary>
public static class GenericAttributesFixture
{
    public static System.Reflection.Assembly Assembly => typeof(GenericAttributesFixture).Assembly;
}

// ── [ServiceRegistration<TService>] ──

public interface IFirstContract;

public interface ISecondContract;

/// <summary>Type argument wins over the single-interface convention; the other interface is not registered.</summary>
[ServiceRegistration<ISecondContract>(ServiceLifetime.Singleton)]
public sealed class TypedSingleton : IFirstContract, ISecondContract;

public interface IDefaultLifetimeContract;

[ServiceRegistration<IDefaultLifetimeContract>]
public sealed class DefaultLifetimeService : IDefaultLifetimeContract;

public interface IOrderedContract;

[ServiceRegistration<IOrderedContract>(ServiceLifetime.Transient, Order = 5, Profile = "Blue", UseTryAdd = true)]
public sealed class PropertiesService : IOrderedContract;

public interface IKeyedContract;

[ServiceRegistration<IKeyedContract>(ServiceLifetime.Scoped, ServiceKey = "primary")]
public sealed class PrimaryKeyed : IKeyedContract;

[ServiceRegistration<IKeyedContract>(ServiceLifetime.Scoped, ServiceKey = "secondary")]
public sealed class SecondaryKeyed : IKeyedContract;

public interface ITestOnlyContract;

[ServiceRegistration<ITestOnlyContract>(ServiceLifetime.Scoped, IgnoreInTests = true)]
public sealed class IgnoredInTests : ITestOnlyContract;

public interface IMultiA;

public interface IMultiB;

/// <summary>ServiceTypes wins over the type argument, as it does over ServiceType.</summary>
[ServiceRegistration<IMultiA>(ServiceLifetime.Singleton, ServiceTypes = [typeof(IMultiA), typeof(IMultiB)])]
public sealed class MultiTyped : IMultiA, IMultiB;

/// <summary>A base class works as the service type.</summary>
public abstract class ContractBase;

[ServiceRegistration<ContractBase>(ServiceLifetime.Scoped)]
public sealed class DerivedContract : ContractBase;

// ── Invalid and ambiguous ──

public interface IUnrelatedContract;

/// <summary>Does not implement the type argument: skipped (invalid_service_type).</summary>
#pragma warning disable ASD002 // deliberate misuse: the tests pin the run-time skip
[ServiceRegistration<IUnrelatedContract>(ServiceLifetime.Scoped)]
public sealed class NotImplementingTypeArgument;

public interface IPlainExplicit;

/// <summary>Explicit ServiceType not implemented: skipped the same way.</summary>
[ServiceRegistration(ServiceLifetime.Scoped, ServiceType = typeof(IPlainExplicit))]
public sealed class NotImplementingExplicit;

public interface IListedA;

public interface IListedB;

/// <summary>One of ServiceTypes is not implemented: the whole class is skipped.</summary>
[ServiceRegistration(ServiceLifetime.Scoped, ServiceTypes = [typeof(IListedA), typeof(IListedB)])]
public sealed class PartlyListed : IListedA;
#pragma warning restore ASD002

public interface IBothForms;

/// <summary>Both attribute forms: ambiguous, skipped.</summary>
#pragma warning disable ASD003 // deliberate misuse: the tests pin the run-time skip
[ServiceRegistration(ServiceLifetime.Scoped)]
[ServiceRegistration<IBothForms>(ServiceLifetime.Singleton)]
public sealed class BothForms : IBothForms;
#pragma warning restore ASD003

// ── [DecoratorService<TService>] ──

public interface IGreeter
{
    string Greet();
}

[ServiceRegistration<IGreeter>(ServiceLifetime.Scoped)]
public sealed class Greeter : IGreeter
{
    public string Greet() => "hello";
}

[DecoratorService<IGreeter>(Order = 1)]
public sealed class ShoutingGreeter(IGreeter inner) : IGreeter
{
    public string Greet() => inner.Greet().ToUpperInvariant();
}

[DecoratorService<IGreeter>(Order = 2, Profile = "Never")]
public sealed class ProfiledGreeter(IGreeter inner) : IGreeter
{
    public string Greet() => inner.Greet() + "!";
}

/// <summary>Does not implement the decorated type: skipped (invalid_decorator).</summary>
#pragma warning disable ASD001 // deliberate misuse: the tests pin the run-time skip
[DecoratorService<IGreeter>]
public sealed class WrongDecorator;
#pragma warning restore ASD001

public interface IDecoratedBoth
{
}

/// <summary>Both decorator forms: ambiguous, skipped.</summary>
#pragma warning disable ASD003 // deliberate misuse: the tests pin the run-time skip
[DecoratorService(typeof(IDecoratedBoth))]
[DecoratorService<IDecoratedBoth>]
public sealed class BothDecoratorForms : IDecoratedBoth;
#pragma warning restore ASD003

// ── [ConditionalService<TCondition>] ──

public sealed class AlwaysTrue : IServiceCondition
{
    public bool Evaluate(IConditionalContext context) => true;
}

public sealed class AlwaysFalse : IServiceCondition
{
    public bool Evaluate(IConditionalContext context) => false;
}

public interface IGatedContract;

[ServiceRegistration<IGatedContract>(ServiceLifetime.Scoped)]
[ConditionalService<AlwaysTrue>]
public sealed class GatedOpen : IGatedContract;

public interface IBlockedContract;

[ServiceRegistration<IBlockedContract>(ServiceLifetime.Scoped)]
[ConditionalService<AlwaysTrue>]
[ConditionalService<AlwaysFalse>]
public sealed class GatedByOneOfTwo : IBlockedContract;

public interface IMixedContract;

/// <summary>Generic condition combined with the Type-based one: both must hold.</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
[ConditionalService(typeof(AlwaysTrue))]
[ConditionalService<AlwaysFalse>]
public sealed class MixedConditions : IMixedContract;

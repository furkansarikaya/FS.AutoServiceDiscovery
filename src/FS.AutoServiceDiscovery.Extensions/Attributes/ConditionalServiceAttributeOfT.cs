namespace FS.AutoServiceDiscovery.Extensions.Attributes;

/// <summary>
/// <see cref="ConditionalServiceAttribute"/> with the <see cref="IServiceCondition"/> given as a type argument; the
/// compiler checks that it is a class with a public parameterless constructor.
/// </summary>
/// <typeparam name="TCondition">The condition; one instance is created per attribute.</typeparam>
/// <example>
/// <code>
/// [ServiceRegistration&lt;IAuthService&gt;(ServiceLifetime.Scoped)]
/// [ConditionalService&lt;ProductionWithNewAuth&gt;]
/// public class NewAuthService : IAuthService { }
/// </code>
/// </example>
/// <remarks>
/// Equivalent to <c>[ConditionalService(typeof(TCondition))]</c>; several conditions on one class must all hold. The
/// condition is created with <c>new TCondition()</c>, not by reflection.
/// </remarks>
/// <seealso cref="ConditionalServiceAttribute"/>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public class ConditionalServiceAttribute<TCondition>() : ConditionalServiceAttribute(typeof(TCondition))
    where TCondition : class, IServiceCondition, new()
{
    private protected override IServiceCondition CreateCondition()
    {
        try
        {
            return new TCondition();
        }
        catch (Exception ex)
        {
            // new T() may surface the constructor's exception wrapped in a TargetInvocationException.
            var thrown = ex is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner : ex;
            throw new InvalidOperationException(
                $"The constructor of condition type '{typeof(TCondition).FullName}' threw: {thrown.Message}", thrown);
        }
    }
}

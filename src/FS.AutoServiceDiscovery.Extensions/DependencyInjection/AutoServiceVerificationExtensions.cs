using FS.AutoServiceDiscovery.Extensions.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace FS.AutoServiceDiscovery.Extensions.DependencyInjection;

/// <summary>
/// Checks a service collection in a test, without building a service provider (this package does not reference a
/// container implementation).
/// </summary>
public static class AutoServiceVerificationExtensions
{
    /// <summary>
    /// Verifies that every registration whose implementation type is known (keyed or not, decorated ones included) can
    /// be constructed from the registrations in <paramref name="services"/>, and that the scope rules hold.
    /// </summary>
    /// <param name="services">The collection to verify, after everything is registered.</param>
    /// <param name="configure">Optional settings: scope validation on/off, types to assume available.</param>
    /// <returns>The unsatisfied registrations and the scope validation result; call <see cref="ServiceVerificationResult.ThrowIfInvalid"/> in a test.</returns>
    /// <example>
    /// <code>
    /// var services = new ServiceCollection();
    /// services.AddAutoServices(typeof(Program).Assembly);
    /// services.VerifyAutoServices(o => o.AssumeAvailable.Add(typeof(ILogger&lt;&gt;))).ThrowIfInvalid();
    /// </code>
    /// </example>
    /// <remarks>
    /// <para>
    /// A constructor parameter is satisfied by a registration of its type (non-keyed, or for
    /// <c>[FromKeyedServices]</c> a keyed one, <c>KeyedService.AnyKey</c> included), by an open generic registration for a
    /// closed generic type (<c>IRepo&lt;User&gt;</c> by <c>IRepo&lt;&gt;</c>), by a default value, by
    /// <c>IEnumerable&lt;T&gt;</c> (may be empty), by the container's own services (<c>IServiceProvider</c>,
    /// <c>IServiceScopeFactory</c>, <c>IServiceProviderIsService</c>, <c>IKeyedServiceProvider</c>) and by
    /// <c>[ServiceKey]</c> on a keyed registration. A class passes when at least one public constructor can be fully
    /// satisfied.
    /// </para>
    /// <para>
    /// Limits: registrations made with a factory or an instance are opaque, so what they construct is not checked (but
    /// they do count as available dependencies); constructor choice is approximated (the container's ambiguity errors
    /// between two satisfiable constructors are not reported); generic constraints and the lifetimes of services created
    /// inside factories are not checked; a dependency the host adds only when it builds the provider is reported
    /// missing unless listed in <see cref="ServiceVerificationOptions.AssumeAvailable"/>.
    /// </para>
    /// </remarks>
    public static ServiceVerificationResult VerifyAutoServices(this IServiceCollection services, Action<ServiceVerificationOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new ServiceVerificationOptions();
        configure?.Invoke(options);
        return ServiceVerifier.Verify(services, options);
    }
}

using System.Globalization;
using System.Text;

namespace FS.AutoServiceDiscovery.Extensions.Validation;

/// <summary>A registration whose implementation cannot be constructed from the registrations in the collection.</summary>
/// <param name="ConsumerType">The implementation class (for a decorated registration, the decorator or the wrapped class).</param>
/// <param name="ServiceType">The service type the registration is made for.</param>
/// <param name="ServiceKey">The key of the registration, or null for a non-keyed one.</param>
/// <param name="ParameterName">The constructor parameter that cannot be satisfied; null when the class has no usable public constructor.</param>
/// <param name="MissingDependency">The type the parameter needs; null when the class has no usable public constructor.</param>
/// <param name="MissingDependencyKey">The key the parameter asks for with <c>[FromKeyedServices]</c>, or null for a non-keyed dependency.</param>
/// <param name="Message">A readable description.</param>
public sealed record ServiceVerificationError(Type ConsumerType, Type ServiceType, object? ServiceKey, string? ParameterName,
    Type? MissingDependency, object? MissingDependencyKey, string Message);

/// <summary>
/// Outcome of <c>VerifyAutoServices</c>: the registrations that cannot be constructed, and the scope validation result.
/// Immutable.
/// </summary>
/// <seealso cref="DependencyInjection.AutoServiceVerificationExtensions"/>
public sealed class ServiceVerificationResult
{
    internal ServiceVerificationResult(IReadOnlyList<ServiceVerificationError> errors, ScopeValidationResult? scopeValidation, int verifiedCount)
    {
        Errors = errors;
        ScopeValidation = scopeValidation;
        VerifiedCount = verifiedCount;
    }

    /// <summary>True when no registration has an unsatisfied constructor and no scope violation was found. Scope warnings do not count.</summary>
    public bool IsValid => Errors.Count == 0 && ScopeValidation is not { IsValid: false };

    /// <summary>The registrations that cannot be constructed.</summary>
    public IReadOnlyList<ServiceVerificationError> Errors { get; }

    /// <summary>The scope validation result, or null when scope validation was turned off.</summary>
    public ScopeValidationResult? ScopeValidation { get; }

    /// <summary>How many implementation types were checked. Registrations made with a factory or an instance are not counted.</summary>
    public int VerifiedCount { get; }

    /// <summary>Throws when <see cref="IsValid"/> is false.</summary>
    /// <exception cref="InvalidOperationException">The message lists every error and scope violation.</exception>
    public void ThrowIfInvalid()
    {
        if (!IsValid)
            throw new InvalidOperationException(GenerateTextReport());
    }

    /// <summary>A one-line summary.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"Service verification {(IsValid ? "passed" : "failed")}: {VerifiedCount} implementations checked, {Errors.Count} unsatisfied, {ScopeValidation?.Violations.Count ?? 0} scope violations");

    /// <summary>A multi-line report: the summary, then every error and scope finding.</summary>
    public string GenerateTextReport()
    {
        var report = new StringBuilder();
        report.AppendLine(ToString());
        foreach (var error in Errors)
            report.AppendLine(CultureInfo.InvariantCulture, $"  {error.Message}");

        if (ScopeValidation is not null)
        {
            foreach (var violation in ScopeValidation.Violations)
                report.AppendLine(CultureInfo.InvariantCulture, $"  {violation.Message}");
            foreach (var warning in ScopeValidation.Warnings)
                report.AppendLine(CultureInfo.InvariantCulture, $"  (warning) {warning.Message}");
        }

        return report.ToString();
    }
}

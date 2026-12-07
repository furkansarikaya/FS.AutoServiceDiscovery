namespace FS.AutoServiceDiscovery.Extensions.Reporting;

/// <summary>
/// Why discovery left a class out of registration. Each member maps to one value of the
/// <c>fs.auto_service_discovery.skip.reason</c> telemetry tag (see
/// <see cref="Diagnostics.AutoServiceDiscoveryTelemetry"/>); <see cref="DiscoverySkipReasons.ToTag"/> returns it.
/// </summary>
public enum DiscoverySkipReason
{
    /// <summary>A type exclude filter matched (<c>type_excluded</c>).</summary>
    TypeExcluded,

    /// <summary>Include filters exist and none matched (<c>type_not_included</c>).</summary>
    TypeNotIncluded,

    /// <summary>The class's profile differs from the active profile (<c>profile_mismatch</c>).</summary>
    ProfileMismatch,

    /// <summary>The class is marked <c>IgnoreInTests</c> and the discovery runs in a test environment (<c>test_excluded</c>).</summary>
    TestExcluded,

    /// <summary>A <c>[ConditionalService]</c> condition was false or threw (<c>condition_failed</c>).</summary>
    ConditionFailed,

    /// <summary><c>[ServiceRegistration]</c> on a generic type definition; use <c>[OpenGenericRegistration]</c> (<c>generic_definition</c>).</summary>
    GenericDefinition,

    /// <summary>An open generic registration for which no service type could be determined (<c>no_service_type</c>).</summary>
    NoServiceType,

    /// <summary>A decorator that does not implement the type it decorates (<c>invalid_decorator</c>).</summary>
    InvalidDecorator,

    /// <summary>A decorator whose target service has no non-keyed registration (<c>decorator_target_missing</c>).</summary>
    DecoratorTargetMissing,

    /// <summary>An explicit service type (<c>ServiceType</c>, <c>ServiceTypes</c> or the generic attribute's type argument) that the class does not implement (<c>invalid_service_type</c>).</summary>
    InvalidServiceType,

    /// <summary>The class carries both <c>[ServiceRegistration]</c> and <c>[ServiceRegistration&lt;T&gt;]</c> (or both decorator forms) (<c>ambiguous_attribute</c>).</summary>
    AmbiguousAttribute
}

/// <summary>Conversions of <see cref="DiscoverySkipReason"/>.</summary>
public static class DiscoverySkipReasons
{
    /// <summary>The <c>fs.auto_service_discovery.skip.reason</c> tag value of <paramref name="reason"/>.</summary>
    /// <param name="reason">The reason.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="reason"/> is not a defined member.</exception>
    public static string ToTag(this DiscoverySkipReason reason) => reason switch
    {
        DiscoverySkipReason.TypeExcluded => "type_excluded",
        DiscoverySkipReason.TypeNotIncluded => "type_not_included",
        DiscoverySkipReason.ProfileMismatch => "profile_mismatch",
        DiscoverySkipReason.TestExcluded => "test_excluded",
        DiscoverySkipReason.ConditionFailed => "condition_failed",
        DiscoverySkipReason.GenericDefinition => "generic_definition",
        DiscoverySkipReason.NoServiceType => "no_service_type",
        DiscoverySkipReason.InvalidDecorator => "invalid_decorator",
        DiscoverySkipReason.DecoratorTargetMissing => "decorator_target_missing",
        DiscoverySkipReason.InvalidServiceType => "invalid_service_type",
        DiscoverySkipReason.AmbiguousAttribute => "ambiguous_attribute",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null)
    };
}

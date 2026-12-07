namespace FS.AutoServiceDiscovery.Extensions.Reporting;

/// <summary>Which rule chose the service type a class was registered under.</summary>
public enum ServiceTypeRule
{
    /// <summary>Stated by the attribute: <c>ServiceType</c>, <c>ServiceTypes</c> or the type argument of the generic form.</summary>
    Explicit,

    /// <summary>A registered naming convention (<c>INamingConventionResolver</c>) picked an interface.</summary>
    NamingConvention,

    /// <summary>The interface named <c>I{ClassName}</c>.</summary>
    InterfaceNameConvention,

    /// <summary>The only (non-framework) interface of the class.</summary>
    SingleInterface,

    /// <summary>No applicable interface: the class is registered as itself.</summary>
    Self,

    /// <summary>The service came from an <c>IServiceDiscoveryPlugin</c>, which states its own service type.</summary>
    Plugin
}

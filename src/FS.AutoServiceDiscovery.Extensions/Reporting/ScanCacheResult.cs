namespace FS.AutoServiceDiscovery.Extensions.Reporting;

/// <summary>Where an assembly scan got its candidate types: a reflection scan (with or without the scan cache) or the
/// assembly's generated manifest.</summary>
public enum ScanCacheResult
{
    /// <summary>No cache configured: the assembly was scanned.</summary>
    Disabled,

    /// <summary>The candidates came from the cache.</summary>
    Hit,

    /// <summary>Not cached: the assembly was scanned and the result cached.</summary>
    Miss,

    /// <summary>
    /// The assembly has a compile-time manifest written by the package's source generator: its candidates came from
    /// the manifest, without <c>Assembly.GetTypes()</c> or reading attributes by reflection, and the scan cache was not
    /// consulted.
    /// </summary>
    Generated
}

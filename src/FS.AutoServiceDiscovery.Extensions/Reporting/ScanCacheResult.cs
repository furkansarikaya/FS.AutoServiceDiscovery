namespace FS.AutoServiceDiscovery.Extensions.Reporting;

/// <summary>How an assembly scan used the assembly scan cache.</summary>
public enum ScanCacheResult
{
    /// <summary>No cache configured: the assembly was scanned.</summary>
    Disabled,

    /// <summary>The candidates came from the cache.</summary>
    Hit,

    /// <summary>Not cached: the assembly was scanned and the result cached.</summary>
    Miss
}

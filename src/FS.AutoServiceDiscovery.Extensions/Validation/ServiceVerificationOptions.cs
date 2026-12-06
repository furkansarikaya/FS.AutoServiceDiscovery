namespace FS.AutoServiceDiscovery.Extensions.Validation;

/// <summary>Settings of <c>VerifyAutoServices</c>.</summary>
public sealed class ServiceVerificationOptions
{
    /// <summary>Whether the scope rules (<see cref="ScopeValidator"/>) are checked too. Default is true.</summary>
    public bool ValidateScopes { get; set; } = true;

    /// <summary>
    /// Types treated as registered although the collection does not contain them, e.g. services a host adds when it
    /// builds the provider (<c>typeof(IConfiguration)</c>, <c>typeof(ILogger&lt;&gt;)</c> for an open generic).
    /// </summary>
    public List<Type> AssumeAvailable { get; } = [];
}

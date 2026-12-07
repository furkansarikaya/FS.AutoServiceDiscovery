namespace FS.AutoServiceDiscovery.Extensions.Configuration;

/// <summary>Resolves the environment name conditions and the fluent <c>ConfigurationContext</c> see.</summary>
internal static class EnvironmentNames
{
    /// <summary>
    /// <paramref name="explicitName"/>, else <c>ASPNETCORE_ENVIRONMENT</c>, else <c>DOTNET_ENVIRONMENT</c>, else
    /// <c>Testing</c> or <c>Production</c> depending on <paramref name="isTestEnvironment"/>.
    /// </summary>
    public static string Resolve(string? explicitName, bool isTestEnvironment, Func<string, string?>? readVariable)
    {
        readVariable ??= Environment.GetEnvironmentVariable;
        return explicitName
               ?? readVariable("ASPNETCORE_ENVIRONMENT")
               ?? readVariable("DOTNET_ENVIRONMENT")
               ?? (isTestEnvironment ? "Testing" : "Production");
    }
}

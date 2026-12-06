using Microsoft.Extensions.Configuration;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Infrastructure;

public static class TestConfiguration
{
    public static IConfiguration From(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();
}

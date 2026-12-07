namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Conditional;

/// <summary>Anchor type used by tests to get hold of this fixture assembly.</summary>
public static class ConditionalFixture
{
    public static System.Reflection.Assembly Assembly => typeof(ConditionalFixture).Assembly;
}

public interface ICacheProvider;

[ServiceRegistration(ServiceLifetime.Singleton)]
[ConditionalService("Cache:Provider", "Redis")]
public sealed class RedisCacheProvider : ICacheProvider;

[ServiceRegistration(ServiceLifetime.Singleton)]
[ConditionalService("Cache:Provider", "Memory")]
public sealed class MemoryCacheProvider : ICacheProvider;

public interface IPremiumFeature;

/// <summary>Every condition must hold.</summary>
[ServiceRegistration(ServiceLifetime.Scoped)]
[ConditionalService("Features:Premium", "true")]
[ConditionalService("Billing:Enabled", "true")]
public sealed class PremiumFeature : IPremiumFeature;

public interface IAlwaysOn;

[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class AlwaysOnService : IAlwaysOn;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Scopes;

/// <summary>Anchor type used by tests to get hold of this fixture assembly.</summary>
public static class ScopesFixture
{
    public static System.Reflection.Assembly Assembly => typeof(ScopesFixture).Assembly;
}

public interface IRequestContext;

[ServiceRegistration(ServiceLifetime.Scoped)]
public sealed class RequestContext : IRequestContext;

public interface IReportCache;

/// <summary>Captive dependency: Singleton -> Scoped (violation).</summary>
[ServiceRegistration(ServiceLifetime.Singleton)]
public sealed class ReportCache(IRequestContext context) : IReportCache
{
    public IRequestContext Context => context;
}

public interface IFormatter;

[ServiceRegistration(ServiceLifetime.Transient)]
public sealed class Formatter : IFormatter;

public interface IExporter;

/// <summary>Singleton -> Transient (warning).</summary>
[ServiceRegistration(ServiceLifetime.Singleton)]
public sealed class Exporter(IFormatter formatter) : IExporter
{
    public IFormatter Formatter => formatter;
}

public interface ISettings;

[ServiceRegistration(ServiceLifetime.Singleton)]
public sealed class Settings : ISettings;

public interface ISettingsReader;

/// <summary>Singleton -> Singleton: fine.</summary>
[ServiceRegistration(ServiceLifetime.Singleton)]
public sealed class SettingsReader(ISettings settings) : ISettingsReader
{
    public ISettings Settings => settings;
}

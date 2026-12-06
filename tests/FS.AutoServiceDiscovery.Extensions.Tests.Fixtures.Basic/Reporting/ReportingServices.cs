namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Reporting;

public interface IReportBuilder;

[ServiceRegistration(ServiceLifetime.Transient)]
public sealed class ReportBuilder : IReportBuilder;

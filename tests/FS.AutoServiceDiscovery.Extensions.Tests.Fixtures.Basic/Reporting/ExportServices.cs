namespace FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Basic.Reporting.Export;

public interface IReportExporter;

[ServiceRegistration(ServiceLifetime.Transient)]
public sealed class ReportExporter : IReportExporter;

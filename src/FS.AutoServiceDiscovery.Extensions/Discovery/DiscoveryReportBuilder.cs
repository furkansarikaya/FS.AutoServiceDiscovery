using FS.AutoServiceDiscovery.Extensions.Reporting;
using FS.AutoServiceDiscovery.Extensions.Validation;

namespace FS.AutoServiceDiscovery.Extensions.Discovery;

/// <summary>
/// Collects the detail of one run for its <see cref="DiscoveryReport"/>. Created only when a callback is set, so a run
/// without one pays nothing. Not thread-safe (see <see cref="DiscoveryRun"/>).
/// </summary>
internal sealed class DiscoveryReportBuilder(DiscoveryOperation operation)
{
    private readonly List<ReportedRegistration> _services = [];
    private readonly List<ReportedRegistration> _duplicates = [];
    private readonly List<SkippedCandidate> _skipped = [];
    private readonly List<AppliedDecorator> _decorators = [];

    public ScopeValidationResult? ScopeValidation { get; set; }

    public void AddRegistered(DiscoveredService service, Type serviceType) => _services.Add(Reported(service, serviceType));

    public void AddDuplicate(DiscoveredService service, Type serviceType) => _duplicates.Add(Reported(service, serviceType));

    public void AddSkipped(Type type, DiscoverySkipReason reason) => _skipped.Add(new SkippedCandidate(type, reason));

    public void AddDecorator(DiscoveredDecorator decorator) =>
        _decorators.Add(new AppliedDecorator(decorator.ServiceType, decorator.DecoratorType, decorator.Order));

    public DiscoveryReport Build(TimeSpan duration, bool discoverySkipped, AssemblyScan[]? scans)
    {
        var assemblies = scans is null
            ? []
            : scans.Select(s => new ScannedAssembly(s.Assembly, s.Cache, s.ScanDuration)).ToArray<ScannedAssembly>();
        return new DiscoveryReport(operation, duration, discoverySkipped, assemblies, _services.ToArray(), _duplicates.ToArray(),
            _skipped.ToArray(), _decorators.ToArray(), ScopeValidation);
    }

    private static ReportedRegistration Reported(DiscoveredService service, Type serviceType) =>
        new(serviceType, service.ImplementationType, service.Lifetime, service.ServiceKey, service.Rule, service.Order);
}

using System.Diagnostics;
using System.Diagnostics.Metrics;
using FS.AutoServiceDiscovery.Extensions.Configuration;
using FS.AutoServiceDiscovery.Extensions.Diagnostics;
using FS.AutoServiceDiscovery.Extensions.Reporting;
using Microsoft.Extensions.Logging;
using static FS.AutoServiceDiscovery.Extensions.Diagnostics.AutoServiceDiscoveryInstrumentation;

namespace FS.AutoServiceDiscovery.Extensions.Discovery;

/// <summary>
/// State of one discovery run: its clock, logger and instruments, the <c>discover</c> span, and the counts reported on
/// the span when the run ends. Not thread-safe: only the assembly scan runs in parallel, and it does not touch the counts.
/// </summary>
internal sealed class DiscoveryRun
{
    private readonly Activity? _activity;
    private readonly long _start;

    private DiscoveryRun(string operation, AutoServiceOptions options, int assemblyCount, ILogger logger, IMeterFactory? fallbackMeterFactory)
    {
        Operation = operation;
        if (options.OnDiscoveryCompleted is not null)
            Report = new DiscoveryReportBuilder(operation == Register ? DiscoveryOperation.Register : DiscoveryOperation.Discover);
        Logger = logger;
        TimeProvider = options.TimeProvider;
        Instruments = For(options.MeterFactory ?? fallbackMeterFactory);
        _activity = StartSpan(DiscoverSpan);
        if (_activity is { IsAllDataRequested: true })
        {
            _activity.SetTag(OperationTag, operation);
            _activity.SetTag(AssemblyCountTag, assemblyCount);
        }

        _start = TimeProvider.GetTimestamp();
    }

    /// <summary><see cref="AutoServiceDiscoveryInstrumentation.Register"/> or <see cref="AutoServiceDiscoveryInstrumentation.Discover"/>.</summary>
    public string Operation { get; }

    public ILogger Logger { get; }

    public TimeProvider TimeProvider { get; }

    public AutoServiceDiscoveryInstrumentation Instruments { get; }

    /// <summary>Parent for the run's child spans (default when the run has no span: the current span is used).</summary>
    public ActivityContext SpanContext => _activity?.Context ?? default;

    /// <summary>Collects the detail for <c>AutoServiceOptions.OnDiscoveryCompleted</c>; null when no callback is set.</summary>
    public DiscoveryReportBuilder? Report { get; }

    public int Discovered { get; set; }

    public int Skipped { get; private set; }

    public int Registered { get; set; }

    public int DecoratorsApplied { get; set; }

    /// <summary>Starts a run and its <c>discover</c> span.</summary>
    /// <param name="operation"><see cref="AutoServiceDiscoveryInstrumentation.Register"/> or <see cref="AutoServiceDiscoveryInstrumentation.Discover"/>.</param>
    /// <param name="options">Supplies the clock and the meter factory.</param>
    /// <param name="assemblyCount">Number of assemblies to scan.</param>
    /// <param name="logger">Logger for the run.</param>
    /// <param name="fallbackMeterFactory">Meter factory used when the options have none.</param>
    public static DiscoveryRun Start(string operation, AutoServiceOptions options, int assemblyCount, ILogger logger,
        IMeterFactory? fallbackMeterFactory = null) => new(operation, options, assemblyCount, logger, fallbackMeterFactory);

    /// <summary>Counts <paramref name="type"/> as left out of registration and records it with <paramref name="reason"/>.</summary>
    public void Skip(Type type, DiscoverySkipReason reason)
    {
        Skipped++;
        Report?.AddSkipped(type, reason);
        Instruments.RecordSkipped(reason.ToTag());
    }

    /// <summary>Ends the span with the counts and the outcome, records the duration, and returns it.</summary>
    public TimeSpan Complete(string outcome, Exception? exception = null)
    {
        var elapsed = TimeProvider.GetElapsedTime(_start);
        if (_activity is { IsAllDataRequested: true })
        {
            _activity.SetTag(DiscoveredCountTag, Discovered);
            _activity.SetTag(SkippedCountTag, Skipped);
            if (Operation == Register)
            {
                _activity.SetTag(RegisteredCountTag, Registered);
                _activity.SetTag(DecoratorCountTag, DecoratorsApplied);
            }
        }

        EndSpan(_activity, outcome, exception);
        RecordOutcome(Instruments.DiscoveryDuration, elapsed, OperationTag, Operation, outcome, exception);
        return elapsed;
    }
}

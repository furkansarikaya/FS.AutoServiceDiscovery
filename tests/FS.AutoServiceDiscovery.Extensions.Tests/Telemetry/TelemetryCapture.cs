using System.Diagnostics;
using System.Diagnostics.Metrics;
using FS.AutoServiceDiscovery.Extensions.Diagnostics;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Telemetry;

/// <summary>A measurement recorded by a discovery instrument.</summary>
public sealed record CapturedMeasurement(string Instrument, string? Unit, double Value, IReadOnlyDictionary<string, object?> Tags);

/// <summary><see cref="IMeterFactory"/> that creates fresh meters scoped to itself, so a listener can pick exactly its meters.</summary>
public sealed class TestMeterFactory : IMeterFactory
{
    private readonly List<Meter> _meters = [];

    public IReadOnlyList<Meter> Meters
    {
        get { lock (_meters) return _meters.ToArray(); }
    }

    public Meter Create(MeterOptions options)
    {
        var meter = new Meter(new MeterOptions(options.Name) { Version = options.Version, Tags = options.Tags, Scope = this });
        lock (_meters) _meters.Add(meter);
        return meter;
    }

    public void Dispose()
    {
        foreach (var meter in Meters) meter.Dispose();
    }
}

/// <summary>
/// Captures the discovery spans and metrics of one test. Listeners are process-global and tests run in parallel, so:
/// spans are sampled only within a trace this capture starts (a parent <see cref="Activity"/> made current for the
/// test; every other trace gets <see cref="ActivitySamplingResult.None"/>), and only measurements of the meters created by
/// <see cref="Meters"/> are kept. Pass <see cref="Meters"/> as <c>AutoServiceOptions.MeterFactory</c> (or register it).
/// </summary>
public sealed class TelemetryCapture : IDisposable
{
    private readonly Activity _parent;
    private readonly ActivityListener _activityListener;
    private readonly MeterListener _meterListener;
    private readonly List<Activity> _activities = [];
    private readonly List<CapturedMeasurement> _measurements = [];

    public TelemetryCapture(ActivitySamplingResult sampling = ActivitySamplingResult.AllDataAndRecorded)
    {
        _parent = new Activity("telemetry-test").Start();
        var traceId = _parent.TraceId;

        _activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == AutoServiceDiscoveryTelemetry.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> options) =>
                options.TraceId == traceId ? sampling : ActivitySamplingResult.None,
            ActivityStopped = activity =>
            {
                if (activity.TraceId != traceId) return;
                lock (_activities) _activities.Add(activity);
            }
        };
        ActivitySource.AddActivityListener(_activityListener);

        _meterListener = new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (ReferenceEquals(instrument.Meter.Scope, Meters)) listener.EnableMeasurementEvents(instrument);
            }
        };
        _meterListener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument, value, tags));
        _meterListener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Record(instrument, value, tags));
        _meterListener.Start();
    }

    public TestMeterFactory Meters { get; } = new();

    /// <summary>The test's root span: discovery spans started by the test are its children.</summary>
    public Activity Parent => _parent;

    public IReadOnlyList<Activity> Activities
    {
        get { lock (_activities) return _activities.ToArray(); }
    }

    public IReadOnlyList<CapturedMeasurement> Measurements
    {
        get { lock (_measurements) return _measurements.ToArray(); }
    }

    public IReadOnlyList<CapturedMeasurement> MeasurementsOf(string instrument) =>
        Measurements.Where(m => m.Instrument == instrument).ToArray();

    public Activity Span(string name) => Assert.Single(Activities, a => a.DisplayName == name);

    public void Dispose()
    {
        _parent.Stop();
        _activityListener.Dispose();
        _meterListener.Dispose();
        Meters.Dispose();
    }

    private void Record(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var tagMap = new Dictionary<string, object?>();
        foreach (var tag in tags) tagMap[tag.Key] = tag.Value;
        lock (_measurements) _measurements.Add(new CapturedMeasurement(instrument.Name, instrument.Unit, value, tagMap));
    }
}

using System.Diagnostics;

namespace FS.AutoServiceDiscovery.Extensions.Diagnostics;

/// <summary>The <c>plugin {PluginName}</c> span and <c>plugin.duration</c> measurement of one plugin execution.</summary>
internal readonly struct PluginExecutionTelemetry
{
    private readonly AutoServiceDiscoveryInstrumentation _instruments;
    private readonly TimeProvider _timeProvider;
    private readonly string _pluginName;
    private readonly Activity? _activity;
    private readonly long _start;

    private PluginExecutionTelemetry(AutoServiceDiscoveryInstrumentation instruments, TimeProvider timeProvider, string pluginName,
        ActivityContext parent)
    {
        _instruments = instruments;
        _timeProvider = timeProvider;
        _pluginName = pluginName;
        if (AutoServiceDiscoveryInstrumentation.Source.HasListeners())
        {
            _activity = AutoServiceDiscoveryInstrumentation.StartSpan("plugin " + pluginName, parent);
            if (_activity is { IsAllDataRequested: true })
                _activity.SetTag(AutoServiceDiscoveryInstrumentation.PluginNameTag, pluginName);
        }

        _start = timeProvider.GetTimestamp();
    }

    /// <summary>Starts timing a plugin; the span is a child of <paramref name="parent"/> (default: the current span).</summary>
    public static PluginExecutionTelemetry Start(AutoServiceDiscoveryInstrumentation instruments, TimeProvider timeProvider,
        string pluginName, ActivityContext parent = default) => new(instruments, timeProvider, pluginName, parent);

    /// <summary>Ends the span, records the duration and returns it.</summary>
    public TimeSpan End(string outcome, int discoveredCount, Exception? exception = null)
    {
        var elapsed = _timeProvider.GetElapsedTime(_start);
        if (_activity is { IsAllDataRequested: true })
            _activity.SetTag(AutoServiceDiscoveryInstrumentation.DiscoveredCountTag, discoveredCount);
        AutoServiceDiscoveryInstrumentation.EndSpan(_activity, outcome, exception);
        _instruments.RecordPlugin(elapsed, _pluginName, outcome, exception);
        return elapsed;
    }
}

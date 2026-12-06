using System.Diagnostics;
using FS.AutoServiceDiscovery.Extensions.Diagnostics;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Discovery;

/// <summary>
/// Discovery spans. An <see cref="ActivityListener"/> is process-wide, so these tests run alone and only look at
/// spans started on the test's own thread.
/// </summary>
[Collection(ProcessWideStateCollection.Name)]
public sealed class TracingTests
{
    [Theory, BothPaths]
    public void Discovery_is_traced_with_the_assembly_count(DiscoveryPath path)
    {
        var testThread = Environment.CurrentManagedThreadId;
        var spans = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == AutoServiceDiscoveryMetrics.ActivitySource.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (Environment.CurrentManagedThreadId == testThread) spans.Add(activity);
            }
        };
        ActivitySource.AddActivityListener(listener);

        new ServiceCollection().AddAutoServices(path, Fixture.Basic);

        var span = Assert.Single(spans);
        Assert.Equal(1, span.GetTagItem("assembly.count"));
        Assert.NotNull(span.GetTagItem("services.registered"));
    }
}

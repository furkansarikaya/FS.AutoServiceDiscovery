using System.Diagnostics.CodeAnalysis;
using FS.AutoServiceDiscovery.Extensions.Caching;
using Microsoft.Extensions.Time.Testing;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Infrastructure;

/// <summary>Fake clocks for exact, repeatable durations: time moves only when a test (or a test double) advances it.</summary>
public static class TestClock
{
    public static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static FakeTimeProvider Create() => new(Start);
}

/// <summary>
/// Scan cache that never hits but moves the clock forward on every lookup, so an assembly scan "takes"
/// exactly <paramref name="scanTime"/>.
/// </summary>
public sealed class ClockAdvancingCache(FakeTimeProvider clock, TimeSpan scanTime) : IAssemblyScanCache
{
    public bool TryGetCachedResults(Assembly assembly, [NotNullWhen(true)] out IReadOnlyList<Type>? candidateTypes)
    {
        clock.Advance(scanTime);
        candidateTypes = null;
        return false;
    }

    public void CacheResults(Assembly assembly, IReadOnlyList<Type> candidateTypes)
    {
    }

    public void ClearCache()
    {
    }

    public CacheStatistics GetStatistics() => new();
}

using FS.AutoServiceDiscovery.Extensions.Architecture.Conventions;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Conventions;

public sealed class NamingConventionTests
{
    // ── StandardInterfacePrefixConvention ──

    [Fact]
    public void Standard_convention_finds_the_interface_named_after_the_class()
    {
        var convention = new StandardInterfacePrefixConvention();

        Assert.Equal("Standard Interface Prefix (I{ClassName})", convention.Name);
        Assert.Equal(10, convention.Priority);
        Assert.Equal(typeof(IOrderService), convention.ResolveServiceType(typeof(OrderService), [typeof(IAudited), typeof(IOrderService)]));
        Assert.Null(convention.ResolveServiceType(typeof(OrderService), [typeof(IAudited)]));
    }

    [Fact]
    public void Standard_convention_ignores_generic_arity()
    {
        var convention = new StandardInterfacePrefixConvention();

        Assert.Equal(typeof(IStore<>), convention.ResolveServiceType(typeof(Store<>), [typeof(IStore<>)]));
        Assert.Equal(typeof(IStore<int>), convention.ResolveServiceType(typeof(Store<int>), [typeof(IStore<int>)]));
    }

    [Fact]
    public void Standard_convention_applies_only_to_concrete_classes_with_interfaces()
    {
        var convention = new StandardInterfacePrefixConvention();

        Assert.True(convention.CanApplyTo(typeof(OrderService)));
        Assert.False(convention.CanApplyTo(typeof(NoInterfaces)));
        Assert.False(convention.CanApplyTo(typeof(AbstractOrderService)));
        Assert.False(convention.CanApplyTo(typeof(IOrderService)));
    }

    // ── NamingConventionResolver ──

    [Fact]
    public void Resolver_consults_conventions_by_priority_and_returns_the_first_result()
    {
        var late = new FixedConvention("late", 20, typeof(IAudited));
        var early = new FixedConvention("early", 5, typeof(IOrderService));
        var resolver = new NamingConventionResolver([late, early]);

        var resolved = resolver.ResolveServiceType(typeof(OrderService), [typeof(IOrderService), typeof(IAudited)]);

        Assert.Equal(typeof(IOrderService), resolved);
        Assert.Equal(["early", "late"], resolver.GetRegisteredConventions().Select(c => c.Name));
        Assert.Equal(1, early.ResolveCalls);
        Assert.Equal(0, late.ResolveCalls);
    }

    [Fact]
    public void Resolver_skips_conventions_that_do_not_apply_return_null_or_throw()
    {
        var notApplicable = new FixedConvention("n/a", 1, typeof(IAudited)) { Applies = false };
        var nothing = new FixedConvention("nothing", 2, null);
        var throws = new FixedConvention("throws", 3, null) { Throws = true };
        var fallback = new FixedConvention("fallback", 4, typeof(IOrderService));
        var resolver = new NamingConventionResolver([fallback, throws, nothing, notApplicable]);

        var resolved = resolver.ResolveServiceType(typeof(OrderService), [typeof(IOrderService)]);

        Assert.Equal(typeof(IOrderService), resolved);
        Assert.Equal(0, notApplicable.ResolveCalls);
        Assert.Equal(1, nothing.ResolveCalls);
        Assert.Equal(1, throws.ResolveCalls);
    }

    [Fact]
    public void Resolver_returns_null_when_no_convention_resolves()
    {
        var resolver = new NamingConventionResolver([new FixedConvention("nothing", 1, null)]);

        Assert.Null(resolver.ResolveServiceType(typeof(OrderService), []));

        var statistics = resolver.GetStatistics();
        Assert.Equal(1, statistics.TotalResolutionAttempts);
        Assert.Equal(0, statistics.SuccessfulResolutions);
        Assert.Equal(1, statistics.FailedResolutions);
        Assert.Equal(0, statistics.SuccessRate);
    }

    [Fact]
    public void Resolver_caches_results_per_implementation_type()
    {
        var convention = new FixedConvention("c", 1, typeof(IOrderService));
        var failing = new NamingConventionResolver([new FixedConvention("none", 1, null)]);
        var resolver = new NamingConventionResolver([convention]);

        resolver.ResolveServiceType(typeof(OrderService), [typeof(IOrderService)]);
        resolver.ResolveServiceType(typeof(OrderService), [typeof(IOrderService)]);
        failing.ResolveServiceType(typeof(OrderService), []);
        failing.ResolveServiceType(typeof(OrderService), []);

        Assert.Equal(1, convention.ResolveCalls);
        Assert.Equal(1, resolver.CacheSize);
        Assert.Equal((2L, 2L, 0L), (resolver.GetStatistics().TotalResolutionAttempts, resolver.GetStatistics().SuccessfulResolutions,
            resolver.GetStatistics().FailedResolutions));
        Assert.Equal(2, failing.GetStatistics().FailedResolutions);

        resolver.ClearCache();
        Assert.Equal(0, resolver.CacheSize);
        resolver.ResolveServiceType(typeof(OrderService), [typeof(IOrderService)]);
        Assert.Equal(2, convention.ResolveCalls);
    }

    [Fact]
    public void Resolver_statistics_track_each_convention()
    {
        var first = new FixedConvention("first", 1, null);
        var second = new FixedConvention("second", 2, typeof(IOrderService));
        var resolver = new NamingConventionResolver([first, second]);

        resolver.ResolveServiceType(typeof(OrderService), [typeof(IOrderService)]);
        resolver.ResolveServiceType(typeof(Store<int>), [typeof(IStore<int>)]);

        var statistics = resolver.GetStatistics();
        Assert.Equal(100, statistics.SuccessRate);
        Assert.Equal("second", statistics.MostSuccessfulConvention);
        Assert.Equal(2, statistics.ConventionMetrics["first"].ConsultationCount);
        Assert.Equal(0, statistics.ConventionMetrics["first"].SuccessfulResolutions);
        Assert.Equal(0, statistics.ConventionMetrics["first"].SuccessRate);
        Assert.Equal(2, statistics.ConventionMetrics["second"].SuccessfulResolutions);
        Assert.Equal(100, statistics.ConventionMetrics["second"].SuccessRate);
        Assert.True(statistics.ConventionMetrics["second"].AverageExecutionTimeMs >= 0);
    }

    [Fact]
    public void Empty_statistics()
    {
        var statistics = new NamingConventionResolver([]).GetStatistics();

        Assert.Equal(0, statistics.SuccessRate);
        Assert.Null(statistics.MostSuccessfulConvention);
        Assert.Equal(0, new ConventionPerformanceMetrics().SuccessRate);
        Assert.Equal(0, new ConventionPerformanceMetrics().AverageExecutionTimeMs);
    }

    [Fact]
    public void Resolver_with_the_standard_convention()
    {
        var resolver = new NamingConventionResolver([new StandardInterfacePrefixConvention()]);

        Assert.Equal(typeof(IOrderService), resolver.ResolveServiceType(typeof(OrderService), typeof(OrderService).GetInterfaces()));
        Assert.Null(resolver.ResolveServiceType(typeof(NoInterfaces), []));
    }

    public interface IOrderService;

    public interface IAudited;

    public sealed class OrderService : IOrderService, IAudited;

    public abstract class AbstractOrderService : IOrderService;

    public sealed class NoInterfaces;

    public interface IStore<T>;

    public sealed class Store<T> : IStore<T>;

    private sealed class FixedConvention(string name, int priority, Type? result) : INamingConvention
    {
        public string Name => name;

        public int Priority => priority;

        public bool Applies { get; init; } = true;

        public bool Throws { get; init; }

        public int ResolveCalls { get; private set; }

        public bool CanApplyTo(Type implementationType) => Applies;

        public Type? ResolveServiceType(Type implementationType, IEnumerable<Type> availableInterfaces)
        {
            ResolveCalls++;
            if (Throws) throw new InvalidOperationException("convention failure");
            return result;
        }
    }

    [Fact]
    public void Resolution_cache_tells_apart_types_with_the_same_name()
    {
        var context = new System.Runtime.Loader.AssemblyLoadContext("resolver-cache", isCollectible: true);
        try
        {
            var copy = context.LoadFromAssemblyPath(Fixture.Basic.Location).GetType(typeof(Fixtures.Basic.AmbiguousService).FullName!, throwOnError: true)!;
            var resolver = new NamingConventionResolver([new FirstListedInterface()]);

            var original = resolver.ResolveServiceType(typeof(Fixtures.Basic.AmbiguousService), typeof(Fixtures.Basic.AmbiguousService).GetInterfaces());
            var fromCopy = resolver.ResolveServiceType(copy, copy.GetInterfaces());

            Assert.Same(Fixture.Basic, original!.Assembly);
            Assert.Same(copy.Assembly, fromCopy!.Assembly);
            Assert.True(fromCopy.IsAssignableFrom(copy));
        }
        finally
        {
            context.Unload();
        }
    }

    private sealed class FirstListedInterface : INamingConvention
    {
        public string Name => "first listed";

        public int Priority => 1;

        public bool CanApplyTo(Type implementationType) => true;

        public Type? ResolveServiceType(Type implementationType, IEnumerable<Type> availableInterfaces) =>
            availableInterfaces.OrderBy(i => i.Name, StringComparer.Ordinal).First();
    }
}

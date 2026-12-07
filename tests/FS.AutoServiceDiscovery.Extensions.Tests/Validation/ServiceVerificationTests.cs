using FS.AutoServiceDiscovery.Extensions.DependencyInjection;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.GenericAttributes;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Scopes;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Verification;
using FS.AutoServiceDiscovery.Extensions.Validation;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Validation;

/// <c>VerifyAutoServices</c>: constructor satisfiability and scope rules without building a provider.
public sealed class ServiceVerificationTests
{
    public interface IA;

    public interface IB;

    public interface IC;

    public sealed class A : IA;

    public sealed class NeedsA(IA a) : IB
    {
        public IA Dependency => a;
    }

    public sealed class NeedsAandC(IA a, IC c) : IB
    {
        public IA First => a;

        public IC Second => c;
    }

    public sealed class OptionalA(IA? a = null) : IB
    {
        public IA? Dependency => a;
    }

    public sealed class Enumerates(IEnumerable<IA> all) : IB
    {
        public IEnumerable<IA> All => all;
    }

    public sealed class NeedsKeyedA([FromKeyedServices("k")] IA a) : IB
    {
        public IA Dependency => a;
    }

    public sealed class NeedsKeyAware([ServiceKey] string key) : IB
    {
        public string Key => key;
    }

    public abstract class AbstractB : IB;

    public sealed class PrivateConstructor : IB
    {
        private PrivateConstructor()
        {
        }
    }

    public sealed class TwoConstructors : IB
    {
        public TwoConstructors(IA a, IC c)
        {
            _ = (a, c);
        }

        public TwoConstructors(IA a)
        {
            _ = a;
        }
    }

    public sealed class BothUnsatisfiable : IB
    {
        public BothUnsatisfiable(IA a, IC c, IEnumerable<IC> d)
        {
            _ = (a, c, d);
        }

        public BothUnsatisfiable(IC c)
        {
            _ = c;
        }
    }

    public readonly struct StructB : IB;

    public interface IGeneric<T>;

    public sealed class Generic<T> : IGeneric<T>;

    public sealed class NeedsClosedGeneric(IGeneric<string> value) : IB
    {
        public IGeneric<string> Value => value;
    }

    public sealed class OpenConsumer<T>(IGeneric<T> value, T? own = default) : IGeneric<int>
    {
        public IGeneric<T> Value => value;

        public T? Own => own;
    }

    public sealed class UsesTypeParameter<T>(T value) : IGeneric<T>
    {
        public T Value => value;
    }

    public sealed class Decorator(IB inner, IC other) : IB
    {
        public IB Inner => inner;

        public IC Other => other;
    }

    private static ServiceCollection WithA()
    {
        var services = new ServiceCollection();
        services.AddScoped<IA, A>();
        return services;
    }

    private static ServiceVerificationError Single(ServiceVerificationResult result) => Assert.Single(result.Errors);

    // ── Satisfied ──

    [Fact]
    public void A_complete_scanned_graph_is_valid_and_the_container_agrees()
    {
        var services = new ServiceCollection().AddAutoServices(Fixture.Verification);

        var result = services.VerifyAutoServices();

        Assert.True(result.IsValid, result.GenerateTextReport());
        Assert.Empty(result.Errors);
        Assert.True(result.VerifiedCount >= 7);
        result.ThrowIfInvalid();
        using var provider = services.BuildStrict();
        using var scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IShipper>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IAuditTrail>());
        Assert.Equal("aware", scope.ServiceProvider.GetRequiredKeyedService<IKeyAware>("aware") is KeyAware aware ? aware.Key : null);
    }

    [Fact]
    public void Shared_instances_forwards_and_generic_attributes_verify()
    {
        var result = new ServiceCollection().AddAutoServices(Fixture.GenericAttributes).VerifyAutoServices();

        Assert.True(result.IsValid, result.GenerateTextReport());
    }

    [Fact]
    public void Empty_collection_is_valid()
    {
        var result = new ServiceCollection().VerifyAutoServices();

        Assert.True(result.IsValid);
        Assert.Equal(0, result.VerifiedCount);
        Assert.NotNull(result.ScopeValidation);
    }

    [Fact]
    public void Satisfied_dependency_is_valid()
    {
        var services = WithA();
        services.AddScoped<IB, NeedsA>();

        Assert.True(services.VerifyAutoServices().IsValid);
    }

    [Fact]
    public void Optional_parameters_do_not_need_a_registration()
    {
        var services = new ServiceCollection();
        services.AddScoped<IB, OptionalA>();

        Assert.True(services.VerifyAutoServices().IsValid);
    }

    [Fact]
    public void Enumerable_parameters_are_satisfied_without_registrations()
    {
        var services = new ServiceCollection();
        services.AddScoped<IB, Enumerates>();

        Assert.True(services.VerifyAutoServices().IsValid);
    }

    [Fact]
    public void Container_services_and_struct_implementations_are_fine()
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IB), typeof(StructB));
        services.AddScoped<IA>(_ => new A());

        Assert.True(services.VerifyAutoServices().IsValid);
    }

    [Fact]
    public void A_satisfiable_constructor_is_enough()
    {
        var services = WithA();
        services.AddScoped<IB, TwoConstructors>();

        Assert.True(services.VerifyAutoServices().IsValid);
    }

    // ── Missing ──

    [Fact]
    public void Missing_dependency_reports_consumer_dependency_and_parameter()
    {
        var services = new ServiceCollection();
        services.AddScoped<IB, NeedsA>();

        var result = services.VerifyAutoServices();

        Assert.False(result.IsValid);
        var error = Single(result);
        Assert.Equal(typeof(NeedsA), error.ConsumerType);
        Assert.Equal(typeof(IB), error.ServiceType);
        Assert.Equal(typeof(IA), error.MissingDependency);
        Assert.Equal("a", error.ParameterName);
        Assert.Null(error.ServiceKey);
        Assert.Null(error.MissingDependencyKey);
        Assert.Contains("'NeedsA' (registered as 'IB') needs 'IA' for parameter 'a', which is not registered.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_missing_parameter_of_the_best_constructor_is_reported()
    {
        var services = new ServiceCollection();
        services.AddScoped<IB, NeedsAandC>();

        var result = services.VerifyAutoServices();

        Assert.Equal([typeof(IA), typeof(IC)], result.Errors.Select(e => e.MissingDependency));
    }

    [Fact]
    public void The_constructor_missing_the_least_is_reported()
    {
        var services = new ServiceCollection();
        services.AddScoped<IB, TwoConstructors>();
        var both = new ServiceCollection();
        both.AddScoped<IB, BothUnsatisfiable>();

        var result = services.VerifyAutoServices();
        var bestOf = both.VerifyAutoServices();

        Assert.Equal([typeof(IA)], result.Errors.Select(e => e.MissingDependency)); // (IA) misses one, (IA, IC) two
        Assert.Equal([typeof(IC)], bestOf.Errors.Select(e => e.MissingDependency)); // (IC) misses one, the other two
    }

    [Fact]
    public void Same_implementation_under_several_service_types_is_reported_once()
    {
        var services = new ServiceCollection();
        services.AddScoped<IB, NeedsA>();
        services.AddScoped<NeedsA>();

        Assert.Single(services.VerifyAutoServices().Errors);
    }

    [Fact]
    public void Abstract_and_constructorless_implementations_are_errors()
    {
        var abstractB = new ServiceCollection();
        abstractB.AddScoped(typeof(IB), typeof(AbstractB));
        var privateB = new ServiceCollection();
        privateB.AddScoped(typeof(IB), typeof(PrivateConstructor));

        var abstractError = Single(abstractB.VerifyAutoServices());
        var privateError = Single(privateB.VerifyAutoServices());

        Assert.Contains("abstract", abstractError.Message, StringComparison.Ordinal);
        Assert.Null(abstractError.MissingDependency);
        Assert.Null(abstractError.ParameterName);
        Assert.Contains("no public constructor", privateError.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Factories_and_instances_are_opaque_but_count_as_available()
    {
        var services = new ServiceCollection();
        services.AddScoped<IA>(_ => throw new InvalidOperationException("never called"));
        services.AddSingleton<IC>(new CImpl());
        services.AddScoped<IB, NeedsAandC>();

        var result = services.VerifyAutoServices();

        Assert.True(result.IsValid);
        Assert.Equal(1, result.VerifiedCount);
    }

    private sealed class CImpl : IC;

    // ── Keyed ──

    [Fact]
    public void Keyed_dependency_needs_the_key()
    {
        var present = new ServiceCollection();
        present.AddKeyedScoped<IA, A>("k");
        present.AddScoped<IB, NeedsKeyedA>();
        var wrongKey = new ServiceCollection();
        wrongKey.AddKeyedScoped<IA, A>("other");
        wrongKey.AddScoped<IB, NeedsKeyedA>();
        var nonKeyedOnly = WithA();
        nonKeyedOnly.AddScoped<IB, NeedsKeyedA>();

        Assert.True(present.VerifyAutoServices().IsValid);
        var error = Single(wrongKey.VerifyAutoServices());
        Assert.Equal("k", error.MissingDependencyKey);
        Assert.Equal(typeof(IA), error.MissingDependency);
        Assert.Contains("with key 'k'", error.Message, StringComparison.Ordinal);
        Assert.Single(nonKeyedOnly.VerifyAutoServices().Errors);
    }

    [Fact]
    public void Any_key_registration_satisfies_every_key()
    {
        var services = new ServiceCollection();
        services.AddKeyedScoped<IA, A>(KeyedService.AnyKey);
        services.AddScoped<IB, NeedsKeyedA>();

        Assert.True(services.VerifyAutoServices().IsValid);
    }

    [Fact]
    public void Keyed_dependency_is_not_satisfied_by_a_non_keyed_parameter()
    {
        var services = new ServiceCollection();
        services.AddKeyedScoped<IA, A>("k");
        services.AddScoped<IB, NeedsA>();

        Assert.Equal(typeof(IA), Single(services.VerifyAutoServices()).MissingDependency);
    }

    [Fact]
    public void Keyed_consumers_are_verified_and_report_their_key()
    {
        var services = new ServiceCollection();
        services.AddKeyedScoped<IB, NeedsA>("consumer");

        var error = Single(services.VerifyAutoServices());

        Assert.Equal("consumer", error.ServiceKey);
        Assert.Contains("key 'consumer'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Service_key_parameter_needs_a_keyed_registration()
    {
        var keyed = new ServiceCollection();
        keyed.AddKeyedScoped<IB, NeedsKeyAware>("k");
        var plain = new ServiceCollection();
        plain.AddScoped<IB, NeedsKeyAware>();

        Assert.True(keyed.VerifyAutoServices().IsValid);
        Assert.Equal("key", Single(plain.VerifyAutoServices()).ParameterName);
    }

    // ── Generics ──

    [Fact]
    public void Closed_generic_dependency_is_satisfied_by_the_open_generic_registration()
    {
        var open = new ServiceCollection();
        open.AddScoped(typeof(IGeneric<>), typeof(Generic<>));
        open.AddScoped<IB, NeedsClosedGeneric>();
        var closed = new ServiceCollection();
        closed.AddScoped<IGeneric<string>, Generic<string>>();
        closed.AddScoped<IB, NeedsClosedGeneric>();
        var none = new ServiceCollection();
        none.AddScoped<IB, NeedsClosedGeneric>();

        Assert.True(open.VerifyAutoServices().IsValid);
        Assert.True(closed.VerifyAutoServices().IsValid);
        Assert.Equal(typeof(IGeneric<string>), Single(none.VerifyAutoServices()).MissingDependency);
    }

    [Fact]
    public void Closed_generic_keyed_dependency_is_satisfied_by_an_open_generic_keyed_registration()
    {
        var services = new ServiceCollection();
        services.AddKeyedScoped(typeof(IGeneric<>), "g", typeof(Generic<>));
        services.AddScoped<IB, NeedsKeyedGeneric>();

        Assert.True(services.VerifyAutoServices().IsValid);
    }

    public sealed class NeedsKeyedGeneric([FromKeyedServices("g")] IGeneric<string> value) : IB
    {
        public IGeneric<string> Value => value;
    }

    [Fact]
    public void Open_generic_implementations_are_verified_against_their_open_dependencies()
    {
        var satisfied = new ServiceCollection();
        satisfied.AddScoped(typeof(IGeneric<>), typeof(Generic<>));
        satisfied.AddScoped(typeof(IGeneric<int>), typeof(OpenConsumer<>));
        var missing = new ServiceCollection();
        missing.AddScoped(typeof(IGeneric<int>), typeof(OpenConsumer<>));
        var typeParameter = new ServiceCollection();
        typeParameter.AddScoped(typeof(IGeneric<>), typeof(UsesTypeParameter<>));

        Assert.True(satisfied.VerifyAutoServices().IsValid);
        Assert.Contains("IGeneric<T>", Single(missing.VerifyAutoServices()).Message, StringComparison.Ordinal);
        Assert.True(typeParameter.VerifyAutoServices().IsValid);
    }

    // ── Decorators ──

    [Fact]
    public void Decorators_are_verified_without_the_wrapped_parameter()
    {
        var missing = WithA();
        missing.AddScoped<IB, NeedsA>();
        var satisfied = WithA();
        satisfied.AddScoped<IB, NeedsA>();
        satisfied.AddScoped<IC, CImpl>();

        Decorate(missing);
        Decorate(satisfied);

        var error = Single(missing.VerifyAutoServices());
        Assert.Equal(typeof(Decorator), error.ConsumerType);
        Assert.Equal(typeof(IC), error.MissingDependency);
        Assert.True(satisfied.VerifyAutoServices().IsValid);
    }

    private static void Decorate(ServiceCollection services)
    {
        var inner = services.Single(d => d.ServiceType == typeof(IB));
        var factory = new Extensions.Discovery.DecoratedServiceFactory(typeof(Decorator), inner);
        services[services.IndexOf(inner)] = new ServiceDescriptor(typeof(IB), factory.Create, inner.Lifetime);
    }

    // ── Assumptions and scopes ──

    [Fact]
    public void Assumed_types_count_as_registered()
    {
        var services = new ServiceCollection();
        services.AddScoped<IB, NeedsAandC>();
        services.AddScoped<IGeneric<int>, Generic<int>>();

        var result = services.VerifyAutoServices(o => o.AssumeAvailable.AddRange([typeof(IA), typeof(IC)]));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Assumed_open_generics_count_for_closed_dependencies()
    {
        var services = new ServiceCollection();
        services.AddScoped<IB, NeedsClosedGeneric>();

        Assert.True(services.VerifyAutoServices(o => o.AssumeAvailable.Add(typeof(IGeneric<>))).IsValid);
    }

    [Fact]
    public void Scope_violations_make_the_result_invalid_and_warnings_do_not()
    {
        var services = new ServiceCollection().AddAutoServices(Fixture.Scopes);

        var result = services.VerifyAutoServices();

        Assert.False(result.IsValid);
        Assert.Empty(result.Errors);
        Assert.Contains(result.ScopeValidation!.Violations, v => v.ConsumerType == typeof(ReportCache));
        Assert.Contains(result.ScopeValidation.Warnings, w => w.ConsumerType == typeof(Exporter));
        var ex = Assert.Throws<InvalidOperationException>(result.ThrowIfInvalid);
        Assert.Contains("Captive dependency", ex.Message, StringComparison.Ordinal);
        Assert.Contains("(warning) Potential memory leak", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Scope_validation_can_be_turned_off()
    {
        var result = new ServiceCollection().AddAutoServices(Fixture.Scopes).VerifyAutoServices(o => o.ValidateScopes = false);

        Assert.True(result.IsValid);
        Assert.Null(result.ScopeValidation);
        Assert.Contains("0 scope violations", result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Scope_warnings_alone_are_valid()
    {
        var services = new ServiceCollection();
        services.AddTransient<IA, A>();
        services.AddSingleton<IB, NeedsA>();

        var result = services.VerifyAutoServices();

        Assert.True(result.IsValid);
        Assert.Single(result.ScopeValidation!.Warnings);
    }

    // ── Result ──

    [Fact]
    public void ThrowIfInvalid_lists_every_error_and_text_report_matches()
    {
        var services = new ServiceCollection();
        services.AddScoped<IB, NeedsAandC>();

        var result = services.VerifyAutoServices();

        var ex = Assert.Throws<InvalidOperationException>(result.ThrowIfInvalid);
        Assert.Equal(result.GenerateTextReport(), ex.Message);
        Assert.StartsWith("Service verification failed: 1 implementations checked, 2 unsatisfied, 0 scope violations", ex.Message, StringComparison.Ordinal);
        Assert.Contains("needs 'IA'", ex.Message, StringComparison.Ordinal);
        Assert.Contains("needs 'IC'", ex.Message, StringComparison.Ordinal);
        Assert.StartsWith("Service verification passed", new ServiceCollection().VerifyAutoServices().ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Null_collection_is_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => AutoServiceVerificationExtensions.VerifyAutoServices(null!));
    }
}

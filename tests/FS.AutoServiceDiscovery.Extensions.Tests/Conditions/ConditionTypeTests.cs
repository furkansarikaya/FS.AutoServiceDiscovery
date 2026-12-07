using Microsoft.Extensions.Configuration;
using FS.AutoServiceDiscovery.Extensions.Tests.Fixtures.Conditional.Types;
using Microsoft.Extensions.Logging;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Conditions;

/// <summary><c>[ConditionalService(typeof(TCondition))]</c> and <c>AutoServiceOptions.CustomConditions</c>.</summary>
public sealed class ConditionTypeTests
{
    private static readonly IConfiguration BetaOn = TestConfiguration.From(("FeatureFlags:Beta", "true"));

    [Theory]
    [InlineData("Staging", true, true)]
    [InlineData("Production", true, false)]
    [InlineData("Staging", false, false)]
    public void Condition_type_decides_the_registration(string environment, bool betaOn, bool registered)
    {
        var attribute = new ConditionalServiceAttribute(typeof(StagingBetaCondition));
        var context = new ConditionalContext(betaOn ? BetaOn : TestConfiguration.From(), environment);

        Assert.Equal(registered, attribute.EvaluateCondition(context));
        Assert.Equal(typeof(StagingBetaCondition), attribute.ConditionType);
        Assert.Null(attribute.ConfigurationKey);
        Assert.Null(attribute.ExpectedValue);
    }

    [Fact]
    public void Key_value_attribute_has_no_condition_type()
    {
        Assert.Null(new ConditionalServiceAttribute("k", "v").ConditionType);
    }

    [Fact]
    public void Condition_instance_is_created_once_per_attribute()
    {
        var attribute = new ConditionalServiceAttribute(typeof(CountingCondition));
        var context = new ConditionalContext(null, "Production");
        var before = CountingCondition.Instances;

        attribute.EvaluateCondition(context);
        attribute.EvaluateCondition(context);

        Assert.Equal(before + 1, CountingCondition.Instances);
    }

    [Theory]
    [InlineData(typeof(NotACondition), "must be a non-abstract class implementing IServiceCondition")]
    [InlineData(typeof(AbstractCondition), "must be a non-abstract class implementing IServiceCondition")]
    [InlineData(typeof(IServiceCondition), "must be a non-abstract class implementing IServiceCondition")]
    [InlineData(typeof(ParameterizedCondition), "must have a public parameterless constructor")]
    [InlineData(typeof(ThrowingConstructorCondition), "threw: not configured")]
    public void Unusable_condition_type_throws_a_clear_exception(Type conditionType, string message)
    {
        var attribute = new ConditionalServiceAttribute(conditionType);

        var ex = Assert.Throws<InvalidOperationException>(() => attribute.EvaluateCondition(new ConditionalContext(null, "Production")));

        Assert.Contains(conditionType.FullName!, ex.Message);
        Assert.Contains(message, ex.Message);
    }

    [Fact]
    public void Generic_form_creates_its_condition_once_with_new()
    {
        var attribute = new ConditionalServiceAttribute<CountingCondition>();
        var context = new ConditionalContext(null, "Production");
        var before = CountingCondition.Instances;

        attribute.EvaluateCondition(context);
        attribute.EvaluateCondition(context);

        Assert.Equal(before + 1, CountingCondition.Instances);
    }

    [Fact]
    public void Generic_form_reports_a_throwing_constructor_with_its_own_exception()
    {
        var attribute = new ConditionalServiceAttribute<ThrowingConstructorCondition>();

        var ex = Assert.Throws<InvalidOperationException>(() => attribute.EvaluateCondition(new ConditionalContext(null, "Production")));

        Assert.Equal($"The constructor of condition type '{typeof(ThrowingConstructorCondition).FullName}' threw: not configured", ex.Message);
        Assert.Equal("not configured", Assert.IsType<InvalidOperationException>(ex.InnerException).Message);
    }

    [Fact]
    public void Constructor_rejects_null_type()
    {
        Assert.Throws<ArgumentNullException>(() => new ConditionalServiceAttribute((Type)null!));
    }

    [Fact]
    public void Discovery_evaluates_condition_types()
    {
        // The test host is not a Staging environment, so the Staging-only condition is false.
        var services = new ServiceCollection().AddAutoServices(o => o.Configuration = BetaOn, Fixture.Conditional);

        Assert.Empty(services.For<IBetaDashboard>());
        Assert.Single(services.For<Fixtures.Conditional.IAlwaysOn>());
    }

    [Theory]
    [InlineData(true, "true", true)]
    [InlineData(false, "true", false)]
    [InlineData(true, "false", false)]
    public void Custom_conditions_of_the_options_reach_condition_types(bool tenantReady, string tenantsEnabled, bool registered)
    {
        IConditionalContext? seen = null;
        var configuration = TestConfiguration.From(("Tenants:Enabled", tenantsEnabled));

        var services = new ServiceCollection().AddAutoServices(o =>
        {
            o.Configuration = configuration;
            o.CustomConditions["tenant-ready"] = ctx => { seen = ctx; return tenantReady; };
        }, Fixture.Conditional);

        Assert.Equal(registered, services.For<ITenantService>().Any());
        if (tenantsEnabled == "true")
            Assert.Same(configuration, seen!.Configuration);
    }

    [Fact]
    public void Unknown_custom_condition_is_false()
    {
        var services = new ServiceCollection().AddAutoServices(
            o => o.Configuration = TestConfiguration.From(("Tenants:Enabled", "true")), Fixture.Conditional);

        Assert.Empty(services.For<ITenantService>());
    }

    [Fact]
    public void Custom_condition_names_are_case_sensitive()
    {
        var services = new ServiceCollection().AddAutoServices(o =>
        {
            o.Configuration = TestConfiguration.From(("Tenants:Enabled", "true"));
            o.CustomConditions["Tenant-Ready"] = _ => true;
        }, Fixture.Conditional);

        Assert.Empty(services.For<ITenantService>());
    }

    [Fact]
    public void Discovery_skips_and_logs_services_with_unusable_condition_types()
    {
        var logs = new CapturingLoggerFactory();

        var services = new ServiceCollection().AddAutoServices(o => o.LoggerFactory = logs, Fixture.Conditional);

        Assert.Empty(services.For<IMisconfigured>());
        var warnings = logs.Entries.Where(e => e.Level == LogLevel.Warning && e.Exception is InvalidOperationException).ToList();
        Assert.Contains(warnings, w => w.Message.Contains(nameof(NotAConditionService)) && w.Exception!.Message.Contains(nameof(NotACondition)));
        Assert.Contains(warnings, w => w.Message.Contains(nameof(ParameterizedConditionService)) && w.Exception!.Message.Contains("parameterless"));
    }

    public sealed class CountingCondition : IServiceCondition
    {
        private static int _instances;

        public CountingCondition() => Interlocked.Increment(ref _instances);

        public static int Instances => Volatile.Read(ref _instances);

        public bool Evaluate(IConditionalContext context) => true;
    }
}

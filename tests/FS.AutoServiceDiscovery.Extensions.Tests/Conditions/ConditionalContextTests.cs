namespace FS.AutoServiceDiscovery.Extensions.Tests.Conditions;

/// <summary>ConditionalContext, EnvironmentContext, ConfigurationFeatureFlagContext and ConditionalServiceAttribute.</summary>
public sealed class ConditionalContextTests
{
    // ── EnvironmentContext ──

    [Theory]
    [InlineData("Development", true, false, false)]
    [InlineData("production", false, true, false)]
    [InlineData("STAGING", false, false, true)]
    [InlineData("Testing", false, false, false)]
    public void Environment_checks_are_case_insensitive(string name, bool development, bool production, bool staging)
    {
        var environment = new EnvironmentContext(name);

        Assert.Equal(name, environment.Name);
        Assert.Equal(development, environment.IsDevelopment());
        Assert.Equal(production, environment.IsProduction());
        Assert.Equal(staging, environment.IsStaging());
        Assert.True(environment.Is(name.ToLowerInvariant()));
    }

    [Fact]
    public void IsAnyOf_matches_any_listed_environment()
    {
        var environment = new EnvironmentContext("Staging");

        Assert.True(environment.IsAnyOf("Development", "staging"));
        Assert.False(environment.IsAnyOf("Development", "Production"));
        Assert.False(environment.IsAnyOf());
    }

    [Fact]
    public void Null_environment_name_means_production()
    {
        Assert.True(new EnvironmentContext(null!).IsProduction());
        Assert.True(new ConditionalContext(null, null!).Environment.IsProduction());
    }

    // ── ConfigurationFeatureFlagContext ──

    [Fact]
    public void Feature_flags_are_read_from_the_FeatureFlags_section()
    {
        var flags = new ConfigurationFeatureFlagContext(TestConfiguration.From(
            ("FeatureFlags:NewUi", "true"), ("FeatureFlags:Legacy", "false"), ("FeatureFlags:MaxItems", "25"), ("NewUi", "false")));

        Assert.True(flags.IsEnabled("NewUi"));
        Assert.False(flags.IsEnabled("Legacy"));
        Assert.False(flags.IsEnabled("Missing"));
        Assert.True(flags.IsEnabledFor("NewUi", new Dictionary<string, object> { ["user"] = "u1" }));
        Assert.Equal(25, flags.GetFlagValue<int>("MaxItems"));
        Assert.Equal(10, flags.GetFlagValue("Missing", 10));
    }

    [Fact]
    public void Feature_flags_without_configuration_are_off()
    {
        var flags = new ConfigurationFeatureFlagContext(null);

        Assert.False(flags.IsEnabled("Any"));
        Assert.Equal("default", flags.GetFlagValue("Any", "default"));
    }

    // ── ConditionalContext ──

    [Fact]
    public void ConditionalContext_exposes_configuration_environment_and_flags()
    {
        var configuration = TestConfiguration.From(("FeatureFlags:Beta", "true"), ("Limits:Max", "5"), ("Limits:Bad", "x"));

        var context = new ConditionalContext(configuration, "Staging");

        Assert.Same(configuration, context.Configuration);
        Assert.True(context.Environment.IsStaging());
        Assert.True(context.FeatureEnabled("Beta"));
        Assert.False(context.FeatureEnabled("Gamma"));
        Assert.True(context.FeatureFlags.IsEnabled("Beta"));
        Assert.Equal(5, context.GetConfigValue<int>("Limits:Max"));
        Assert.Equal("none", context.GetConfigValue("Limits:Missing", "none"));
        Assert.Equal(9, context.GetConfigValue("Limits:Bad", 9));
        Assert.Empty(context.CustomProperties);
    }

    [Fact]
    public void GetConfigValue_returns_the_default_for_a_missing_value_type_key()
    {
        var context = new ConditionalContext(TestConfiguration.From(("Limits:Max", "5")), "Production");

        Assert.Equal(42, context.GetConfigValue("Limits:Missing", 42));
        Assert.True(context.GetConfigValue("Flags:Missing", true));
        Assert.Equal(TimeSpan.FromSeconds(3), context.GetConfigValue("Timeouts:Missing", TimeSpan.FromSeconds(3)));
        Assert.Equal(0, context.GetConfigValue<int>("Limits:Missing"));
    }

    [Fact]
    public void ConditionalContext_without_configuration_returns_defaults()
    {
        var context = new ConditionalContext(null, "Development");

        Assert.Null(context.Configuration);
        Assert.Equal(3, context.GetConfigValue("any", 3));
        Assert.False(context.FeatureEnabled("any"));
    }

    [Fact]
    public void Custom_conditions_are_evaluated_by_name()
    {
        var context = new ConditionalContext(null, "Development");
        var enabled = false;
        context.RegisterCustomCondition("toggle", () => enabled);
        context.RegisterCustomCondition("always", () => true);

        Assert.False(context.EvaluateCustomCondition("toggle"));
        enabled = true;
        Assert.True(context.EvaluateCustomCondition("toggle"));
        Assert.True(context.EvaluateCustomCondition("always"));
        Assert.False(context.EvaluateCustomCondition("unknown"));

        context.RegisterCustomCondition("always", () => false);
        Assert.False(context.EvaluateCustomCondition("always"));
    }

    // ── ConditionalServiceAttribute ──

    [Theory]
    [InlineData("Redis", true)]
    [InlineData("redis", true)]
    [InlineData("Memory", false)]
    public void Key_value_condition_compares_case_insensitively(string configured, bool expected)
    {
        var attribute = new ConditionalServiceAttribute("Cache:Provider", "Redis");
        var context = new ConditionalContext(TestConfiguration.From(("Cache:Provider", configured)), "Production");

        Assert.False(attribute.IsExpressionBased);
        Assert.Equal("Cache:Provider", attribute.ConfigurationKey);
        Assert.Equal("Redis", attribute.ExpectedValue);
        Assert.Null(attribute.ConditionExpression);
        Assert.Equal(expected, attribute.EvaluateCondition(context));
    }

    [Fact]
    public void Key_value_condition_is_false_without_configuration_or_key()
    {
        var attribute = new ConditionalServiceAttribute("Cache:Provider", "Redis");

        Assert.False(attribute.EvaluateCondition(new ConditionalContext(null, "Production")));
        Assert.False(attribute.EvaluateCondition(new ConditionalContext(TestConfiguration.From(), "Production")));
    }

    [Fact]
    public void Expression_condition_is_evaluated_against_the_context()
    {
        var attribute = new ConditionalServiceAttribute(ctx => ctx.Environment.IsDevelopment() && ctx.FeatureEnabled("Beta"));
        var configuration = TestConfiguration.From(("FeatureFlags:Beta", "true"));

        Assert.True(attribute.IsExpressionBased);
        Assert.NotNull(attribute.ConditionExpression);
        Assert.Null(attribute.ConfigurationKey);
        Assert.True(attribute.EvaluateCondition(new ConditionalContext(configuration, "Development")));
        Assert.False(attribute.EvaluateCondition(new ConditionalContext(configuration, "Production")));
    }

    [Fact]
    public void Constructor_and_evaluation_reject_null()
    {
        Assert.Throws<ArgumentNullException>(() => new ConditionalServiceAttribute(null!, "v"));
        Assert.Throws<ArgumentNullException>(() => new ConditionalServiceAttribute("k", null!));
        Assert.Throws<ArgumentNullException>(() =>
            new ConditionalServiceAttribute((System.Linq.Expressions.Expression<Func<IConditionalContext, bool>>)null!));
        Assert.Throws<ArgumentNullException>(() => new ConditionalServiceAttribute("k", "v").EvaluateCondition(null!));
    }

    // ── Attribute defaults ──

    [Fact]
    public void Registration_attributes_have_neutral_defaults()
    {
        var registration = new ServiceRegistrationAttribute(ServiceLifetime.Scoped);
        Assert.Equal(ServiceLifetime.Scoped, registration.Lifetime);
        Assert.Equal(0, registration.Order);
        Assert.Null(registration.ServiceType);
        Assert.Null(registration.ServiceTypes);
        Assert.Null(registration.ServiceKey);
        Assert.Null(registration.Profile);
        Assert.False(registration.IgnoreInTests);
        Assert.False(registration.UseTryAdd);

        var openGeneric = new OpenGenericRegistrationAttribute(ServiceLifetime.Transient);
        Assert.Equal(ServiceLifetime.Transient, openGeneric.Lifetime);
        Assert.Null(openGeneric.ServiceType);
        Assert.Equal(0, openGeneric.Order);
        Assert.Null(openGeneric.Profile);
        Assert.False(openGeneric.UseTryAdd);

        var decorator = new DecoratorServiceAttribute(typeof(IDisposable));
        Assert.Equal(typeof(IDisposable), decorator.DecoratedServiceType);
        Assert.Equal(0, decorator.Order);
        Assert.Null(decorator.Profile);
    }
}

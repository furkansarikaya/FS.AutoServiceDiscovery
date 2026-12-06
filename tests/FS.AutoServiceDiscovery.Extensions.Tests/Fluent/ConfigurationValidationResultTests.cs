using FS.AutoServiceDiscovery.Extensions.Configuration.FluentConfiguration;

namespace FS.AutoServiceDiscovery.Extensions.Tests.Fluent;

public sealed class ConfigurationValidationResultTests
{
    [Fact]
    public void Success_is_valid_and_empty()
    {
        var result = ConfigurationValidationResult.Success("Rule");

        Assert.True(result.IsValid);
        Assert.Equal("Rule", result.ValidationRuleName);
        Assert.False(result.HasMessages);
        Assert.Equal(0, result.TotalIssueCount);
        Assert.Equal(ValidationSeverity.Success, result.Severity);
        Assert.Equal("ConfigurationValidationResult: Valid (Rule)", result.ToString());
    }

    [Fact]
    public void Failure_is_invalid_with_the_error()
    {
        var result = ConfigurationValidationResult.Failure("bad", "Rule");

        Assert.False(result.IsValid);
        Assert.Equal(["bad"], result.Errors);
        Assert.Equal(ValidationSeverity.Error, result.Severity);
        Assert.Equal("ConfigurationValidationResult: Invalid [1 error(s)] (Rule)", result.ToString());
    }

    [Fact]
    public void SuccessWithWarnings_is_valid_with_warnings()
    {
        var result = ConfigurationValidationResult.SuccessWithWarnings(["w1", "w2"]);

        Assert.True(result.IsValid);
        Assert.Equal(["w1", "w2"], result.Warnings);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.Equal(ValidationSeverity.Warning, result.Severity);
        Assert.Equal("ConfigurationValidationResult: Valid [2 warning(s)]", result.ToString());
    }

    [Fact]
    public void Adding_an_error_invalidates_while_warnings_and_information_do_not()
    {
        var result = new ConfigurationValidationResult()
            .AddWarning("w")
            .AddInformation("i")
            .AddMetadata("k", 1);

        Assert.True(result.IsValid);
        Assert.Equal(ValidationSeverity.Warning, result.Severity);
        Assert.Equal(1, result.Metadata["k"]);

        result.AddError("e");

        Assert.False(result.IsValid);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.Equal(ValidationSeverity.Error, result.Severity);
    }

    [Fact]
    public void Information_only_has_information_severity()
    {
        var result = new ConfigurationValidationResult().AddInformation("i");

        Assert.True(result.HasMessages);
        Assert.Equal(0, result.TotalIssueCount);
        Assert.Equal(ValidationSeverity.Information, result.Severity);
        Assert.Equal("ConfigurationValidationResult: Valid [1 info]", result.ToString());
    }

    [Fact]
    public void Merge_combines_messages_and_validity_and_overwrites_metadata()
    {
        var target = ConfigurationValidationResult.Success().AddWarning("w1").AddMetadata("k", "old").AddMetadata("keep", 1);
        var other = ConfigurationValidationResult.Failure("e1").AddWarning("w2").AddInformation("i1").AddMetadata("k", "new");

        var merged = target.Merge(other);

        Assert.Same(target, merged);
        Assert.False(merged.IsValid);
        Assert.Equal(["e1"], merged.Errors);
        Assert.Equal(["w1", "w2"], merged.Warnings);
        Assert.Equal(["i1"], merged.Information);
        Assert.Equal("new", merged.Metadata["k"]);
        Assert.Equal(1, merged.Metadata["keep"]);
    }

    [Fact]
    public void Merge_with_a_valid_result_or_null_keeps_validity()
    {
        var invalid = ConfigurationValidationResult.Failure("e");
        var valid = ConfigurationValidationResult.Success();

        Assert.False(invalid.Merge(ConfigurationValidationResult.Success()).IsValid);
        Assert.True(valid.Merge(null!).IsValid);
    }

    [Fact]
    public void GenerateReport_lists_every_section()
    {
        var result = ConfigurationValidationResult.Failure("broken", "Rule")
            .AddWarning("careful")
            .AddInformation("fyi")
            .AddMetadata("count", 3);

        var report = result.GenerateReport();

        Assert.Equal(string.Join(Environment.NewLine,
            "Validation Rule: Rule",
            "Overall Result: INVALID",
            "",
            "ERRORS:",
            "  - broken",
            "",
            "WARNINGS:",
            "  - careful",
            "",
            "INFORMATION:",
            "  - fyi",
            "",
            "METADATA:",
            "  count: 3"), report);
    }

    [Fact]
    public void GenerateReport_of_an_empty_result_is_empty()
    {
        Assert.Equal("", new ConfigurationValidationResult().GenerateReport());
        Assert.Equal("Validation Rule: R" + Environment.NewLine + "Overall Result: VALID",
            ConfigurationValidationResult.Success("R").GenerateReport());
    }
}

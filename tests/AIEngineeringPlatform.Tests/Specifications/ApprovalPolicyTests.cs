using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Specifications;

namespace AIEngineeringPlatform.Tests.Specifications;

public sealed class ApprovalPolicyTests
{
    [Fact]
    public void Empty_configuration_uses_the_default_policy()
    {
        var policy = ApprovalPolicy.FromOptions(new ApprovalOptions());

        Assert.Equal([PlatformRole.TechLead], policy.RequiredRoles(Criticality.Low));
        Assert.Equal([PlatformRole.TechLead, PlatformRole.Architecture], policy.RequiredRoles(Criticality.Medium));
        Assert.Equal([PlatformRole.TechLead, PlatformRole.Architecture, PlatformRole.Security], policy.RequiredRoles(Criticality.High));
        Assert.Equal(3, policy.MaxQualityRounds);
    }

    [Fact]
    public void Every_level_must_include_the_tech_lead()
    {
        var options = Options(low: [PlatformRole.Architecture], medium: [PlatformRole.Architecture], high: [PlatformRole.Architecture]);

        var errors = ApprovalPolicy.Validate(options);

        Assert.Equal(3, errors.Count(error => error.Contains("TechLead", StringComparison.Ordinal)));
        Assert.Throws<InvalidOperationException>(() => ApprovalPolicy.FromOptions(options));
    }

    [Fact]
    public void A_higher_level_cannot_drop_a_role_of_a_lower_one()
    {
        var options = Options(
            low: [PlatformRole.TechLead],
            medium: [PlatformRole.TechLead, PlatformRole.Security],
            high: [PlatformRole.TechLead, PlatformRole.Architecture]);

        var error = Assert.Single(ApprovalPolicy.Validate(options));

        Assert.Contains("High", error, StringComparison.Ordinal);
        Assert.Contains("Security", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_level_is_an_error()
    {
        var options = new ApprovalOptions
        {
            RequiredRoles = new() { [Criticality.Low] = [PlatformRole.TechLead] },
        };

        Assert.Equal(2, ApprovalPolicy.Validate(options).Count);
    }

    private static ApprovalOptions Options(List<PlatformRole> low, List<PlatformRole> medium, List<PlatformRole> high) => new()
    {
        RequiredRoles = new()
        {
            [Criticality.Low] = low,
            [Criticality.Medium] = medium,
            [Criticality.High] = high,
        },
    };
}

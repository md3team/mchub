using MChub.Core.Minecraft;
using MChub.Core.Models;

namespace MChub.Tests;

public sealed class RuleEvaluatorTests
{
    private static PlatformContext Windows => new("windows", "x86_64", "10.0.19045");

    [Fact]
    public void NoRules_IsAllowed()
    {
        Assert.True(RuleEvaluator.IsAllowed(null, Windows));
        Assert.True(RuleEvaluator.IsAllowed([], Windows));
    }

    [Fact]
    public void AllowRuleForOtherOs_IsDenied()
    {
        var rules = new List<Rule>
        {
            new() { Action = "allow", Os = new OsRule { Name = "osx" } },
        };

        Assert.False(RuleEvaluator.IsAllowed(rules, Windows));
    }

    [Fact]
    public void LastMatchingRuleWins()
    {
        var rules = new List<Rule>
        {
            new() { Action = "allow", Os = new OsRule { Name = "windows" } },
            new() { Action = "disallow", Os = new OsRule { Name = "osx" } },
        };

        Assert.True(RuleEvaluator.IsAllowed(rules, Windows));
        Assert.False(RuleEvaluator.IsAllowed(rules, new PlatformContext("osx", "x86_64")));
    }

    [Fact]
    public void TrailingDisallowOverridesAllow()
    {
        var rules = new List<Rule>
        {
            new() { Action = "allow" },
            new() { Action = "disallow", Os = new OsRule { Name = "windows" } },
        };

        Assert.False(RuleEvaluator.IsAllowed(rules, Windows));
        Assert.True(RuleEvaluator.IsAllowed(rules, new PlatformContext("linux", "x86_64")));
    }

    [Fact]
    public void ArchMustMatch()
    {
        var rules = new List<Rule>
        {
            new() { Action = "allow", Os = new OsRule { Arch = "arm64" } },
        };

        Assert.False(RuleEvaluator.IsAllowed(rules, Windows));
        Assert.True(RuleEvaluator.IsAllowed(rules, new PlatformContext("windows", "arm64")));
    }

    [Fact]
    public void FeaturesMustMatch()
    {
        var rules = new List<Rule>
        {
            new() { Action = "allow", Features = new Dictionary<string, bool> { ["has_custom_resolution"] = true } },
        };

        Assert.False(RuleEvaluator.IsAllowed(rules, Windows));
        Assert.True(RuleEvaluator.IsAllowed(rules, Windows with
        {
            Features = new Dictionary<string, bool> { ["has_custom_resolution"] = true },
        }));
    }
}

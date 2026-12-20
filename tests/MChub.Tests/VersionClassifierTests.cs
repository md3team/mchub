using MChub.Core.Minecraft;
using Xunit;

namespace MChub.Tests;

public class VersionClassifierTests
{
    [Theory]
    [InlineData("15w14a", true)]
    [InlineData("1.RV-Pre1", true)]
    [InlineData("3D Shareware v1.34", true)]
    [InlineData("20w14infinite", true)]
    [InlineData("22w13oneBlockAtATime", true)]
    [InlineData("23w13a_or_b", true)]
    [InlineData("24w14potato", true)]
    [InlineData("25w14craftmine", true)]
    [InlineData("1.21.1", false)]
    [InlineData("1.21.11", false)]
    [InlineData("26.4-rc-1", false)]
    [InlineData("26.4-snapshot-10", false)]
    [InlineData("b1.7.3", false)]
    [InlineData("a1.2.6", false)]
    public void IsAprilFools_RecognizesKnownIds(string id, bool expected)
        => Assert.Equal(expected, VersionClassifier.IsAprilFools(id));

    [Theory]
    [InlineData("1.21.1", "release", VersionChannel.Release)]
    [InlineData("26.4-rc-1", "snapshot", VersionChannel.Snapshot)]
    [InlineData("24w14potato", "snapshot", VersionChannel.AprilFools)]
    [InlineData("b1.7.3", "old_beta", VersionChannel.Legacy)]
    [InlineData("a1.2.6", "old_alpha", VersionChannel.Legacy)]
    public void Classify_MapsTypeAndAprilFools(string id, string type, VersionChannel expected)
        => Assert.Equal(expected, VersionClassifier.Classify(id, type));

    [Fact]
    public void Matches_AllChannelAcceptsEverything()
    {
        Assert.True(VersionClassifier.Matches(VersionChannel.All, "1.21.1", "release"));
        Assert.True(VersionClassifier.Matches(VersionChannel.All, "24w14potato", "snapshot"));
        Assert.True(VersionClassifier.Matches(VersionChannel.All, "a1.2.6", "old_alpha"));
    }

    [Fact]
    public void Matches_AprilFoolsExcludesNormalSnapshots()
    {
        Assert.True(VersionClassifier.Matches(VersionChannel.AprilFools, "23w13a_or_b", "snapshot"));
        Assert.False(VersionClassifier.Matches(VersionChannel.AprilFools, "26.4-rc-1", "snapshot"));
        Assert.False(VersionClassifier.Matches(VersionChannel.AprilFools, "1.21.1", "release"));
    }

    [Fact]
    public void Matches_SnapshotExcludesAprilFools()
    {
        Assert.True(VersionClassifier.Matches(VersionChannel.Snapshot, "26.4-rc-1", "snapshot"));
        Assert.False(VersionClassifier.Matches(VersionChannel.Snapshot, "24w14potato", "snapshot"));
    }

    [Theory]
    [InlineData("24w14potato", "snapshot", "愚人节版")]
    [InlineData("1.21.1", "release", "正式版")]
    [InlineData("26.4-rc-1", "snapshot", "测试版")]
    [InlineData("b1.7.3", "old_beta", "旧版 Beta")]
    [InlineData("a1.2.6", "old_alpha", "旧版 Alpha")]
    public void TypeLabel_UsesChineseLabels(string id, string type, string expected)
        => Assert.Equal(expected, VersionClassifier.TypeLabel(id, type));
}

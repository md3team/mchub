using MChub.Core.Download;
using MChub.Core.Minecraft;
using MChub.Core.Paths;

namespace MChub.Tests;

public sealed class PathsAndMavenTests
{
    [Fact]
    public void McPaths_BuildsSharedAndInstancePaths()
    {
        var paths = new McPaths(@"D:\MChubData");

        Assert.Equal(@"D:\MChubData\versions\1.20.1\1.20.1.jar", paths.VersionJarPath("1.20.1"));
        Assert.Equal(@"D:\MChubData\assets\objects\ab\abcdef", paths.AssetObjectPath("abcdef"));
        Assert.Equal(@"D:\MChubData\instances\My Pack\mods", paths.Instance("My Pack").Mods);
    }

    [Theory]
    [InlineData("My Pack", true)]
    [InlineData("实例-1", true)]
    [InlineData("", false)]
    [InlineData("a/b", false)]
    [InlineData("a\\b", false)]
    [InlineData("..", false)]
    public void InstanceNameValidation(string name, bool expected)
    {
        Assert.Equal(expected, McPaths.IsValidInstanceName(name));
    }

    [Fact]
    public void MavenHelper_BuildsRelativePath()
    {
        Assert.Equal(
            "org/lwjgl/lwjgl/3.3.3/lwjgl-3.3.3.jar",
            MavenHelper.ToRelativePath("org.lwjgl:lwjgl:3.3.3"));
        Assert.Equal(
            "org/lwjgl/lwjgl/3.3.3/lwjgl-3.3.3-natives-windows.jar",
            MavenHelper.ToRelativePath("org.lwjgl:lwjgl:3.3.3:natives-windows"));
    }

    [Fact]
    public void MirrorUrls_MapsMojangHosts()
    {
        Assert.Equal(
            "https://bmclapi2.bangbang93.com/maven/org/lwjgl/lwjgl/3.3.3/lwjgl-3.3.3.jar",
            MirrorUrls.ToMirror("https://libraries.minecraft.net/org/lwjgl/lwjgl/3.3.3/lwjgl-3.3.3.jar"));

        Assert.Equal(
            "https://bmclapi2.bangbang93.com/assets/ab/abcdef",
            MirrorUrls.ToMirror("https://resources.download.minecraft.net/ab/abcdef"));

        Assert.Equal(
            "https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json",
            MirrorUrls.ToMirror("https://launchermeta.mojang.com/mc/game/version_manifest_v2.json"));

        Assert.Null(MirrorUrls.ToMirror("https://example.com/file.bin"));
    }
}

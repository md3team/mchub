using MChub.Core.Minecraft;
using MChub.Core.Models;
using MChub.Core.Paths;

namespace MChub.Tests;

public sealed class VersionPlannerTests
{
    private static VersionJson CreateVersionJson()
    {
        return new VersionJson
        {
            Id = "1.20.1",
            Downloads = new VersionDownloads
            {
                Client = new DownloadInfo
                {
                    Url = "https://piston-data.mojang.com/v1/objects/abc/client.jar",
                    Sha1 = "aaaa",
                    Size = 100,
                },
            },
            AssetIndex = new AssetIndexRef
            {
                Id = "12",
                Url = "https://piston-meta.mojang.com/v1/packages/def/12.json",
                Sha1 = "bbbb",
                Size = 50,
            },
            Libraries =
            [
                new Library
                {
                    Name = "org.example:lib:1.0",
                    Downloads = new LibraryDownloads
                    {
                        Artifact = new DownloadInfo
                        {
                            Path = "org/example/lib/1.0/lib-1.0.jar",
                            Url = "https://libraries.minecraft.net/org/example/lib/1.0/lib-1.0.jar",
                            Sha1 = "cccc",
                            Size = 10,
                        },
                    },
                },
                new Library
                {
                    Name = "org.example:native:1.0",
                    Natives = new Dictionary<string, string> { ["windows"] = "natives-windows" },
                    Downloads = new LibraryDownloads
                    {
                        Classifiers = new Dictionary<string, DownloadInfo>
                        {
                            ["natives-windows"] = new DownloadInfo
                            {
                                Path = "org/example/native/1.0/native-1.0-natives-windows.jar",
                                Url = "https://libraries.minecraft.net/org/example/native/1.0/native-1.0-natives-windows.jar",
                                Sha1 = "dddd",
                                Size = 20,
                            },
                        },
                    },
                    Extract = new ExtractRule { Exclude = ["META-INF/"] },
                },
                new Library
                {
                    Name = "org.example:mac-only:1.0",
                    Rules = [new Rule { Action = "allow", Os = new OsRule { Name = "osx" } }],
                    Downloads = new LibraryDownloads
                    {
                        Artifact = new DownloadInfo
                        {
                            Path = "org/example/mac-only/1.0/mac-only-1.0.jar",
                            Url = "https://libraries.minecraft.net/org/example/mac-only/1.0/mac-only-1.0.jar",
                        },
                    },
                },
            ],
            Logging = new LoggingNode
            {
                Client = new LoggingClient
                {
                    File = new DownloadInfo
                    {
                        Path = "client-1.20.xml",
                        Url = "https://piston-meta.mojang.com/v1/objects/eee/client.xml",
                        Sha1 = "eeee",
                        Size = 5,
                    },
                },
            },
        };
    }

    [Fact]
    public void Create_GeneratesExpectedTasksAndFiltersOtherPlatforms()
    {
        var paths = new McPaths(Path.Combine(Path.GetTempPath(), "mchub-planner-test"));
        var plan = VersionPlanner.Create(
            CreateVersionJson(),
            paths,
            "1.20.1",
            new PlatformContext("windows", "x86_64", "10.0.19045"));

        Assert.Equal(5, plan.Tasks.Count);
        Assert.Equal(2, plan.AppliedLibraries.Count);

        var client = Assert.Single(plan.Tasks, t => t.Kind == DownloadKind.ClientJar);
        Assert.Equal(paths.VersionJarPath("1.20.1"), client.DestinationPath);
        Assert.Contains(client.Mirrors, m => m.Contains("bmclapi2.bangbang93.com"));

        var native = Assert.Single(plan.Tasks, t => t.Kind == DownloadKind.Native);
        Assert.Equal(paths.VersionNativesDir("1.20.1"), native.ExtractTo);
        Assert.Contains("META-INF/", native.ExtractExclude);

        Assert.Contains(plan.Tasks, t => t.Kind == DownloadKind.AssetIndex);
        Assert.Contains(plan.Tasks, t => t.Kind == DownloadKind.LogConfig);
        Assert.DoesNotContain(plan.Tasks, t => t.DestinationPath.Contains("mac-only"));
    }

    [Fact]
    public void CreateAssetTasks_BuildsHashPaths()
    {
        var paths = new McPaths(Path.Combine(Path.GetTempPath(), "mchub-planner-test"));
        var index = new AssetIndexJson
        {
            Objects = new Dictionary<string, AssetObject>
            {
                ["minecraft/sounds/click.ogg"] = new() { Hash = "abcdef1234", Size = 42 },
            },
        };

        var tasks = VersionPlanner.CreateAssetTasks(paths, index);

        var task = Assert.Single(tasks);
        Assert.Equal(paths.AssetObjectPath("abcdef1234"), task.DestinationPath);
        Assert.Equal("https://resources.download.minecraft.net/ab/abcdef1234", task.Url);
        Assert.Equal(42, task.Size);
    }

    private static Library ClassifierNative(string classifier)
    {
        var path = $"org/lwjgl/lwjgl-glfw/3.3.3/lwjgl-glfw-3.3.3-{classifier}.jar";
        return new Library
        {
            Name = "org.lwjgl:lwjgl-glfw:3.3.3:" + classifier,
            Rules = [new Rule { Action = "allow", Os = new OsRule { Name = "windows" } }],
            Downloads = new LibraryDownloads
            {
                Artifact = new DownloadInfo
                {
                    Path = path,
                    Url = "https://libraries.minecraft.net/" + path,
                    Sha1 = "aaaa",
                    Size = 1000,
                },
            },
        };
    }

    [Fact]
    public void Create_ClassifierNatives_ExtractsMatchingPlatformOnly()
    {
        var paths = new McPaths(Path.Combine(Path.GetTempPath(), "mchub-planner-test"));
        var json = new VersionJson
        {
            Libraries =
            [
                ClassifierNative("natives-windows"),
                ClassifierNative("natives-windows-arm64"),
                ClassifierNative("natives-windows-x86"),
                ClassifierNative("natives-linux"),
            ],
        };

        var plan = VersionPlanner.Create(
            json,
            paths,
            "1.21.1",
            new PlatformContext("windows", "x86_64", "10.0.19045"));

        var native = Assert.Single(plan.Tasks, t => t.Kind == DownloadKind.Native);
        Assert.Equal(paths.VersionNativesDir("1.21.1"), native.ExtractTo);
        Assert.Contains("lwjgl-glfw-3.3.3-natives-windows.jar", native.DestinationPath);
        Assert.DoesNotContain(plan.Tasks, t => t.DestinationPath.Contains("arm64"));
        Assert.DoesNotContain(plan.Tasks, t => t.DestinationPath.Contains("x86"));
        Assert.DoesNotContain(plan.Tasks, t => t.DestinationPath.Contains("linux"));
    }

    [Theory]
    [InlineData("windows", "x86_64", "natives-windows", true)]
    [InlineData("windows", "x86_64", "natives-windows-x64", true)]
    [InlineData("windows", "x86_64", "natives-windows-x86", false)]
    [InlineData("windows", "x86_64", "natives-windows-arm64", false)]
    [InlineData("windows", "arm64", "natives-windows-arm64", true)]
    [InlineData("windows", "arm64", "natives-windows", false)]
    [InlineData("windows", "x86", "natives-windows-x86", true)]
    [InlineData("windows", "x86", "natives-windows", false)]
    [InlineData("osx", "x86_64", "natives-macos", true)]
    [InlineData("osx", "arm64", "natives-macos-arm64", true)]
    [InlineData("linux", "x86_64", "natives-linux", true)]
    [InlineData("linux", "x86_64", "natives-windows", false)]
    public void NativeMatchesPlatform_ChecksOsAndArch(string osName, string arch, string classifier, bool expected)
    {
        Assert.Equal(
            expected,
            VersionPlanner.NativeMatchesPlatform(classifier, new PlatformContext(osName, arch)));
    }
}

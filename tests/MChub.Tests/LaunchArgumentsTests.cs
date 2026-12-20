using MChub.Core.Accounts;
using MChub.Core.Minecraft;
using MChub.Core.Models;
using MChub.Core.Paths;

namespace MChub.Tests;

public sealed class LaunchArgumentsTests
{
    private static LaunchOptions CreateOptions(McPaths paths, VersionJson json, string instanceDir)
    {
        return new LaunchOptions
        {
            Paths = paths,
            VersionId = "1.21.1",
            Json = json,
            InstanceDir = instanceDir,
            Session = OfflineAccount.Create("Steve"),
            JavaPath = @"C:\fake\java.exe",
            MemoryMb = 3072,
        };
    }

    [Fact]
    public void Build_ModernArguments_UsesPlaceholdersAndClasspath()
    {
        var root = TempDir.Create();
        try
        {
            var paths = new McPaths(root);
            paths.EnsureSharedDirectories();
            var instanceDir = paths.InstanceDir("main");
            Directory.CreateDirectory(instanceDir);

            var json = new VersionJson
            {
                Id = "1.21.1",
                MainClass = "net.minecraft.client.main.Main",
                AssetIndex = new AssetIndexRef { Id = "17", Url = "https://example.com/17.json", Size = 10 },
                Arguments = new ArgumentsNode
                {
                    Game =
                    [
                        Json("--username"), Json("${auth_player_name}"),
                        Json("--version"), Json("${version_name}"),
                        Json("--gameDir"), Json("${game_directory}"),
                    ],
                },
                Libraries =
                [
                    new Library
                    {
                        Name = "com.example:demo:1.0",
                        Downloads = new LibraryDownloads
                        {
                            Artifact = new DownloadInfo
                            {
                                Path = "com/example/demo/1.0/demo-1.0.jar",
                                Url = "https://example.com/demo.jar",
                                Size = 1,
                                Sha1 = "00",
                            },
                        },
                    },
                ],
            };

            var options = CreateOptions(paths, json, instanceDir);
            var psi = LaunchArguments.Build(options);

            Assert.Contains("-Xmx3072M", psi.ArgumentList);
            Assert.Contains("net.minecraft.client.main.Main", psi.ArgumentList);
            Assert.Contains("--username", psi.ArgumentList);
            Assert.Contains("Steve", psi.ArgumentList);
            Assert.Contains("--gameDir", psi.ArgumentList);
            Assert.Contains(instanceDir, psi.ArgumentList);

            var classpath = psi.ArgumentList[psi.ArgumentList.ToList().IndexOf("-cp") + 1];
            Assert.Contains("demo-1.0.jar", classpath);
            Assert.Contains("1.21.1.jar", classpath);
            Assert.Equal(instanceDir, psi.WorkingDirectory);
        }
        finally
        {
            TempDir.Cleanup(root);
        }
    }

    [Fact]
    public void Build_LegacyMinecraftArguments_ReplacesTokens()
    {
        var root = TempDir.Create();
        try
        {
            var paths = new McPaths(root);
            paths.EnsureSharedDirectories();
            var instanceDir = paths.InstanceDir("legacy");
            Directory.CreateDirectory(instanceDir);

            var json = new VersionJson
            {
                Id = "1.7.10",
                MainClass = "net.minecraft.client.main.Main",
                Assets = "legacy",
                MinecraftArguments = "--username ${auth_player_name} --gameDir ${game_directory} --assetsDir ${assets_root}",
            };

            var psi = LaunchArguments.Build(CreateOptions(paths, json, instanceDir));
            var args = psi.ArgumentList.ToList();

            Assert.Equal("Steve", args[args.IndexOf("--username") + 1]);
            Assert.Equal(instanceDir, args[args.IndexOf("--gameDir") + 1]);
        }
        finally
        {
            TempDir.Cleanup(root);
        }
    }

    [Fact]
    public void Build_ThrowsWhenJavaPathMissing()
    {
        var root = TempDir.Create();
        try
        {
            var paths = new McPaths(root);
            var options = new LaunchOptions
            {
                Paths = paths,
                VersionId = "1.21.1",
                Json = new VersionJson { MainClass = "net.minecraft.client.main.Main" },
                InstanceDir = root,
                Session = OfflineAccount.Create("Steve"),
                JavaPath = " ",
            };

            Assert.Throws<InvalidOperationException>(() => LaunchArguments.Build(options));
        }
        finally
        {
            TempDir.Cleanup(root);
        }
    }

    private static System.Text.Json.JsonElement Json(string value) =>
        System.Text.Json.JsonSerializer.SerializeToElement(value);
}

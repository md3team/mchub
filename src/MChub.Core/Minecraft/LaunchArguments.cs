using System.Diagnostics;
using System.Text.Json;
using MChub.Core.Accounts;
using MChub.Core.Models;
using MChub.Core.Paths;

namespace MChub.Core.Minecraft;

public sealed class LaunchOptions
{
    public required McPaths Paths { get; init; }

    public required string VersionId { get; init; }

    public required VersionJson Json { get; init; }

    public required string InstanceDir { get; init; }

    public required GameSession Session { get; init; }

    public int MemoryMb { get; init; } = 4096;

    public string? JavaPath { get; init; }

    public int? Width { get; init; }

    public int? Height { get; init; }

    public string? ServerAddress { get; init; }

    public int? ServerPort { get; init; }

    public bool UseDemo { get; init; }
}

/// <summary>把版本 JSON 转成 java 命令行参数与进程信息。</summary>
public static class LaunchArguments
{
    public static ProcessStartInfo Build(LaunchOptions options)
    {
        var paths = options.Paths;
        var json = options.Json;
        var platform = PlatformContext.CreateCurrent();
        var classpath = BuildClasspath(options);
        var natives = paths.VersionNativesDir(json.Jar ?? options.VersionId);
        var placeholders = BuildPlaceholders(options, classpath, natives);
        var arguments = new List<string>();

        var memory = Math.Clamp(options.MemoryMb, 512, 32768);
        arguments.Add($"-Xmx{memory}M");
        arguments.Add("-Xss1M");
        arguments.Add("-XX:+UseG1GC");
        arguments.Add("-Dfile.encoding=UTF-8");

        var jvmArguments = ResolveArguments(json.Arguments?.Jvm, placeholders, platform).ToList();
        var hasClasspath = jvmArguments.Contains("-cp") || jvmArguments.Any(a => a.StartsWith("-cp=", StringComparison.Ordinal));
        var hasLibraryPath = jvmArguments.Any(a => a.StartsWith("-Djava.library.path=", StringComparison.Ordinal));
        arguments.AddRange(jvmArguments);

        if (!hasLibraryPath)
        {
            arguments.Add($"-Djava.library.path={natives}");
        }

        if (!hasClasspath)
        {
            arguments.Add("-cp");
            arguments.Add(classpath);
        }

        arguments.Add(json.MainClass ?? "net.minecraft.client.main.Main");

        var gameArguments = ResolveArguments(json.Arguments?.Game, placeholders, platform).ToList();
        if (gameArguments.Count > 0)
        {
            arguments.AddRange(gameArguments);
            ApplyOverrides(arguments, options);
        }
        else if (!string.IsNullOrWhiteSpace(json.MinecraftArguments))
        {
            foreach (var token in json.MinecraftArguments.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                arguments.Add(Replace(token, placeholders));
            }

            ApplyOverrides(arguments, options);
        }

        var java = options.JavaPath;
        if (string.IsNullOrWhiteSpace(java))
        {
            throw new InvalidOperationException("未指定 java 可执行文件，请在启动前完成 Java 检测或安装。");
        }

        var psi = new ProcessStartInfo
        {
            FileName = java,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = options.InstanceDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in arguments)
        {
            psi.ArgumentList.Add(argument);
        }

        return psi;
    }

    private static IEnumerable<string> ResolveArguments(
        List<JsonElement>? nodes,
        IReadOnlyDictionary<string, string> placeholders,
        PlatformContext platform)
    {
        if (nodes is null)
        {
            yield break;
        }

        foreach (var node in nodes)
        {
            if (node.ValueKind == JsonValueKind.String)
            {
                var value = node.GetString();
                if (!string.IsNullOrEmpty(value))
                {
                    yield return Replace(value, placeholders);
                }

                continue;
            }

            if (node.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var rule = JsonSerializer.Deserialize<RuleNode>(node);
            if (rule is null || !RuleEvaluator.IsAllowed(rule.Rules, platform))
            {
                continue;
            }

            var raw = rule.Value;
            if (raw.ValueKind == JsonValueKind.String)
            {
                var text = raw.GetString();
                if (!string.IsNullOrEmpty(text))
                {
                    yield return Replace(text, placeholders);
                }
            }
            else if (raw.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in raw.EnumerateArray())
                {
                    var text = item.GetString();
                    if (!string.IsNullOrEmpty(text))
                    {
                        yield return Replace(text, placeholders);
                    }
                }
            }
        }
    }

    private static string BuildClasspath(LaunchOptions options)
    {
        var entries = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var platform = PlatformContext.CreateCurrent();

        foreach (var library in options.Json.Libraries ?? [])
        {
            if (!RuleEvaluator.IsAllowed(library.Rules, platform))
            {
                continue;
            }

            var artifact = library.Downloads?.Artifact;
            var artifactPath = artifact?.Path;

            // Fabric 等加载器的 profile 库只有 Maven 坐标与 url 字段，没有 downloads，需要补全路径。
            if (string.IsNullOrWhiteSpace(artifactPath) && library.Downloads is null && !string.IsNullOrWhiteSpace(library.Name))
            {
                try
                {
                    artifactPath = MavenHelper.ToRelativePath(library.Name);
                }
                catch (FormatException)
                {
                    continue;
                }
            }

            if (string.IsNullOrWhiteSpace(artifactPath))
            {
                continue;
            }

            var full = options.Paths.LibraryPath(artifactPath);
            if (seen.Add(full))
            {
                entries.Add(full);
            }
        }

        // 加载器版本继承父原版 jar：客户端 jar 用 jar 字段指向的版本。
        var client = options.Paths.VersionJarPath(options.Json.Jar ?? options.VersionId);
        if (seen.Add(client))
        {
            entries.Add(client);
        }

        return string.Join(Path.PathSeparator, entries);
    }

    private static Dictionary<string, string> BuildPlaceholders(
        LaunchOptions options,
        string classpath,
        string natives)
    {
        var paths = options.Paths;
        var session = options.Session;
        var json = options.Json;

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_player_name"] = session.Username,
            ["version_name"] = options.VersionId,
            ["game_directory"] = options.InstanceDir,
            ["assets_root"] = paths.Assets,
            ["game_assets"] = paths.Assets,
            ["assets_index_name"] = json.AssetIndex?.Id ?? json.Assets ?? "legacy",
            ["auth_uuid"] = session.Uuid,
            ["auth_access_token"] = session.AccessToken,
            ["user_type"] = session.UserType,
            ["version_type"] = "MChub",
            ["user_properties"] = "{}",
            ["clientid"] = string.Empty,
            ["auth_xuid"] = string.Empty,
            ["auth_session"] = session.AccessToken,
            ["natives_directory"] = natives,
            ["classpath"] = classpath,
            ["launcher_name"] = "MChub",
            ["launcher_version"] = "0.1.0",
        };
    }

    private static string Replace(string text, IReadOnlyDictionary<string, string> placeholders)
    {
        var result = text;
        foreach (var (key, value) in placeholders)
        {
            result = result.Replace("${" + key + "}", value, StringComparison.Ordinal);
        }

        return result;
    }

    private static void ApplyOverrides(List<string> arguments, LaunchOptions options)
    {
        if (options.Width is { } width && options.Height is { } height)
        {
            arguments.Add("--width");
            arguments.Add(width.ToString());
            arguments.Add("--height");
            arguments.Add(height.ToString());
        }

        if (!string.IsNullOrWhiteSpace(options.ServerAddress))
        {
            arguments.Add("--server");
            arguments.Add(options.ServerAddress);
            if (options.ServerPort is { } port)
            {
                arguments.Add("--port");
                arguments.Add(port.ToString());
            }
        }

        if (options.UseDemo)
        {
            arguments.Add("--demo");
        }
    }

    private sealed class RuleNode
    {
        [System.Text.Json.Serialization.JsonPropertyName("rules")]
        public List<Rule>? Rules { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("value")]
        public System.Text.Json.JsonElement Value { get; set; }
    }
}

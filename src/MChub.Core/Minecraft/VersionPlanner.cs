using MChub.Core.Download;
using MChub.Core.Models;
using MChub.Core.Paths;

namespace MChub.Core.Minecraft;

/// <summary>某版本的安装计划：任务列表 + 实际生效的库列表。</summary>
public sealed class VersionPlan
{
    public required string VersionId { get; init; }
    public required VersionJson Json { get; init; }
    public required string VersionDir { get; init; }

    public List<DownloadTaskItem> Tasks { get; } = [];
    public List<Library> AppliedLibraries { get; } = [];
}

/// <summary>把版本 JSON 转换成可下载任务（原版；加载器合并后续扩展）。</summary>
public static class VersionPlanner
{
    public static VersionPlan Create(
        VersionJson json,
        McPaths paths,
        string versionId,
        PlatformContext platform)
    {
        ArgumentNullException.ThrowIfNull(json);

        var plan = new VersionPlan
        {
            VersionId = versionId,
            Json = json,
            VersionDir = paths.VersionDir(versionId),
        };

        Directory.CreateDirectory(plan.VersionDir);

        AddClientJar(plan, paths, versionId);
        AddLibraries(plan, paths, platform);
        AddAssetIndex(plan, paths);
        AddLogging(plan, paths);
        return plan;
    }

    private static void AddClientJar(VersionPlan plan, McPaths paths, string versionId)
    {
        if (plan.Json.Downloads?.Client is not { Url.Length: > 0 } client)
        {
            return;
        }

        plan.Tasks.Add(new DownloadTaskItem
        {
            Url = client.Url,
            DestinationPath = paths.VersionJarPath(versionId),
            Sha1 = client.Sha1,
            Size = client.Size,
            Kind = DownloadKind.ClientJar,
            DisplayName = versionId + ".jar",
            Mirrors = MirrorUrls.MirrorsFor(client.Url),
        });
    }

    private static void AddLibraries(VersionPlan plan, McPaths paths, PlatformContext platform)
    {
        var nativesDir = paths.VersionNativesDir(plan.VersionId);

        foreach (var lib in plan.Json.Libraries)
        {
            if (!RuleEvaluator.IsAllowed(lib.Rules, platform))
            {
                continue;
            }

            plan.AppliedLibraries.Add(lib);

            // 1.13+ 的 natives 不再使用 natives 字典，而是把 classifier 直接写进 name，
            // 例如 org.lwjgl:lwjgl-glfw:3.3.3:natives-windows。这类库只在平台匹配时下载，
            // 并且必须解压到 natives 目录，否则 -Djava.library.path 是空目录。
            var classifier = ParseClassifier(lib.Name);
            if (classifier is not null && classifier.StartsWith("natives-", StringComparison.OrdinalIgnoreCase))
            {
                AddClassifierNative(plan, paths, lib, classifier, platform, nativesDir);
                continue;
            }

            var artifact = lib.Downloads?.Artifact;
            string? artifactPath = artifact?.Path;
            var artifactUrl = artifact?.Url;

            // 只有完全没有 downloads 字段的旧版本库，才按 Maven 坐标补全官方地址；
            // 现代库若 artifact 为空（例如只有 natives classifiers），不应猜测主 jar。
            if (artifact is null && lib.Downloads is null && !string.IsNullOrWhiteSpace(lib.Name))
            {
                artifactPath = MavenHelper.ToRelativePath(lib.Name);
                artifactUrl = MavenHelper.ToOfficialUrl(lib.Name, lib.Url);
            }

            if (!string.IsNullOrEmpty(artifactUrl) && !string.IsNullOrEmpty(artifactPath))
            {
                plan.Tasks.Add(new DownloadTaskItem
                {
                    Url = artifactUrl,
                    DestinationPath = paths.LibraryPath(artifactPath),
                    Sha1 = artifact?.Sha1,
                    Size = artifact?.Size,
                    Kind = DownloadKind.Library,
                    DisplayName = artifactPath,
                    Mirrors = MirrorUrls.MirrorsFor(artifactUrl),
                });
            }

            AddNative(plan, paths, lib, platform, nativesDir);
        }
    }

    private static void AddNative(
        VersionPlan plan,
        McPaths paths,
        Library lib,
        PlatformContext platform,
        string nativesDir)
    {
        if (lib.Natives is null
            || !lib.Natives.TryGetValue(platform.OsName, out var classifier)
            || string.IsNullOrEmpty(classifier))
        {
            return;
        }

        if (lib.Downloads?.Classifiers is not { } classifiers
            || !classifiers.TryGetValue(classifier, out var native)
            || string.IsNullOrEmpty(native.Url))
        {
            return;
        }

        var path = native.Path;
        if (string.IsNullOrEmpty(path))
        {
            try
            {
                path = MavenHelper.ToRelativePath(lib.Name + ":" + classifier);
            }
            catch (FormatException)
            {
                return;
            }
        }

        plan.Tasks.Add(new DownloadTaskItem
        {
            Url = native.Url,
            DestinationPath = paths.LibraryPath(path),
            Sha1 = native.Sha1,
            Size = native.Size,
            Kind = DownloadKind.Native,
            DisplayName = path,
            Mirrors = MirrorUrls.MirrorsFor(native.Url),
            ExtractTo = nativesDir,
            ExtractExclude = lib.Extract?.Exclude ?? [],
        });
    }

    /// <summary>处理 name 里直接带 :natives-* 的新版原生库。</summary>
    private static void AddClassifierNative(
        VersionPlan plan,
        McPaths paths,
        Library lib,
        string classifier,
        PlatformContext platform,
        string nativesDir)
    {
        if (!NativeMatchesPlatform(classifier, platform))
        {
            return;
        }

        DownloadInfo? native = lib.Downloads?.Artifact;
        if (native is null
            && lib.Downloads?.Classifiers is { } classifiers
            && classifiers.TryGetValue(classifier, out var classified))
        {
            native = classified;
        }

        string? url = native?.Url;
        string? path = native?.Path;

        if (string.IsNullOrEmpty(url) && !string.IsNullOrWhiteSpace(lib.Name))
        {
            try
            {
                path ??= MavenHelper.ToRelativePath(lib.Name);
                url = MavenHelper.ToOfficialUrl(lib.Name, lib.Url);
            }
            catch (FormatException)
            {
                return;
            }
        }

        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(path))
        {
            return;
        }

        plan.Tasks.Add(new DownloadTaskItem
        {
            Url = url,
            DestinationPath = paths.LibraryPath(path),
            Sha1 = native?.Sha1,
            Size = native?.Size,
            Kind = DownloadKind.Native,
            DisplayName = path,
            Mirrors = MirrorUrls.MirrorsFor(url),
            ExtractTo = nativesDir,
            ExtractExclude = lib.Extract?.Exclude ?? [],
        });
    }

    /// <summary>取出 Maven 坐标里的 classifier（如 natives-windows-x86），没有则 null。</summary>
    internal static string? ParseClassifier(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var parts = name.Split(':');
        if (parts.Length < 4)
        {
            return null;
        }

        var classifier = parts[3];
        var extension = classifier.IndexOf('@');
        return extension >= 0 ? classifier[..extension] : classifier;
    }

    /// <summary>
    /// 判断 natives classifier 是否适用于当前平台。
    /// Mojang 约定：不带架构后缀（natives-windows）= 64 位默认；
    /// 带后缀（natives-windows-x86 / -arm64）= 指定架构。
    /// </summary>
    internal static bool NativeMatchesPlatform(string classifier, PlatformContext platform)
    {
        if (!classifier.StartsWith("natives-", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parts = classifier["natives-".Length..].Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        var os = parts[0].ToLowerInvariant() switch
        {
            "windows" => "windows",
            "linux" => "linux",
            "macos" or "osx" => "osx",
            _ => null,
        };

        if (os is null || !string.Equals(os, platform.OsName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (parts.Length == 1)
        {
            return string.Equals(NormalizeArch(platform.OsArch), "x86_64", StringComparison.Ordinal);
        }

        var arch = parts[1].ToLowerInvariant() switch
        {
            "x86" or "i386" => "x86",
            "x64" or "x86_64" or "amd64" => "x86_64",
            "arm64" or "aarch64" => "arm64",
            "arm" => "arm",
            _ => null,
        };

        return arch is not null
            && string.Equals(arch, NormalizeArch(platform.OsArch), StringComparison.Ordinal);
    }

    private static string NormalizeArch(string arch)
        => arch.ToLowerInvariant() switch
        {
            "amd64" or "x64" => "x86_64",
            "aarch64" => "arm64",
            "i386" or "i686" => "x86",
            _ => arch.ToLowerInvariant(),
        };

    private static void AddAssetIndex(VersionPlan plan, McPaths paths)
    {
        if (plan.Json.AssetIndex is not { } index || string.IsNullOrEmpty(index.Url))
        {
            return;
        }

        plan.Tasks.Add(new DownloadTaskItem
        {
            Url = index.Url,
            DestinationPath = paths.AssetIndexPath(index.Id),
            Sha1 = index.Sha1,
            Size = index.Size,
            Kind = DownloadKind.AssetIndex,
            DisplayName = "assets/" + index.Id,
            Mirrors = MirrorUrls.MirrorsFor(index.Url),
        });
    }

    private static void AddLogging(VersionPlan plan, McPaths paths)
    {
        if (plan.Json.Logging?.Client?.File is not { } file || string.IsNullOrEmpty(file.Url))
        {
            return;
        }

        plan.Tasks.Add(new DownloadTaskItem
        {
            Url = file.Url,
            DestinationPath = Path.Combine(paths.LogConfigs, file.Path ?? "client.xml"),
            Sha1 = file.Sha1,
            Size = file.Size,
            Kind = DownloadKind.LogConfig,
            DisplayName = "log_configs/" + (file.Path ?? "client.xml"),
            Mirrors = MirrorUrls.MirrorsFor(file.Url),
        });
    }

    /// <summary>读取到资源索引后，生成所有资源对象的下载任务。</summary>
    public static List<DownloadTaskItem> CreateAssetTasks(McPaths paths, AssetIndexJson index)
    {
        var tasks = new List<DownloadTaskItem>(index.Objects.Count);
        foreach (var (name, obj) in index.Objects)
        {
            var url = $"https://resources.download.minecraft.net/{obj.Hash[..2]}/{obj.Hash}";
            tasks.Add(new DownloadTaskItem
            {
                Url = url,
                DestinationPath = paths.AssetObjectPath(obj.Hash),
                Sha1 = obj.Hash,
                Size = obj.Size,
                Kind = DownloadKind.AssetObject,
                DisplayName = name,
                Mirrors = MirrorUrls.MirrorsFor(url),
            });
        }

        return tasks;
    }
}

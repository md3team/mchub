using MChub.Core.Models;

namespace MChub.Core.Paths;

/// <summary>
/// MChub 目录规划。v6 起桌面壳把游戏目录（versions / libraries / assets）解析为
/// G:\MChub\minecraft，把数据根（java / logs / cache）解析为 G:\MChub\MD3；
/// DefaultDataRoot 仅作为数据根的缺省值保留（旧数据 G:\MChubData 由调用方按需回退扫描）。
/// 实例隔离：versions/{id}/（mods、saves、config、options.txt 等）或共享目录。
/// 全局共享：versions / libraries / assets / java；
/// </summary>
public sealed class McPaths
{
    public const string DefaultDataRoot = @"G:\MChub\MD3";

    public McPaths(string dataRoot)
    {
        if (string.IsNullOrWhiteSpace(dataRoot))
        {
            throw new ArgumentException("数据目录不能为空", nameof(dataRoot));
        }

        Root = Path.GetFullPath(dataRoot);
    }

    public string Root { get; }

    public string Versions => Path.Combine(Root, "versions");
    public string Libraries => Path.Combine(Root, "libraries");
    public string Assets => Path.Combine(Root, "assets");
    public string AssetsObjects => Path.Combine(Assets, "objects");
    public string AssetsIndexes => Path.Combine(Assets, "indexes");
    public string LogConfigs => Path.Combine(Assets, "log_configs");
    public string Java => Path.Combine(Root, "java");
    public string Instances => Path.Combine(Root, "instances");
    public string Downloads => Path.Combine(Root, "downloads");
    public string Cache => Path.Combine(Root, "cache");
    public string Logs => Path.Combine(Root, "logs");
    public string AssetObjectPath(string hash)
    {
        if (hash.Length < 2)
        {
            throw new ArgumentException("资源 hash 长度不足", nameof(hash));
        }

        return Path.Combine(AssetsObjects, hash[..2], hash);
    }

    public string AssetIndexPath(string id) => Path.Combine(AssetsIndexes, id + ".json");

    public string VersionDir(string id) => Path.Combine(Versions, id);
    public string VersionJsonPath(string id) => Path.Combine(VersionDir(id), id + ".json");
    public string VersionJarPath(string id) => Path.Combine(VersionDir(id), id + ".jar");
    public string VersionNativesDir(string id) => Path.Combine(VersionDir(id), "natives");

    public string LibraryPath(string relativePath) =>
        Path.Combine(Libraries, relativePath.Replace('/', Path.DirectorySeparatorChar));

    public string JavaDir(string component, int majorVersion) =>
        Path.Combine(Java, $"{component}-{majorVersion}");

    public string InstanceDir(string name) => Path.Combine(Instances, name);

    public InstanceLayout Instance(string name) => new() { Directory = InstanceDir(name) };

    /// <summary>创建数据根下所有共享目录。</summary>
    public void EnsureSharedDirectories()
    {
        Directory.CreateDirectory(Versions);
        Directory.CreateDirectory(Libraries);
        Directory.CreateDirectory(AssetsObjects);
        Directory.CreateDirectory(AssetsIndexes);
        Directory.CreateDirectory(LogConfigs);
        Directory.CreateDirectory(Java);
        Directory.CreateDirectory(Instances);
        Directory.CreateDirectory(Downloads);
        Directory.CreateDirectory(Cache);
        Directory.CreateDirectory(Logs);
    }

    /// <summary>校验实例名：非空，1~64 字符，不允许路径分隔符与 Windows 保留字符。</summary>
    public static bool IsValidInstanceName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 64)
        {
            return false;
        }

        if (name is "." or "..")
        {
            return false;
        }

        var invalid = Path.GetInvalidFileNameChars();
        return name.All(ch => !invalid.Contains(ch) && ch != '/' && ch != '\\');
    }
}

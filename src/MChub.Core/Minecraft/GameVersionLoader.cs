using System.Text.Json;
using MChub.Core.Models;
using MChub.Core.Paths;

namespace MChub.Core.Minecraft;

/// <summary>从磁盘读取版本 JSON，并按 inheritsFrom 递归合并父版本。</summary>
public static class GameVersionLoader
{
    /// <summary>读取合并后的版本描述；加载器版本会向上合并原版版本。</summary>
    public static VersionJson Load(McPaths paths, string versionId)
    {
        var own = Read(paths, versionId)
            ?? throw new FileNotFoundException($"未找到版本文件：{paths.VersionJsonPath(versionId)}");

        if (string.IsNullOrWhiteSpace(own.InheritsFrom))
        {
            return own;
        }

        var parent = Read(paths, own.InheritsFrom)
            ?? throw new FileNotFoundException($"未找到父版本 {own.InheritsFrom} 的版本文件");

        return VersionInheritance.Merge(parent, own);
    }

    /// <summary>只读取版本自身 JSON（未合并）。</summary>
    public static VersionJson? Read(McPaths paths, string versionId)
    {
        var path = paths.VersionJsonPath(versionId);
        if (!File.Exists(path))
        {
            return null;
        }

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<VersionJson>(json);
    }
}

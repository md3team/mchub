using System.IO.Compression;
using MChub.Core.Paths;

namespace MChub.Desktop;

/// <summary>
/// 版本 ZIP 导入导出：
/// 导出：把 versions/&lt;id&gt;/ 整目录打成一个 zip（含顶层 &lt;id&gt;/ 目录）到 &lt;minecraftDir&gt;\exports\&lt;id&gt;.zip。
/// 导入：识别两种结构——&lt;id&gt;/&lt;id&gt;.json（整版本目录）或根目录的 &lt;id&gt;.json（直接是版本目录内容），
/// 解压到 versions/&lt;id&gt;/（存在同名版本时覆盖文件）。
/// </summary>
internal static class VersionArchive
{
    public static (string VersionId, string VersionDir) Import(string zipPath, McPaths paths)
    {
        if (!File.Exists(zipPath))
        {
            throw new InvalidDataException("找不到压缩包：" + zipPath);
        }

        paths.EnsureSharedDirectories();

        using var zip = ZipFile.OpenRead(zipPath);
        var entries = zip.Entries
            .Where(e => !string.IsNullOrEmpty(e.Name))
            .Select(e => e.FullName.Replace('\\', '/'))
            .ToList();

        // 结构 1：<id>/<id>.json —— zip 根代表 versions 目录
        string? versionId = null;
        var parentIsVersionDir = false;
        foreach (var name in entries)
        {
            var parts = name.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 &&
                parts[1].EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetFileNameWithoutExtension(parts[1]), parts[0], StringComparison.OrdinalIgnoreCase))
            {
                versionId = parts[0];
                break;
            }
        }

        // 结构 2：根目录的 <id>.json —— zip 根就是版本目录内容
        if (versionId is null)
        {
            foreach (var name in entries)
            {
                var parts = name.Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 1 && parts[0].EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    versionId = Path.GetFileNameWithoutExtension(parts[0]);
                    parentIsVersionDir = true;
                    break;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(versionId) || !McPaths.IsValidInstanceName(versionId))
        {
            var isModpackImport = entries.Any(e => e.EndsWith("modrinth.index.json", StringComparison.OrdinalIgnoreCase))
                || entries.Any(e => e.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase));
            if (isModpackImport)
            {
                throw new InvalidDataException("这是一个整合包（Modrinth .mrpack 或 PCL 等启动器导出的导入包），不是 MChub 版本归档 ZIP。请到「整合包」页面点击「选择整合包文件…」导入。");
            }

            throw new InvalidDataException("压缩包里没有找到可用的版本 JSON（需要 <版本号>/<版本号>.json 或根目录的 <版本号>.json）。");
        }

        var versionDir = paths.VersionDir(versionId);
        var destinationRoot = parentIsVersionDir ? versionDir : paths.Versions;
        var fullRoot = Path.GetFullPath(destinationRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(destinationRoot);

        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                continue;
            }

            var relative = entry.FullName.Replace('\\', '/');
            var full = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("压缩包包含非法路径：" + relative);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            entry.ExtractToFile(full, overwrite: true);
        }

        return (versionId, versionDir);
    }

    public static string Export(string versionId, McPaths paths)
    {
        if (string.IsNullOrWhiteSpace(versionId) || !McPaths.IsValidInstanceName(versionId))
        {
            throw new ArgumentException("版本号不合法：" + versionId, nameof(versionId));
        }

        var versionDir = paths.VersionDir(versionId);
        if (!Directory.Exists(versionDir))
        {
            throw new InvalidOperationException($"找不到版本目录：{versionDir}");
        }

        var exports = Path.Combine(paths.Root, "exports");
        Directory.CreateDirectory(exports);
        var zipPath = Path.Combine(exports, versionId + ".zip");
        if (File.Exists(zipPath))
        {
            File.Delete(zipPath);
        }

        ZipFile.CreateFromDirectory(versionDir, zipPath, CompressionLevel.Optimal, includeBaseDirectory: true);
        return zipPath;
    }
}

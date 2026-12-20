namespace MChub.Desktop;

/// <summary>
/// 探测本机 PCL（Plain Craft Launcher 2）主程序，并推导它使用的 .minecraft 目录。
/// PCL 默认把 MC 文件夹放在主程序同目录的 .minecraft 下（与 PCL 源码 PageSelectLeft 的默认值一致）。
/// </summary>
public static class PclLocator
{
    public const string PclFileName = "Plain Craft Launcher 2.exe";

    /// <summary>返回探测到的 PCL 主程序绝对路径；找不到返回 null。</summary>
    public static string? Detect(ServerConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.PclPath) && File.Exists(config.PclPath))
        {
            return Path.GetFullPath(config.PclPath);
        }

        var all = new List<string>();
        foreach (var candidate in Candidates())
        {
            if (!File.Exists(candidate)) continue;
            var full = Path.GetFullPath(candidate);
            if (!all.Contains(full, StringComparer.OrdinalIgnoreCase))
            {
                all.Add(full);
            }
        }

        if (all.Count == 0)
        {
            return null;
        }

        // 优先选“同目录 .minecraft\versions 已有版本”的 PCL（通常是玩家实际在用的那个）
        foreach (var path in all)
        {
            if (HasInstalledVersions(path)) return path;
        }

        return all[0];
    }

    private static bool HasInstalledVersions(string pclPath)
    {
        try
        {
            var dir = Path.GetDirectoryName(pclPath);
            if (string.IsNullOrWhiteSpace(dir)) return false;
            var versions = Path.Combine(dir, ".minecraft", "versions");
            return Directory.Exists(versions) && Directory.EnumerateDirectories(versions).Any();
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 下载安装目标目录：优先用户显式设置的 MinecraftDir，否则使用 RootDir\minecraft（默认 G:\MChub\minecraft）。
    /// PCL 的 .minecraft 只用于探测/兼容提示，不再作为安装目标。
    /// </summary>
    public static string ResolveMinecraftDir(ServerConfig config, string? pclPath = null)
    {
        return config.ResolveMinecraftDir();
    }

    private static IEnumerable<string> Candidates()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1) 从 exe 所在目录向上找（开发目录、绿色版目录）
        var dir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        for (var i = 0; i < 5 && !string.IsNullOrEmpty(dir); i++)
        {
            foreach (var candidate in Variants(dir))
            {
                if (seen.Add(candidate)) yield return candidate;
            }

            dir = Path.GetDirectoryName(dir) ?? string.Empty;
        }

        // 2) 用户常见位置
        var fixedRoots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            @"G:\mc",
            @"G:\qita",
            @"G:\workbuddy\workbuddy2\PCL-main",
            @"G:\workbuddy\workbuddy2",
            @"D:\Users\LHJ20\Desktop",
        };

        foreach (var root in fixedRoots)
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            foreach (var candidate in Variants(root))
            {
                if (seen.Add(candidate)) yield return candidate;
            }

            // 常见启动器/整合包常放在一层子目录里
            string[] subDirs;
            try
            {
                subDirs = Directory.GetDirectories(root);
            }
            catch
            {
                continue;
            }

            foreach (var sub in subDirs)
            {
                foreach (var candidate in Variants(sub))
                {
                    if (seen.Add(candidate)) yield return candidate;
                }
            }
        }
    }

    private static IEnumerable<string> Variants(string directory)
    {
        yield return Path.Combine(directory, PclFileName);
        yield return Path.Combine(directory, "PCL", PclFileName);
        yield return Path.Combine(directory, "PCL-main", PclFileName);
        yield return Path.Combine(directory, "Plain Craft Launcher 2", PclFileName);
    }

    /// <summary>列出探测到的全部候选（去重），供界面选择。</summary>
    public static IReadOnlyList<string> DetectAll(ServerConfig config)
    {
        var result = new List<string>();
        if (!string.IsNullOrWhiteSpace(config.PclPath) && File.Exists(config.PclPath))
        {
            result.Add(Path.GetFullPath(config.PclPath));
        }

        foreach (var candidate in Candidates())
        {
            if (!File.Exists(candidate)) continue;
            var full = Path.GetFullPath(candidate);
            if (!result.Contains(full, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(full);
            }
        }

        return result;
    }
}

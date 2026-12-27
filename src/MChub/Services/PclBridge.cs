using System.Diagnostics;
using MChub.Core.Models;

namespace MChub.Services;

/// <summary>
/// 与 PCL 可执行程序的桥接层（MChub 自研启动为默认路径，PCL 仅作备用入口）。
/// 重要约束：PCL 的命令行仅支持 --update / --gpu / --memory / --wait，
/// 没有 headless 启动接口，因此这里只做「探测 + 只读扫描 + 拉起窗口」。
/// </summary>
public static class PclBridge
{
    private const string PclExeName = "Plain Craft Launcher 2.exe";

    public static string? FindPcl(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
        {
            return configuredPath;
        }

        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        for (var level = 0; level < 7 && dir is not null; level++, dir = dir.Parent)
        {
            var inPclFolder = Path.Combine(dir.FullName, "PCL-main", PclExeName);
            if (File.Exists(inPclFolder)) return inPclFolder;

            var sibling = Path.Combine(dir.FullName, PclExeName);
            if (File.Exists(sibling)) return sibling;
        }

        return null;
    }

    /// <summary>只读列出 PCL 的默认实例（.minecraft/versions）与可选独立实例目录。</summary>
    public static IReadOnlyList<InstanceInfo> ListInstances(string pclPath)
    {
        var root = Path.GetDirectoryName(pclPath);
        if (string.IsNullOrEmpty(root)) return Array.Empty<InstanceInfo>();

        var result = new List<InstanceInfo>();
        Scan(Path.Combine(root, ".minecraft", "versions"), "PCL 默认", result);
        Scan(Path.Combine(root, "versions"), "PCL 独立", result);
        return result;
    }

    private static void Scan(string directory, string source, List<InstanceInfo> result)
    {
        if (!Directory.Exists(directory)) return;
        foreach (var folder in Directory.EnumerateDirectories(directory))
        {
            var name = Path.GetFileName(folder);
            var ready = File.Exists(Path.Combine(folder, name + ".jar"));
            result.Add(new InstanceInfo(name, folder, source, name, ready));
        }
    }

    public static bool Launch(string pclPath)
    {
        if (!File.Exists(pclPath)) return false;
        var startInfo = new ProcessStartInfo
        {
            FileName = pclPath,
            WorkingDirectory = Path.GetDirectoryName(pclPath) ?? Environment.CurrentDirectory,
            UseShellExecute = true
        };
        return Process.Start(startInfo) is not null;
    }
}

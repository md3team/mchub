using System.Diagnostics;
using System.Text.RegularExpressions;
using MChub.Core.Paths;

namespace MChub.Core.Java;

/// <summary>一个可用的 Java 运行时。</summary>
public sealed record JavaRuntime(string Path, int MajorVersion, string Vendor, bool IsJdk);

/// <summary>在 PATH 与常见安装位置探测 Java。</summary>
public static class JavaLocator
{
    private static readonly string[] KnownRoots =
    [
        @"C:\Program Files\Java",
        @"C:\Program Files\Eclipse Adoptium",
        @"C:\Program Files\Microsoft",
        @"C:\Program Files\Zulu",
        @"C:\Program Files\BellSoft",
        @"C:\Program Files\Semeru",
        @"C:\Program Files\RedHat",
        @"C:\Program Files (x86)\Java",
        @"C:\Program Files (x86)\Eclipse Adoptium",
        @"C:\Program Files (x86)\Microsoft",
    ];

    /// <summary>旧版数据根下的 Java 目录：仅作扫描后备（v6 默认数据根是 G:\MChub\MD3，java 在 MD3\java）。</summary>
    private static readonly string[] LegacyJavaRoots =
    [
        @"G:\MChubData\java",
        @"G:\mc\java",
    ];

    public static IReadOnlyList<JavaRuntime> Scan(McPaths? paths = null)
    {
        var results = new List<JavaRuntime>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var exe in EnumerateCandidates(paths))
        {
            if (!seen.Add(exe))
            {
                continue;
            }

            var runtime = Probe(exe);
            if (runtime is not null)
            {
                results.Add(runtime);
            }
        }

        return results
            .OrderByDescending(r => r.MajorVersion)
            .ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>优先返回主版本完全匹配的运行时；没有匹配时返回已安装的最高版本。</summary>
    public static JavaRuntime? FindInstalled(int requiredMajor, McPaths? paths = null)
    {
        var all = Scan(paths);
        return all.FirstOrDefault(r => r.MajorVersion == requiredMajor) ?? all.FirstOrDefault();
    }

    public static JavaRuntime? Probe(string javaExe)
    {
        if (!File.Exists(javaExe))
        {
            return null;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = javaExe,
                ArgumentList = { "-version" },
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            });

            if (process is null)
            {
                return null;
            }

            var stderrTask = process.StandardError.ReadToEndAsync();
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(5000))
            {
                try { process.Kill(); } catch { /* ignore */ }
                return null;
            }

            var output = stderrTask.GetAwaiter().GetResult() + "\n" + stdoutTask.GetAwaiter().GetResult();
            var match = Regex.Match(output, "version \"([^\"]+)\"");
            if (!match.Success)
            {
                return null;
            }

            var version = match.Groups[1].Value;
            int major;
            if (version.StartsWith("1.", StringComparison.Ordinal))
            {
                major = int.Parse(new string(version[2..].TakeWhile(char.IsDigit).ToArray()));
            }
            else
            {
                major = int.Parse(new string(version.TakeWhile(char.IsDigit).ToArray()));
            }

            var vendor = output.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) ? "Microsoft Build of OpenJDK"
                : output.Contains("Temurin", StringComparison.OrdinalIgnoreCase) ? "Eclipse Temurin"
                : output.Contains("Zulu", StringComparison.OrdinalIgnoreCase) ? "Azul Zulu"
                : output.Contains("Liberica", StringComparison.OrdinalIgnoreCase) ? "BellSoft Liberica"
                : "OpenJDK";

            var isJdk = File.Exists(Path.Combine(Path.GetDirectoryName(javaExe)!, "javac.exe"));
            return new JavaRuntime(javaExe, major, vendor, isJdk);
        }
        catch
        {
            return null;
        }
    }

    private static IEnumerable<string> EnumerateCandidates(McPaths? paths)
    {
        var pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var exe = Path.Combine(dir.Trim(), "java.exe");
            if (File.Exists(exe))
            {
                yield return exe;
            }
        }

        var localPrograms = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
        var roots = KnownRoots.Append(localPrograms)
            .Where(r => !string.IsNullOrWhiteSpace(r) && Directory.Exists(r));

        foreach (var root in roots)
        {
            // 一层：C:\Program Files\Java\jdk-21\bin\java.exe 或 C:\Program Files\Eclipse Adoptium\jdk-21.0.5\bin\java.exe
            foreach (var directory in SafeDirectories(root))
            {
                var exe = Path.Combine(directory, "bin", "java.exe");
                if (File.Exists(exe))
                {
                    yield return exe;
                }

                // 两层：C:\Program Files\Microsoft\jdk-21.0.5\bin\java.exe
                foreach (var nested in SafeDirectories(directory))
                {
                    var nestedExe = Path.Combine(nested, "bin", "java.exe");
                    if (File.Exists(nestedExe))
                    {
                        yield return nestedExe;
                    }
                }
            }
        }

        if (paths is not null)
        {
            foreach (var exe in EnumerateUnder(paths.Java))
            {
                yield return exe;
            }
        }

        // 旧数据根（G:\MChubData\java 等）只作后备扫描
        foreach (var legacyRoot in LegacyJavaRoots)
        {
            foreach (var exe in EnumerateUnder(legacyRoot))
            {
                yield return exe;
            }
        }
    }

    private static IEnumerable<string> EnumerateUnder(string root)
    {
        if (!Directory.Exists(root))
        {
            yield break;
        }

        foreach (var directory in SafeDirectories(root))
        {
            var exe = Path.Combine(directory, "bin", "java.exe");
            if (File.Exists(exe))
            {
                yield return exe;
            }

            foreach (var nested in SafeDirectories(directory))
            {
                var nestedExe = Path.Combine(nested, "bin", "java.exe");
                if (File.Exists(nestedExe))
                {
                    yield return nestedExe;
                }
            }
        }
    }

    private static IEnumerable<string> SafeDirectories(string root)
    {
        try
        {
            return Directory.GetDirectories(root);
        }
        catch
        {
            return [];
        }
    }
}

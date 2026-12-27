using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using MChub.Core.Models;

namespace MChub.Core.Minecraft;

/// <summary>当前运行平台上下文，用于评估版本 JSON 中的 rules。</summary>
public sealed record PlatformContext(
    string OsName,
    string OsArch,
    string? OsVersion = null,
    IReadOnlyDictionary<string, bool>? Features = null)
{
    public static PlatformContext CreateCurrent(IReadOnlyDictionary<string, bool>? features = null)
    {
        var osName = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsMacOS() ? "osx"
            : "linux";

        var arch = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "x86",
            _ => "x86_64",
        };

        var osVersion = OperatingSystem.IsWindows() ? Environment.OSVersion.Version.ToString() : null;
        return new PlatformContext(osName, arch, osVersion, features);
    }
}

/// <summary>Mojang 版本 JSON 的规则匹配（os / arch / version / features）。</summary>
public static class RuleEvaluator
{
    /// <summary>没有 rules 表示允许；有 rules 时从 disallow 开始，按顺序应用匹配项的 action。</summary>
    public static bool IsAllowed(IReadOnlyList<Rule>? rules, PlatformContext platform)
    {
        if (rules is null || rules.Count == 0)
        {
            return true;
        }

        var allowed = false;
        foreach (var rule in rules)
        {
            if (!IsRuleMatch(rule, platform))
            {
                continue;
            }

            allowed = string.Equals(rule.Action, "allow", StringComparison.OrdinalIgnoreCase);
        }

        return allowed;
    }

    private static bool IsRuleMatch(Rule rule, PlatformContext platform)
    {
        if (rule.Os is { } os && !IsOsMatch(os, platform))
        {
            return false;
        }

        if (rule.Features is { Count: > 0 } features)
        {
            foreach (var (key, required) in features)
            {
                var actual = platform.Features is not null
                    && platform.Features.TryGetValue(key, out var enabled)
                    && enabled;
                if (actual != required)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool IsOsMatch(OsRule os, PlatformContext platform)
    {
        if (!string.IsNullOrEmpty(os.Name)
            && !string.Equals(os.Name, platform.OsName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(os.Arch)
            && !string.Equals(NormalizeArch(os.Arch), NormalizeArch(platform.OsArch), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(os.Version))
        {
            try
            {
                if (!Regex.IsMatch(platform.OsVersion ?? string.Empty, os.Version))
                {
                    return false;
                }
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        return true;
    }

    private static string NormalizeArch(string arch) => arch.ToLowerInvariant() switch
    {
        "amd64" or "x64" or "x86_64" => "x86_64",
        "x86" or "i386" or "i686" => "x86",
        _ => arch.ToLowerInvariant(),
    };
}

namespace MChub.Core.Minecraft;

/// <summary>Maven 坐标辅助：group:artifact:version[:classifier] → 相对路径 / 官方地址。</summary>
public static class MavenHelper
{
    public const string OfficialLibrariesBase = "https://libraries.minecraft.net/";

    public static string ToRelativePath(string name)
    {
        var parts = name.Split(':');
        if (parts.Length < 3)
        {
            throw new FormatException($"无效的 Maven 坐标：{name}");
        }

        var group = parts[0].Replace('.', '/');
        var artifact = parts[1];
        var version = parts[2];
        var classifier = parts.Length >= 4 && !string.IsNullOrEmpty(parts[3]) ? "-" + parts[3] : string.Empty;
        return $"{group}/{artifact}/{version}/{artifact}-{version}{classifier}.jar";
    }

    public static string ToOfficialUrl(string name, string? baseUrl = null)
    {
        var root = string.IsNullOrWhiteSpace(baseUrl) ? OfficialLibrariesBase : baseUrl.TrimEnd('/') + "/";
        return root + ToRelativePath(name);
    }
}

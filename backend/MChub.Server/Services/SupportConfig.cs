using MChub.Server.Data;

namespace MChub.Server.Services;

/// <summary>
/// Support 配置读取（Support:Codes / Support:Usernames），兼容 JSON 数组与逗号分隔字符串两种写法。
/// </summary>
public static class SupportConfig
{
    public const string DefaultCode = "mchub-md3-support";
    public const string DefaultUsername = "kuaite15";

    public static (string[] Codes, string[] Usernames) Read(IConfiguration configuration)
    {
        var codes = ReadList(configuration.GetSection("Support:Codes"), DefaultCode);
        var usernames = ReadList(configuration.GetSection("Support:Usernames"), DefaultUsername);
        return (codes, usernames);
    }

    private static string[] ReadList(IConfigurationSection section, string fallback)
    {
        if (section.Value is not null)
        {
            // 逗号分隔字符串（例如环境变量 Support__Codes="a,b"）
            return section.Value
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(v => v.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        var children = section.GetChildren().ToList();
        if (children.Count == 0)
        {
            // 配置段缺失时使用内置默认值
            return new[] { fallback };
        }

        return children
            .Select(c => c.Value?.Trim())
            .Where(v => !string.IsNullOrEmpty(v))
            .Select(v => v!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static bool IsSupportUsername(string username, IReadOnlyCollection<string> usernames)
        => usernames.Any(u => string.Equals(u, username, StringComparison.OrdinalIgnoreCase));

    /// <summary>用户名在 Support:Usernames 中且尚未标记时自动标记为 Support，返回是否有改动。</summary>
    public static bool EnsureSupport(User user, IReadOnlyCollection<string> usernames)
    {
        if (user.IsSupport || !IsSupportUsername(user.Username, usernames))
        {
            return false;
        }

        user.IsSupport = true;
        return true;
    }
}

using MChub.Server.Data;

namespace MChub.Server.Services;

/// <summary>管理员名单（v7.0）：按用户名判定，不开放注册管理员，仅这 3 位拥有管理权限。</summary>
public static class AdminConfig
{
    public static readonly string[] Usernames = { "LuHongJian", "Kuaite_15", "HcYOYO" };

    public static bool IsAdminUsername(string? username)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            return false;
        }

        var name = username.Trim();
        return Usernames.Any(u => string.Equals(u, name, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsAdmin(User? user) => user is not null && IsAdminUsername(user.Username);
}

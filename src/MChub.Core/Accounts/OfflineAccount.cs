using System.Security.Cryptography;
using System.Text;

namespace MChub.Core.Accounts;

/// <summary>一次游戏会话的账号信息。离线会话不包含任何正版凭据。</summary>
public sealed record GameSession(string Username, string Uuid, string AccessToken, string UserType);

/// <summary>离线账号：仅在本地生成用户名与 UUID，绝不注入任何 Authlib 或伪造正版验证。</summary>
public static class OfflineAccount
{
    public static GameSession Create(string username)
    {
        var name = NormalizeUsername(username);
        return new GameSession(name, OfflineUuid(name), Guid.NewGuid().ToString("N"), "legacy");
    }

    public static string NormalizeUsername(string? username)
    {
        var name = (username ?? string.Empty).Trim();
        if (name.Length is 0 or > 16)
        {
            throw new ArgumentException("离线用户名长度需为 1–16 个字符。", nameof(username));
        }

        foreach (var c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '_')
            {
                throw new ArgumentException("离线用户名只能包含字母、数字和下划线。", nameof(username));
            }
        }

        return name;
    }

    /// <summary>离线 UUID：MD5("OfflinePlayer:" + name)，与官方启动器的离线标识一致。</summary>
    public static string OfflineUuid(string username)
    {
        var hex = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes("OfflinePlayer:" + username))).ToLowerInvariant();
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
    }
}

using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MChub.Server.Data;

namespace MChub.Server.Auth;

public sealed class JwtOptions
{
    public string Secret { get; set; } = string.Empty;

    public string Issuer { get; set; } = "MChub";

    public int AccessTokenMinutes { get; set; } = 120;
}

/// <summary>最小 HS256 JWT 实现（不引入额外身份框架，密钥由配置/环境变量提供）。</summary>
public sealed class JwtService
{
    private readonly JwtOptions _options;
    private readonly byte[] _key;

    public JwtService(IOptions<JwtOptions> options)
    {
        _options = options.Value;
        if (string.IsNullOrWhiteSpace(_options.Secret) || _options.Secret.Length < 32)
        {
            throw new InvalidOperationException("Jwt:Secret 未配置或长度不足 32 字符。");
        }

        _key = Encoding.UTF8.GetBytes(_options.Secret);
    }

    public string CreateAccessToken(User user)
    {
        var header = Base64Url(Encoding.UTF8.GetBytes("""{"alg":"HS256","typ":"JWT"}"""));
        var now = DateTimeOffset.UtcNow;
        var payload = new Dictionary<string, object>
        {
            ["sub"] = user.Id.ToString(),
            ["name"] = user.Username,
            ["tv"] = user.TokenVersion,
            ["iss"] = _options.Issuer,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = now.AddMinutes(_options.AccessTokenMinutes).ToUnixTimeSeconds(),
        };
        var payloadPart = Base64Url(JsonSerializer.SerializeToUtf8Bytes(payload));
        var signingInput = header + "." + payloadPart;
        var signature = Base64Url(System.Security.Cryptography.HMACSHA256.HashData(_key, Encoding.ASCII.GetBytes(signingInput)));
        return signingInput + "." + signature;
    }

    public bool TryValidate(string token, out Guid userId)
        => TryValidate(token, out userId, out _);

    public bool TryValidate(string token, out Guid userId, out int tokenVersion)
    {
        userId = Guid.Empty;
        tokenVersion = 0;
        var parts = token.Split('.');
        if (parts.Length != 3)
        {
            return false;
        }

        var signingInput = parts[0] + "." + parts[1];
        var expected = Base64Url(System.Security.Cryptography.HMACSHA256.HashData(_key, Encoding.ASCII.GetBytes(signingInput)));
        if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(expected),
                Encoding.ASCII.GetBytes(parts[2])))
        {
            return false;
        }

        using var document = JsonDocument.Parse(FromBase64Url(parts[1]));
        var root = document.RootElement;
        if (!root.TryGetProperty("exp", out var exp) || exp.GetInt64() < DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            return false;
        }

        if (!root.TryGetProperty("sub", out var sub) || !Guid.TryParse(sub.GetString(), out userId))
        {
            return false;
        }

        if (root.TryGetProperty("tv", out var tv) && tv.ValueKind == JsonValueKind.Number && tv.TryGetInt32(out var version))
        {
            tokenVersion = version;
        }

        return true;
    }

    private static string Base64Url(byte[] data)
        => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string text)
    {
        var padded = text.Replace('-', '+').Replace('_', '/');
        padded = (padded.Length % 4) switch
        {
            2 => padded + "==",
            3 => padded + "=",
            _ => padded,
        };
        return Convert.FromBase64String(padded);
    }
}

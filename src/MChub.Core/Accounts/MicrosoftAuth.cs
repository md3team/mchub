using System.Net.Http.Json;
using System.Text.Json;

namespace MChub.Core.Accounts;

/// <summary>微软设备代码登录的中间信息。</summary>
public sealed record DeviceCodeInfo(
    string DeviceCode,
    string UserCode,
    string VerificationUri,
    int ExpiresIn,
    int Interval,
    string Message);

public sealed record MicrosoftLoginResult(GameSession Session, string RefreshToken);

public sealed class MicrosoftAuthException(string message) : Exception(message);

/// <summary>
/// 微软正版登录（设备代码流）→ Xbox Live → XSTS → Minecraft Services。
/// 全程只使用微软官方 OAuth 与 Minecraft 官方接口，不注入任何第三方验证。
/// </summary>
public sealed class MicrosoftAuth
{
    private const string DeviceCodeEndpoint = "https://login.microsoftonline.com/consumers/oauth2/v2.0/devicecode";
    private const string TokenEndpoint = "https://login.microsoftonline.com/consumers/oauth2/v2.0/token";
    private const string XblEndpoint = "https://user.auth.xboxlive.com/user/authenticate";
    private const string XstsEndpoint = "https://xsts.auth.xboxlive.com/xsts/authorize";
    private const string McLoginEndpoint = "https://api.minecraftservices.com/authentication/login_with_xbox";
    private const string McProfileEndpoint = "https://api.minecraftservices.com/minecraft/profile";

    private readonly HttpClient _http;

    public MicrosoftAuth(HttpClient? httpClient = null)
    {
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
    }

    public async Task<DeviceCodeInfo> StartDeviceCodeAsync(string clientId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            throw new MicrosoftAuthException("未配置 Microsoft Client ID，无法开始正版登录。请在设置中填写 Azure 应用的客户端 ID。");
        }

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["scope"] = "XboxLive.signin offline_access",
        });

        using var response = await _http.PostAsync(DeviceCodeEndpoint, content, cancellationToken).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new MicrosoftAuthException($"设备代码请求失败（{(int)response.StatusCode}）：{text}");
        }

        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        return new DeviceCodeInfo(
            root.GetProperty("device_code").GetString()!,
            root.GetProperty("user_code").GetString()!,
            root.GetProperty("verification_uri").GetString()!,
            root.GetProperty("expires_in").GetInt32(),
            root.TryGetProperty("interval", out var interval) ? interval.GetInt32() : 5,
            root.TryGetProperty("message", out var message) ? message.GetString() ?? string.Empty : string.Empty);
    }

    public async Task<MicrosoftLoginResult> WaitForLoginAsync(
        string clientId,
        DeviceCodeInfo info,
        Action<string>? onStatus = null,
        CancellationToken cancellationToken = default)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(info.ExpiresIn);
        var interval = Math.Max(1, info.Interval);

        while (DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(interval), cancellationToken).ConfigureAwait(false);

            var poll = await PollTokenAsync(clientId, info.DeviceCode, cancellationToken).ConfigureAwait(false);
            if (poll.AccessToken is not null)
            {
                onStatus?.Invoke("已获得微软令牌，正在连接 Xbox Live…");
                var refreshToken = poll.RefreshToken ?? string.Empty;
                return await AuthenticateChainAsync(poll.AccessToken, refreshToken, onStatus, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (string.Equals(poll.Error, "authorization_pending", StringComparison.Ordinal))
            {
                onStatus?.Invoke("等待浏览器授权…");
                continue;
            }

            if (string.Equals(poll.Error, "slow_down", StringComparison.Ordinal))
            {
                interval += 5;
                continue;
            }

            throw new MicrosoftAuthException($"微软登录失败：{poll.Error} {poll.ErrorDescription}".Trim());
        }

        throw new MicrosoftAuthException("设备代码已过期，请重新开始登录。");
    }

    private async Task<(string? AccessToken, string? RefreshToken, string? Error, string? ErrorDescription)>
        PollTokenAsync(string clientId, string deviceCode, CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
            ["client_id"] = clientId,
            ["device_code"] = deviceCode,
        });

        using var response = await _http.PostAsync(TokenEndpoint, content, cancellationToken).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;

        if (response.IsSuccessStatusCode && root.TryGetProperty("access_token", out var accessToken))
        {
            return (
                accessToken.GetString(),
                root.TryGetProperty("refresh_token", out var refresh) ? refresh.GetString() : null,
                null,
                null);
        }

        return (
            null,
            null,
            root.TryGetProperty("error", out var error) ? error.GetString() : "unknown",
            root.TryGetProperty("error_description", out var description) ? description.GetString() : null);
    }

    private async Task<MicrosoftLoginResult> AuthenticateChainAsync(
        string microsoftToken,
        string refreshToken,
        Action<string>? onStatus,
        CancellationToken cancellationToken)
    {
        onStatus?.Invoke("正在通过 Xbox Live 认证…");
        var xbl = await PostJsonAsync(
            XblEndpoint,
            new
            {
                Properties = new
                {
                    AuthMethod = "RPS",
                    SiteName = "user.auth.xboxlive.com",
                    RpsTicket = "d=" + microsoftToken,
                },
                RelyingParty = "http://auth.xboxlive.com",
                TokenType = "JWT",
            },
            cancellationToken).ConfigureAwait(false);

        var xblToken = xbl.GetProperty("Token").GetString()!;
        var uhs = xbl.GetProperty("DisplayClaims").GetProperty("xui")[0].GetProperty("uhs").GetString()!;

        onStatus?.Invoke("正在获取 XSTS 令牌…");
        var xsts = await PostJsonAsync(
            XstsEndpoint,
            new
            {
                Properties = new
                {
                    SandboxId = "RETAIL",
                    UserTokens = new[] { xblToken },
                },
                RelyingParty = "rp://api.minecraftservices.com/",
                TokenType = "JWT",
            },
            cancellationToken).ConfigureAwait(false);

        var xstsToken = xsts.GetProperty("Token").GetString()!;
        if (xsts.TryGetProperty("DisplayClaims", out var claims)
            && claims.TryGetProperty("xui", out var xui)
            && xui.GetArrayLength() > 0)
        {
            uhs = xui[0].GetProperty("uhs").GetString()!;
        }

        onStatus?.Invoke("正在登录 Minecraft 服务…");
        var mc = await PostJsonAsync(
            McLoginEndpoint,
            new { identityToken = $"XBL3.0 x={uhs};{xstsToken}" },
            cancellationToken).ConfigureAwait(false);

        var mcToken = mc.GetProperty("access_token").GetString()!;

        onStatus?.Invoke("正在读取 Minecraft 档案…");
        using var profileRequest = new HttpRequestMessage(HttpMethod.Get, McProfileEndpoint);
        profileRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", mcToken);
        using var profileResponse = await _http.SendAsync(profileRequest, cancellationToken).ConfigureAwait(false);
        var profileText = await profileResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!profileResponse.IsSuccessStatusCode)
        {
            throw new MicrosoftAuthException(
                $"读取 Minecraft 档案失败（{(int)profileResponse.StatusCode}）：{profileText}。该账号可能未购买 Minecraft。");
        }

        using var profile = JsonDocument.Parse(profileText);
        var id = profile.RootElement.GetProperty("id").GetString()!;
        var name = profile.RootElement.GetProperty("name").GetString()!;

        return new MicrosoftLoginResult(
            new GameSession(name, FormatUuid(id), mcToken, "msa"),
            refreshToken);
    }

    private async Task<JsonElement> PostJsonAsync(string url, object payload, CancellationToken cancellationToken)
    {
        using var content = JsonContent.Create(payload);
        using var response = await _http.PostAsync(url, content, cancellationToken).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new MicrosoftAuthException($"请求失败（{(int)response.StatusCode}）：{url} — {text}");
        }

        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static string FormatUuid(string raw)
    {
        if (raw.Length != 32)
        {
            return raw;
        }

        return $"{raw[..8]}-{raw[8..12]}-{raw[12..16]}-{raw[16..20]}-{raw[20..]}";
    }
}

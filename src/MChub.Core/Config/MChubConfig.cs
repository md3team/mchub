using MChub.Core.Paths;

namespace MChub.Core.Config;

/// <summary>MChub 纯本地配置（对应 config.json），不含任何服务端密钥。</summary>
public sealed class MChubConfig
{
    public string DataRoot { get; set; } = McPaths.DefaultDataRoot;

    public string? PclExecutablePath { get; set; }

    public bool AgreementAccepted { get; set; }
    public string AgreementVersion { get; set; } = string.Empty;

    public bool MirrorFallbackEnabled { get; set; } = true;

    /// <summary>Azure 应用的 Client ID，由用户在设置中填写；未填写时禁用微软登录。</summary>
    public string? MicrosoftClientId { get; set; }

    /// <summary>offline | microsoft。</summary>
    public string AccountMode { get; set; } = "offline";
    public string OfflineUsername { get; set; } = "Player";
    public string? MicrosoftUsername { get; set; }
    public string? MicrosoftUuid { get; set; }

    /// <summary>微软登录后缓存的 access token，仅本机使用，不写日志。</summary>
    public string? MicrosoftAccessToken { get; set; }

    /// <summary>微软登录后缓存的 refresh token，仅本机使用，不写日志。</summary>
    public string? MicrosoftRefreshToken { get; set; }

    public string? SelectedInstance { get; set; }
    public string? SelectedVersion { get; set; }

    /// <summary>MChub 平台后端地址，例如 http://127.0.0.1:5080。</summary>
    public string ServerBaseUrl { get; set; } = "http://127.0.0.1:5080";

    /// <summary>平台账号登录后缓存的令牌，仅本机使用。</summary>
    public string? ServerAccessToken { get; set; }
    public string? ServerRefreshToken { get; set; }
    public string? ServerUserId { get; set; }
    public string? ServerUsername { get; set; }
    public string? ServerEmail { get; set; }

    public int MaxConnections { get; set; } = 8;
    public int ChunkSizeKb { get; set; } = 1024;
    public int MemoryMb { get; set; } = 4096;
    public string? JavaPathOverride { get; set; }
    public bool AutoDownloadJava { get; set; } = true;

    public string Theme { get; set; } = "dark";

    public MChubConfig Clone()
    {
        return (MChubConfig)MemberwiseClone();
    }
}

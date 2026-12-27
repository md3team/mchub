using MChub.Core.Accounts;
using MChub.Core.Config;
using MChub.Core.Download;
using MChub.Core.Instances;
using MChub.Core.Java;
using MChub.Core.Minecraft;
using MChub.Core.Mods;
using MChub.Core.Models;
using MChub.Core.Paths;
using MChub.Core.Social;

namespace MChub.Services;

/// <summary>应用级服务容器：配置、数据目录、下载器、实例与账号。</summary>
public sealed class AppServices
{
    public static AppServices Current { get; } = new();

    private AppServices()
    {
        Modrinth = new ModrinthClient(Http);
        Server = new ServerClient(Http);
    }

    public ConfigStore Store { get; } = new();

    public MChubConfig Config { get; private set; } = new();

    public McPaths Paths { get; private set; } = new(McPaths.DefaultDataRoot);

    public HttpClient Http { get; } = new() { Timeout = Timeout.InfiniteTimeSpan };

    public DownloadEngine Downloads { get; private set; } = null!;

    public VersionInstaller Installer { get; private set; } = null!;

    public InstanceManager Instances { get; private set; } = null!;

    public JavaDownloader JavaDownloader { get; } = new();

    public MicrosoftAuth Microsoft { get; } = new();

    public FabricInstaller Fabric { get; private set; } = null!;

    public ForgeInstaller Forge { get; private set; } = null!;

    public ModrinthClient Modrinth { get; }

    public ModManager Mods { get; } = new();

    /// <summary>MChub 平台账号与社交 API 客户端。</summary>
    public ServerClient Server { get; }

    /// <summary>当前登录的平台账号，未登录时为 null。</summary>
    public ServerUser? HubUser { get; private set; }

    public event EventHandler? HubAccountChanged;

    public VersionManifest? Manifest { get; set; }

    public string? ManifestSource { get; set; }

    public void Initialize()
    {
        Config = Store.Load();
        Paths = new McPaths(Config.DataRoot);
        Paths.EnsureSharedDirectories();
        Downloads = new DownloadEngine(Config.MaxConnections, Config.ChunkSizeKb, Http);
        Installer = new VersionInstaller(Downloads);
        Instances = new InstanceManager(Paths);
        Fabric = new FabricInstaller(Http, Downloads);
        Forge = new ForgeInstaller(Http);
        Server.BaseUrl = Config.ServerBaseUrl;
        Server.AccessToken = Config.ServerAccessToken;
    }

    public void SaveConfig() => Store.Save(Config);

    /// <summary>应用登录成功后的会话（保存令牌并通知界面）。</summary>
    public void ApplyHubAuth(ServerAuth auth)
    {
        Server.AccessToken = auth.AccessToken;
        HubUser = auth.User;
        Config.ServerAccessToken = auth.AccessToken;
        Config.ServerRefreshToken = auth.RefreshToken;
        Config.ServerUserId = auth.User.Id.ToString();
        Config.ServerUsername = auth.User.Username;
        Config.ServerEmail = auth.User.Email;
        SaveConfig();
        HubAccountChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>退出平台账号，清空本机令牌。</summary>
    public void ClearHubAccount()
    {
        Server.AccessToken = null;
        HubUser = null;
        Config.ServerAccessToken = null;
        Config.ServerRefreshToken = null;
        Config.ServerUserId = null;
        Config.ServerUsername = null;
        Config.ServerEmail = null;
        SaveConfig();
        HubAccountChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>用最新的服务端资料更新本机状态。</summary>
    public void UpdateHubUser(ServerUser user)
    {
        HubUser = user;
        Config.ServerUsername = user.Username;
        Config.ServerEmail = user.Email;
        SaveConfig();
        HubAccountChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>启动时用本机缓存令牌恢复登录状态；令牌过期则尝试刷新，失败视为未登录。</summary>
    public async Task<bool> RestoreHubAccountAsync()
    {
        if (string.IsNullOrWhiteSpace(Config.ServerAccessToken))
        {
            return false;
        }

        Server.BaseUrl = Config.ServerBaseUrl;
        Server.AccessToken = Config.ServerAccessToken;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            HubUser = await Server.MeAsync(timeout.Token);
            HubAccountChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (ServerException ex) when (ex.StatusCode == 401 && !string.IsNullOrWhiteSpace(Config.ServerRefreshToken))
        {
            try
            {
                using var refreshTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                ApplyHubAuth(await Server.RefreshAsync(Config.ServerRefreshToken, refreshTimeout.Token));
                return true;
            }
            catch (Exception)
            {
                ClearHubAccount();
                return false;
            }
        }
        catch (Exception)
        {
            return false;
        }
    }

    public string HubAccountSummary()
        => HubUser is null ? "MChub 账号：未登录（平台）" : $"MChub 账号：{HubUser.Username}（Lv.{HubUser.Level}）";

    public async Task<VersionManifest> EnsureManifestAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        if (!force && Manifest is not null)
        {
            return Manifest;
        }

        var service = new ManifestService(Http);
        var (manifest, source) = await service.GetManifestAsync(Config.MirrorFallbackEnabled, cancellationToken);
        Manifest = manifest;
        ManifestSource = source;
        return manifest;
    }

    public GameSession ResolveSession()
    {
        if (string.Equals(Config.AccountMode, "microsoft", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(Config.MicrosoftUsername)
            && !string.IsNullOrWhiteSpace(Config.MicrosoftAccessToken)
            && !string.IsNullOrWhiteSpace(Config.MicrosoftUuid))
        {
            return new GameSession(
                Config.MicrosoftUsername,
                Config.MicrosoftUuid,
                Config.MicrosoftAccessToken,
                "msa");
        }

        return OfflineAccount.Create(Config.OfflineUsername);
    }

    public string AccountSummary()
    {
        if (string.Equals(Config.AccountMode, "microsoft", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(Config.MicrosoftUsername))
        {
            return "微软正版：" + Config.MicrosoftUsername;
        }

        return "离线：" + Config.OfflineUsername;
    }
}

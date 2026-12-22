using System.Text.Json;

namespace MChub.Desktop;

/// <summary>
/// 桌面壳的本地配置（服务器地址、目录、窗口尺寸），保存在 %LOCALAPPDATA%\MChubDesktop\config.json。
/// 旧版本配置文件里没有 RootDir / DataRoot / VersionIsolation 等键时，反序列化会保留属性默认值，
/// 因此无需迁移逻辑。
/// </summary>
public sealed class ServerConfig
{
    public const string DefaultRootDir = @"G:\MChub";
    public const string DefaultMinecraftSubDir = "minecraft";
    public const string DefaultDataSubDir = "MD3";
    public const string IsolationIsolated = "isolated";
    public const string IsolationShared = "shared";

    /// <summary>MChub 官方服务器源（协议 + 主机 + 端口）。客户端只允许连接该地址，不接受任何覆盖。</summary>
    public const string OfficialOrigin = "http://189.24.77.6:8099";

    /// <summary>MChub 官方服务器首页地址。</summary>
    public const string OfficialServerUrl = OfficialOrigin + "/";

    private static readonly string ConfigDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MChubDesktop");

    private static readonly string ConfigPath = Path.Combine(ConfigDirectory, "config.json");

    /// <summary>
    /// 服务器地址：固定为 MChub 官方服务器。
    /// 配置文件中残留的自定义地址在反序列化时会被忽略（setter 为空操作），保存时写回官方地址；
    /// 不接受环境变量、命令行或页面覆盖。任何导航到非官方源的请求都会被主窗体拦截。
    /// </summary>
    public string ServerUrl
    {
        get => OfficialServerUrl;
        set { /* 已锁定：忽略任何外部写入 */ }
    }

    /// <summary>MChub 根目录（默认 G:\MChub）；其下会创建 mchub / minecraft / MD3。</summary>
    public string RootDir { get; set; } = DefaultRootDir;

    /// <summary>数据根目录（Java、日志、缓存等，默认 G:\MChub\MD3）。</summary>
    public string DataRoot { get; set; } = Path.Combine(DefaultRootDir, DefaultDataSubDir);

    /// <summary>Minecraft 游戏目录（versions/libraries/assets，默认 G:\MChub\minecraft）。</summary>
    public string MinecraftDir { get; set; } = Path.Combine(DefaultRootDir, DefaultMinecraftSubDir);

    /// <summary>版本隔离："isolated"（默认，saves/mods 落在 versions\&lt;id&gt;）或 "shared"（共用游戏目录）。</summary>
    public string VersionIsolation { get; set; } = IsolationIsolated;

    /// <summary>用户指定的 PCL 主程序路径（留空自动探测；仅供兼容提示/启动 PCL）。</summary>
    public string? PclPath { get; set; }

    /// <summary>直接启动游戏时使用的离线用户名。</summary>
    public string OfflineUsername { get; set; } = "Player";

    /// <summary>分配给游戏进程的最大内存（MB）。</summary>
    public int MemoryMb { get; set; } = 4096;

    /// <summary>用户指定的 java.exe 路径（留空自动探测）。</summary>
    public string? JavaPathOverride { get; set; }

    /// <summary>缺少 Java 时是否自动下载 Microsoft Build of OpenJDK。</summary>
    public bool AutoDownloadJava { get; set; } = true;

    public int WindowWidth { get; set; } = 1280;

    public int WindowHeight { get; set; } = 860;

    public int WindowX { get; set; } = -1;

    public int WindowY { get; set; } = -1;

    /// <summary>关闭时窗口是否处于最大化。</summary>
    public bool WindowMaximized { get; set; }

    private static ServerConfig? _current;

    public static ServerConfig Current => _current ??= Load();

    /// <summary>生效的根目录（空值回退默认 G:\MChub）。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string RootDirPath => string.IsNullOrWhiteSpace(RootDir)
        ? DefaultRootDir
        : Path.GetFullPath(RootDir.Trim());

    /// <summary>生效的数据根目录（空值回退 RootDir\MD3）。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string DataRootPath => string.IsNullOrWhiteSpace(DataRoot)
        ? Path.Combine(RootDirPath, DefaultDataSubDir)
        : Path.GetFullPath(DataRoot.Trim());

    /// <summary>生效的游戏目录：配置 MinecraftDir 非空用它，否则 RootDir\minecraft。</summary>
    public string ResolveMinecraftDir()
    {
        if (!string.IsNullOrWhiteSpace(MinecraftDir))
        {
            return Path.GetFullPath(MinecraftDir.Trim());
        }

        return Path.Combine(RootDirPath, DefaultMinecraftSubDir);
    }

    /// <summary>生效的版本隔离模式："isolated" 或 "shared"。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Isolation => string.Equals(VersionIsolation?.Trim(), IsolationShared, StringComparison.OrdinalIgnoreCase)
        ? IsolationShared
        : IsolationIsolated;

    /// <summary>启动时确保 RootDir\{mchub,minecraft,MD3} 存在（数据根与游戏目录也会被创建）。</summary>
    public void EnsureRootDirectories()
    {
        try
        {
            var root = RootDirPath;
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "mchub"));
            Directory.CreateDirectory(Path.Combine(root, DefaultMinecraftSubDir));
            Directory.CreateDirectory(Path.Combine(root, DefaultDataSubDir));
            Directory.CreateDirectory(DataRootPath);
            Directory.CreateDirectory(ResolveMinecraftDir());
        }
        catch
        {
            // 目录创建失败不阻塞启动，后续具体操作会给出明确错误
        }
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static ServerConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var config = JsonSerializer.Deserialize<ServerConfig>(json, JsonOpts) ?? new ServerConfig();
                return config;
            }
        }
        catch
        {
            // 配置损坏时回退到默认值，不阻塞启动
        }

        return new ServerConfig();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigDirectory);
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigPath, json);
        }
        catch
        {
            // 保存失败不影响使用
        }
    }

    public Uri HomeUri() => new(OfficialServerUrl);

    /// <summary>判断 URI 是否指向 MChub 官方服务器（http://189.24.77.6:8099）。</summary>
    public static bool IsOfficialUri(Uri? uri)
    {
        if (uri is null || !uri.IsAbsoluteUri) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
        return string.Equals(uri.GetLeftPart(UriPartial.Authority), OfficialOrigin, StringComparison.OrdinalIgnoreCase);
    }
}

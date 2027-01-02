using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MChub.Core.Accounts;
using MChub.Core.Download;
using MChub.Core.Java;
using MChub.Core.Minecraft;
using MChub.Core.Models;
using MChub.Core.Paths;
using MChub.Desktop;
using System.Windows.Forms;

namespace MChub.App;

/// <summary>
/// 桌面壳与网页之间的桥：网页通过 chrome.webview.postMessage 发命令（均带 id），
/// 壳在本机执行（下载安装版本、启动游戏、管理目录/Java/整合包/版本压缩包等），并把进度/结果回传给网页。
/// 回包优先原样回传请求的 id。
/// </summary>
public sealed class BridgeService : IDisposable
{
    private readonly Action<string> _send;
    private readonly ServerConfig _config;
    private readonly IWindowHost _owner;
    private readonly HttpClient _http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        // 部分镜像站（BMCLAPI 重定向到的 CERNET / USTC 镜像等）会拒绝空 User-Agent 的请求（403）。
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MChub/9.1");
        return http;
    }
    private readonly object _gate = new();
    private readonly object _javaLock = new();
    private readonly ConcurrentQueue<string> _gameLogLines = new();
    private CancellationTokenSource? _installCts;
    private CancellationTokenSource? _loaderCts;
    private CancellationTokenSource? _gameCts;
    private volatile bool _installing;
    private volatile bool _loaderRunning;
    private volatile bool _modpackRunning;
    private volatile bool _javaDownloading;
    private bool _disposed;
    private LaunchedGame? _game;
    private System.Threading.Timer? _gameLogTimer;
    private volatile string? _runningVersion;
    private volatile bool _stopping;

    private readonly ConcurrentDictionary<string, UploadSession> _uploads = new(StringComparer.Ordinal);

    private sealed class UploadSession
    {
        public string UploadId { get; set; } = "";
        public string TempPath { get; set; } = "";
        public string TargetPath { get; set; } = "";
        public string Name { get; set; } = "";
        public long Size { get; set; }
    }

    private sealed record LocalFileDto(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("path")] string Path,
        [property: JsonPropertyName("size")] long Size,
        [property: JsonPropertyName("modifiedAt")] string ModifiedAt,
        [property: JsonPropertyName("versionId")] string? VersionId);

    // Java 探测缓存：Scan 会启动多个 java.exe -version 进程，绝不能每次 status 都扫。
    private List<JavaRuntime>? _javaCache;
    private long _javaCacheAt;
    private const long JavaCacheTtlMs = 60_000;
    private JavaRuntime? _overrideProbe;
    private string? _overrideProbePath;
    private long _overrideProbeAt;
    private JavaRuntime? _activeJava;

    public BridgeService(Action<string> send, ServerConfig config, IWindowHost owner)
    {
        _send = send;
        _config = config;
        _owner = owner;

        // 后台预热 Java 扫描，第一次 status 能直接给出 javaPath/javaMajor 且不阻塞 UI。
        _ = Task.Run(() =>
        {
            try
            {
                _ = GetJavas(force: true);
                _ = GetOverrideJava();
                _ = SystemMemoryInfo.TotalPhysicalMemoryMb();
            }
            catch
            {
                // 预热失败不影响功能
            }
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try { _installCts?.Cancel(); } catch { /* ignore */ }
        try { _loaderCts?.Cancel(); } catch { /* ignore */ }
        try { _gameCts?.Cancel(); } catch { /* ignore */ }

        try { _gameLogTimer?.Dispose(); } catch { /* ignore */ }
        try { _http.Dispose(); } catch { /* ignore */ }
    }

    /// <summary>主程序设置 PCL 路径后，主动推一次状态给页面。</summary>
    public void PushStatus() => Post(BuildStatus());

    // ------------------------------------------------------------------ 命令分发

    /// <summary>原生页面层发来的命令（JSON 字符串，格式与旧网页 chrome.webview.postMessage 相同）。</summary>
    public void OnMessage(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.String)
            {
                var inner = root.GetString();
                if (string.IsNullOrWhiteSpace(inner))
                {
                    return;
                }

                using var innerDoc = JsonDocument.Parse(inner);
                if (innerDoc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return;
                }

                DispatchCommand(innerDoc.RootElement);
                return;
            }

            if (root.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            DispatchCommand(root);
        }
        catch (Exception error)
        {
            Post(new { type = "error", message = "消息解析失败：" + error.Message });
        }
    }

    private void DispatchCommand(JsonElement root)
    {
        {
            var cmd = GetString(root, "cmd");
            var id = GetId(root);
            switch (cmd)
            {
                case "status":
                    Post(BuildStatus(), id);
                    break;
                case "set-config":
                    HandleSetConfig(root, id);
                    break;
                case "window":
                    HandleWindow(root);
                    break;
                case "open-dir":
                    HandleOpenDir(root, id);
                    break;
                case "ensure-dir":
                    HandleEnsureDir(root, id);
                    break;
                case "download-file":
                    _ = DownloadFileAsync(root.Clone(), id);
                    break;
                case "install":
                {
                    var versionId = GetString(root, "versionId");
                    if (string.IsNullOrWhiteSpace(versionId))
                    {
                        Post(new { type = "error", message = "缺少版本号" }, id);
                        break;
                    }

                    _ = InstallAsync(versionId, GetLong(root, "speedLimitKb") ?? 0, id);
                    break;
                }
                case "cancel-install":
                    try { _installCts?.Cancel(); } catch { /* ignore */ }
                    break;
                case "launch":
                {
                    var versionId = GetString(root, "versionId");
                    if (string.IsNullOrWhiteSpace(versionId))
                    {
                        Post(new { type = "error", message = "缺少版本号" }, id);
                        break;
                    }

                    _ = LaunchGameAsync(
                        versionId,
                        GetString(root, "username"),
                        GetInt(root, "memoryMb") ?? 0,
                        GetString(root, "isolation"),
                        id);
                    break;
                }
                case "stop-game":
                    StopGame();
                    break;
                case "java-info":
                    PostJavaInfo(id);
                    break;
                case "java-set":
                    HandleJavaSet(root, id);
                    break;
                case "pick-java":
                    HandlePickJava(id);
                    break;
                case "java-download":
                {
                    var major = GetInt(root, "major") ?? 0;
                    if (major < 8 || major > 30)
                    {
                        Post(new { type = "error", message = "不支持的 Java 主版本：" + major }, id);
                        break;
                    }

                    _ = JavaDownloadAsync(major, id);
                    break;
                }
                case "list-versions":
                    HandleListVersions(id);
                    break;
                case "install-loader":
                    _ = InstallLoaderAsync(root.Clone(), id);
                    break;
                case "import-modpack":
                    _ = ImportModpackAsync(root.Clone(), id);
                    break;
                case "import-modpack-file":
                    _ = ImportModpackFileAsync(root.Clone(), id);
                    break;
                case "import-version-zip":
                    HandleImportVersionZip(root, id);
                    break;
                case "export-version-zip":
                    HandleExportVersionZip(root, id);
                    break;
                case "pick-local-mod":
                    HandlePickLocalMod(id);
                    break;
                case "install-local-mod":
                    HandleInstallLocalMod(root, id);
                    break;
                case "list-local-files":
                    HandleListLocalFiles(root, id);
                    break;
                case "copy-file":
                    HandleCopyFile(root, id);
                    break;
                case "copy-text":
                    HandleCopyText(root, id);
                    break;
                case "reveal-file":
                    HandleRevealFile(root, id);
                    break;
                case "upload-begin":
                    HandleUploadBegin(root, id);
                    break;
                case "upload-chunk":
                    HandleUploadChunk(root, id);
                    break;
                case "upload-end":
                    HandleUploadEnd(root, id);
                    break;
                case "upload-cancel":
                    HandleUploadCancel(root, id);
                    break;
                case "launch-pcl":
                    LaunchPcl();
                    break;
                case "open-pcl-dir":
                    OpenPclDirectory();
                    break;
                default:
                    Post(new { type = "error", message = "未知命令：" + cmd }, id);
                    break;
            }
        }
    }

    // ------------------------------------------------------------------ 路径工具

    private McPaths GetGamePaths() => new(_config.ResolveMinecraftDir());

    private McPaths GetDataPaths() => new(_config.DataRootPath);

    private static string NormalizeIsolationValue(string? isolation, ServerConfig config)
    {
        var value = string.IsNullOrWhiteSpace(isolation) ? config.Isolation : isolation.Trim();
        return string.Equals(value, ServerConfig.IsolationShared, StringComparison.OrdinalIgnoreCase)
            ? ServerConfig.IsolationShared
            : ServerConfig.IsolationIsolated;
    }

    /// <summary>
    /// 启动/目录命令使用的实例目录：isolated（默认）→ &lt;minecraftDir&gt;\versions\&lt;versionId&gt;；
    /// shared → &lt;minecraftDir&gt;；没有版本号时退回 &lt;minecraftDir&gt;。
    /// </summary>
    private string InstanceDirFor(string? versionId, string? isolation)
    {
        var minecraftDir = _config.ResolveMinecraftDir();
        if (NormalizeIsolationValue(isolation, _config) == ServerConfig.IsolationShared || string.IsNullOrWhiteSpace(versionId))
        {
            return minecraftDir;
        }

        return Path.Combine(minecraftDir, "versions", versionId.Trim());
    }

    private string FolderInInstance(string folder, string? versionId, string? isolation) =>
        Path.Combine(InstanceDirFor(versionId, isolation), folder);

    // ------------------------------------------------------------------ status / set-config

    private object BuildStatus()
    {
        var pcl = PclLocator.Detect(_config);
        var minecraftDir = _config.ResolveMinecraftDir();
        LaunchedGame? game = _game;
        var gameRunning = game is not null;
        int? gamePid = null;
        long gameMemoryMb = 0;
        if (game is not null)
        {
            try
            {
                gamePid = game.Process.Id;
                gameMemoryMb = SystemMemoryInfo.WorkingSetMb(game.Process);
            }
            catch
            {
                // 进程对象已释放
            }
        }

        long launcherMemoryMb = 0;
        try
        {
            using var self = Process.GetCurrentProcess();
            launcherMemoryMb = SystemMemoryInfo.WorkingSetMb(self);
        }
        catch
        {
            // ignore
        }

        var java = GetEffectiveJava();
        return new
        {
            type = "status",
            data = new
            {
                pclDetected = pcl is not null,
                pclPath = pcl,
                pclDirectory = pcl is null ? null : Path.GetDirectoryName(pcl),
                rootDir = _config.RootDirPath,
                mchubDir = Path.Combine(_config.RootDirPath, "mchub"),
                dataRoot = _config.DataRootPath,
                minecraftDir,
                isInstalling = _installing || _loaderRunning || _modpackRunning,
                isDesktop = true,
                gameRunning,
                gameVersion = _runningVersion,
                gamePid,
                offlineUsername = _config.OfflineUsername,
                memoryMb = _config.MemoryMb,
                autoDownloadJava = _config.AutoDownloadJava,
                isolation = _config.Isolation,
                versionIsolation = _config.Isolation,
                javaPathOverride = string.IsNullOrWhiteSpace(_config.JavaPathOverride) ? null : _config.JavaPathOverride,
                javaPath = java?.Path,
                javaMajor = java?.MajorVersion,
                totalMemoryMb = SystemMemoryInfo.TotalPhysicalMemoryMb(),
                launcherMemoryMb,
                gameMemoryMb,
            },
        };
    }

    private void HandleSetConfig(JsonElement root, JsonElement? id)
    {
        var changed = false;

        var username = GetString(root, "offlineUsername");
        if (!string.IsNullOrWhiteSpace(username))
        {
            _config.OfflineUsername = username;
            changed = true;
        }

        var memoryMb = GetInt(root, "memoryMb");
        if (memoryMb is > 0)
        {
            _config.MemoryMb = memoryMb.Value;
            changed = true;
        }

        var isolation = GetString(root, "isolation") ?? GetString(root, "versionIsolation");
        if (!string.IsNullOrWhiteSpace(isolation))
        {
            _config.VersionIsolation = NormalizeIsolationValue(isolation, _config);
            changed = true;
        }

        if (root.TryGetProperty("autoDownloadJava", out var autoElement))
        {
            var value = GetBool(autoElement);
            if (value is not null)
            {
                _config.AutoDownloadJava = value.Value;
                changed = true;
            }
        }

        if (root.TryGetProperty("javaPathOverride", out _))
        {
            var path = GetString(root, "javaPathOverride");
            _config.JavaPathOverride = path;
            _activeJava = null;
            InvalidateJavaCache();
            changed = true;
        }

        var rootDir = GetString(root, "rootDir");
        if (!string.IsNullOrWhiteSpace(rootDir))
        {
            _config.RootDir = rootDir;
            changed = true;
        }

        var dataRoot = GetString(root, "dataRoot");
        if (!string.IsNullOrWhiteSpace(dataRoot))
        {
            _config.DataRoot = dataRoot;
            changed = true;
        }

        var minecraftDir = GetString(root, "minecraftDir");
        if (!string.IsNullOrWhiteSpace(minecraftDir))
        {
            _config.MinecraftDir = minecraftDir;
            changed = true;
        }

        if (changed)
        {
            _config.Save();
            _config.EnsureRootDirectories();
        }

        Post(BuildStatus(), id);
    }

    // ------------------------------------------------------------------ window / 目录

    private void HandleWindow(JsonElement root)
    {
        var action = (GetString(root, "action") ?? string.Empty).ToLowerInvariant();
        switch (action)
        {
            case "minimize":
                _owner.MinimizeWindow();
                break;
            case "maximize":
            case "toggle-maximize":
                _owner.ToggleMaximizeWindow();
                break;
            case "close":
                _owner.CloseWindow();
                break;
            case "drag":
                _owner.BeginWindowDrag();
                break;
            default:
                Post(new { type = "error", message = "未知 window 动作：" + action });
                break;
        }
    }

    private void HandleOpenDir(JsonElement root, JsonElement? id)
    {
        var kind = (GetString(root, "kind") ?? string.Empty).ToLowerInvariant();
        var versionId = GetString(root, "versionId");
        var isolation = GetString(root, "isolation");
        var minecraftDir = _config.ResolveMinecraftDir();

        string? path = kind switch
        {
            "root" => _config.RootDirPath,
            "mchub" => Path.Combine(_config.RootDirPath, "mchub"),
            "md3" or "dataroot" or "data" => _config.DataRootPath,
            "minecraft" => minecraftDir,
            "version" => string.IsNullOrWhiteSpace(versionId) ? null : Path.Combine(minecraftDir, "versions", versionId.Trim()),
            "mods" or "shaderpacks" or "datapacks" or "saves" or "resourcepacks" => FolderInInstance(kind, versionId, isolation),
            _ => null,
        };

        if (path is null)
        {
            Post(new { type = "error", message = "未知目录类型：" + kind }, id);
            return;
        }

        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
            Post(new { type = "dir-opened", path }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "error", message = "打开目录失败：" + error.Message }, id);
        }
    }

    private void HandleEnsureDir(JsonElement root, JsonElement? id)
    {
        var kind = (GetString(root, "kind") ?? string.Empty).ToLowerInvariant();
        var versionId = GetString(root, "versionId");
        var isolation = GetString(root, "isolation");
        var minecraftDir = _config.ResolveMinecraftDir();

        string? path = kind switch
        {
            "version" => string.IsNullOrWhiteSpace(versionId) ? null : Path.Combine(minecraftDir, "versions", versionId.Trim()),
            "mods" or "shaderpacks" or "datapacks" or "saves" or "resourcepacks" => FolderInInstance(kind, versionId, isolation),
            _ => null,
        };

        if (path is null)
        {
            Post(new { type = "error", message = "未知目录类型：" + kind }, id);
            return;
        }

        try
        {
            Directory.CreateDirectory(path);
            Post(new { type = "dir", kind, path }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "error", message = "创建目录失败：" + error.Message }, id);
        }
    }

    // ------------------------------------------------------------------ download-file

    private async Task DownloadFileAsync(JsonElement root, JsonElement? id)
    {
        var url = GetString(root, "url");
        var dir = GetString(root, "dir");
        var fileName = GetString(root, "fileName");
        var sha1 = GetString(root, "sha1");
        var speedKb = GetLong(root, "speedLimitKb") ?? 0;

        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(fileName))
        {
            Post(new { type = "download-done", ok = false, error = "缺少 url / dir / fileName" }, id);
            return;
        }

        var safeName = Path.GetFileName(fileName.Trim());
        if (string.IsNullOrWhiteSpace(safeName))
        {
            safeName = "download.bin";
        }

        var targetDir = dir.Trim();
        if (!Path.IsPathRooted(targetDir))
        {
            targetDir = Path.Combine(_config.ResolveMinecraftDir(), targetDir);
        }

        string targetPath;
        try
        {
            Directory.CreateDirectory(targetDir);
            targetPath = Path.Combine(targetDir, safeName);
        }
        catch (Exception error)
        {
            Post(new { type = "download-done", ok = false, error = "无法创建目录：" + error.Message }, id);
            return;
        }

        var tempPath = targetPath + ".mchub-part";
        var limitBps = Math.Max(0, speedKb) * 1024;
        var limiter = limitBps > 0 ? new BandwidthLimiter(limitBps) : null;
        try
        {
            Post(new { type = "download-progress", fraction = 0.0, speedBps = 0.0, message = "开始下载 " + safeName }, id);

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? 0;

            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            long written = 0;
            var stopwatch = Stopwatch.StartNew();
            long lastReport = 0;
            var buffer = new byte[limiter is not null
                ? (int)Math.Clamp(limiter.BytesPerSecond / 4, 8 * 1024, 128 * 1024)
                : 128 * 1024];

            await using (var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            await using (var file = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous))
            {
                int read;
                while ((read = await source.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
                    hasher.AppendData(buffer, 0, read);
                    written += read;
                    if (limiter is not null)
                    {
                        await limiter.WaitAsync(read).ConfigureAwait(false);
                    }

                    if (stopwatch.ElapsedMilliseconds - lastReport >= 250)
                    {
                        lastReport = stopwatch.ElapsedMilliseconds;
                        Post(new
                        {
                            type = "download-progress",
                            fraction = total > 0 ? Math.Round((double)written / total, 4) : 0.0,
                            speedBps = written / Math.Max(0.001, stopwatch.Elapsed.TotalSeconds),
                            bytes = written,
                            totalBytes = total,
                            message = "下载 " + safeName,
                        }, id);
                    }
                }
            }

            var hash = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(sha1) && !string.Equals(hash, sha1.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(tempPath);
                Post(new
                {
                    type = "download-done",
                    ok = false,
                    path = targetPath,
                    error = $"SHA1 校验失败（期望 {sha1.Trim()}，实际 {hash}）",
                }, id);
                return;
            }

            File.Move(tempPath, targetPath, overwrite: true);
            Post(new
            {
                type = "download-done",
                ok = true,
                path = targetPath,
                bytes = written,
                sha1 = hash,
                message = "下载完成",
            }, id);
        }
        catch (Exception error)
        {
            TryDelete(tempPath);
            Post(new { type = "download-done", ok = false, path = targetPath, error = "下载失败：" + error.Message }, id);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // ignore
        }
    }

    // ------------------------------------------------------------------ Java

    private void InvalidateJavaCache()
    {
        lock (_javaLock)
        {
            _javaCache = null;
            _javaCacheAt = 0;
            _overrideProbe = null;
            _overrideProbePath = null;
            _overrideProbeAt = 0;
        }
    }

    private List<JavaRuntime> GetJavas(bool force = false)
    {
        lock (_javaLock)
        {
            if (!force && _javaCache is not null && Environment.TickCount64 - _javaCacheAt < JavaCacheTtlMs)
            {
                return _javaCache;
            }
        }

        List<JavaRuntime> fresh;
        try
        {
            // 数据根（默认 G:\MChub\MD3）下的 java 是下载目标；Scan 同时覆盖 PATH、常见安装位置与旧 G:\MChubData\java。
            fresh = JavaLocator.Scan(GetDataPaths()).ToList();
        }
        catch
        {
            fresh = new List<JavaRuntime>();
        }

        lock (_javaLock)
        {
            _javaCache = fresh;
            _javaCacheAt = Environment.TickCount64;
        }

        return fresh;
    }

    private JavaRuntime? GetOverrideJava()
    {
        var path = string.IsNullOrWhiteSpace(_config.JavaPathOverride) ? null : _config.JavaPathOverride!.Trim();
        if (path is null)
        {
            return null;
        }

        lock (_javaLock)
        {
            if (string.Equals(_overrideProbePath, path, StringComparison.OrdinalIgnoreCase) &&
                Environment.TickCount64 - _overrideProbeAt < JavaCacheTtlMs)
            {
                return _overrideProbe;
            }
        }

        var probe = JavaLocator.Probe(path);
        lock (_javaLock)
        {
            _overrideProbe = probe;
            _overrideProbePath = path;
            _overrideProbeAt = Environment.TickCount64;
        }

        return probe;
    }

    private JavaRuntime? GetEffectiveJava()
    {
        var overrideJava = GetOverrideJava();
        if (overrideJava is not null)
        {
            return overrideJava;
        }

        if (_activeJava is { } active && File.Exists(active.Path))
        {
            return active;
        }

        return GetJavas().FirstOrDefault();
    }

    private void PostJavaInfo(JsonElement? id = null)
    {
        var javas = GetJavas()
            .Select(r => new { path = r.Path, major = r.MajorVersion, vendor = r.Vendor, isJdk = r.IsJdk })
            .ToList();
        var overridePath = string.IsNullOrWhiteSpace(_config.JavaPathOverride) ? null : _config.JavaPathOverride!.Trim();
        Post(new { type = "java-info", javas, @override = overridePath }, id);
    }

    private void HandleJavaSet(JsonElement root, JsonElement? id)
    {
        var path = GetString(root, "path");
        if (string.IsNullOrWhiteSpace(path))
        {
            // 传空表示清除指定，恢复自动探测
            _config.JavaPathOverride = null;
            _config.Save();
            _activeJava = null;
            InvalidateJavaCache();
            PostJavaInfo(id);
            return;
        }

        var probe = JavaLocator.Probe(path.Trim().Trim('"'));
        if (probe is null)
        {
            Post(new { type = "error", message = "不是有效的 java.exe：" + path }, id);
            return;
        }

        _config.JavaPathOverride = probe.Path;
        _config.Save();
        _activeJava = null;
        InvalidateJavaCache();
        PostJavaInfo(id);
    }

    private void HandlePickJava(JsonElement? id)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择 java.exe",
            Filter = "java.exe|java.exe|所有文件|*.*",
            CheckFileExists = true,
        };

        var current = GetEffectiveJava();
        if (current is not null)
        {
            try
            {
                dialog.InitialDirectory = Path.GetDirectoryName(current.Path);
            }
            catch
            {
                // ignore
            }
        }

        if (dialog.ShowDialog(_owner.AsWindow) != DialogResult.OK)
        {
            PostJavaInfo(id);
            return;
        }

        var probe = JavaLocator.Probe(dialog.FileName);
        if (probe is null)
        {
            Post(new { type = "error", message = "所选文件不是有效的 java.exe：" + dialog.FileName }, id);
            return;
        }

        _config.JavaPathOverride = probe.Path;
        _config.Save();
        _activeJava = null;
        InvalidateJavaCache();
        PostJavaInfo(id);
    }

    private async Task JavaDownloadAsync(int major, JsonElement? id)
    {
        lock (_gate)
        {
            if (_javaDownloading)
            {
                Post(new { type = "error", message = "已有 Java 下载任务在进行中" }, id);
                return;
            }

            _javaDownloading = true;
        }

        try
        {
            Post(new { type = "java-progress", major, fraction = 0.0, message = $"准备下载 Java {major}…" }, id);
            var dataPaths = GetDataPaths();
            Directory.CreateDirectory(dataPaths.Java);

            var downloader = new JavaDownloader(_http);
            var runtime = await downloader.EnsureAsync(
                major,
                dataPaths,
                new SyncProgress<DownloadProgress>(p => Post(new
                {
                    type = "java-progress",
                    major,
                    fraction = Math.Round(Math.Clamp(p.Percent / 100.0, 0, 1), 4),
                    message = $"下载 Java {major}：{p.Percent:0}%",
                }, id)),
                CancellationToken.None,
                forceDownload: true).ConfigureAwait(false);

            InvalidateJavaCache();
            _activeJava = runtime;
            Post(new { type = "java-progress", major, fraction = 1.0, message = $"Java {major} 已就绪：{runtime.Path}" }, id);
            PostJavaInfo(id);
        }
        catch (Exception error)
        {
            Post(new { type = "error", message = "下载 Java 失败：" + error.Message }, id);
            PostJavaInfo(id);
        }
        finally
        {
            lock (_gate)
            {
                _javaDownloading = false;
            }
        }
    }

    private async Task<JavaRuntime> ResolveJavaAsync(
        int requiredMajor,
        McPaths dataPaths,
        CancellationToken token,
        Action<string>? onPhase = null,
        Action<DownloadProgress>? onProgress = null)
    {
        if (GetOverrideJava() is { } overrideJava)
        {
            return overrideJava;
        }

        var candidates = GetJavas();
        var match = candidates.FirstOrDefault(r => r.MajorVersion == requiredMajor)
                    ?? candidates.Where(r => r.MajorVersion > requiredMajor)
                        .OrderBy(r => r.MajorVersion)
                        .FirstOrDefault();
        if (match is not null)
        {
            return match;
        }

        if (!_config.AutoDownloadJava)
        {
            throw new InvalidOperationException(
                $"没有找到 Java {requiredMajor}，且已关闭自动下载。请在「设置」里指定 java.exe 路径。");
        }

        onPhase?.Invoke($"未找到 Java {requiredMajor}，正在自动下载 Microsoft Build of OpenJDK {requiredMajor}…");
        Directory.CreateDirectory(dataPaths.Java);
        var downloader = new JavaDownloader(_http);
        var runtime = await downloader.EnsureAsync(
            requiredMajor,
            dataPaths,
            new SyncProgress<DownloadProgress>(p => onProgress?.Invoke(p)),
            token).ConfigureAwait(false);
        InvalidateJavaCache();
        return runtime;
    }

    // ------------------------------------------------------------------ 版本清单

    private void HandleListVersions(JsonElement? id)
    {
        var paths = GetGamePaths();
        var found = new List<(string Id, string Type, string? Loader, string? RawType, DateTime LastWrite, string JsonPath)>();
        try
        {
            if (Directory.Exists(paths.Versions))
            {
                foreach (var dir in Directory.EnumerateDirectories(paths.Versions))
                {
                    var versionId = Path.GetFileName(dir);
                    var jsonPath = paths.VersionJsonPath(versionId);
                    if (!File.Exists(jsonPath))
                    {
                        continue;
                    }

                    string? rawType = null;
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
                        if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                            doc.RootElement.TryGetProperty("type", out var typeElement) &&
                            typeElement.ValueKind == JsonValueKind.String)
                        {
                            rawType = typeElement.GetString();
                        }
                    }
                    catch
                    {
                        continue;
                    }

                    var channel = VersionClassifier.Classify(versionId, rawType ?? string.Empty);
                    var type = channel switch
                    {
                        VersionChannel.Release => "release",
                        VersionChannel.Snapshot => "snapshot",
                        VersionChannel.AprilFools => "april_fools",
                        VersionChannel.Legacy => "legacy",
                        _ => "release",
                    };

                    found.Add((
                        versionId,
                        type,
                        DetectLoader(versionId),
                        rawType,
                        File.GetLastWriteTimeUtc(jsonPath),
                        jsonPath));
                }
            }
        }
        catch (Exception error)
        {
            Post(new { type = "error", message = "读取版本列表失败：" + error.Message }, id);
            return;
        }

        var versions = found
            .OrderByDescending(v => v.LastWrite)
            .Select(v => new
            {
                id = v.Id,
                type = v.Type,
                installed = true,
                loader = v.Loader,
                rawType = v.RawType,
            })
            .ToList();
        Post(new { type = "versions", versions }, id);
    }

    private static string? DetectLoader(string versionId)
    {
        var lower = versionId.ToLowerInvariant();
        if (lower.Contains("neoforge"))
        {
            return "neoforge";
        }

        if (lower.Contains("forge"))
        {
            return "forge";
        }

        if (lower.Contains("fabric"))
        {
            return "fabric";
        }

        return null;
    }

    // ------------------------------------------------------------------ install

    private async Task InstallAsync(string versionId, long speedLimitKb, JsonElement? id)
    {
        lock (_gate)
        {
            if (_installing)
            {
                Post(new { type = "error", message = "已有下载任务在进行中" }, id);
                return;
            }

            _installing = true;
            _installCts = new CancellationTokenSource();
        }

        var token = _installCts!.Token;
        var target = _config.ResolveMinecraftDir();
        try
        {
            Post(new { type = "install-start", versionId, target }, id);

            var manifestService = new ManifestService();
            var (manifest, source) = await manifestService.GetManifestAsync(true, token).ConfigureAwait(false);
            var entry = manifest.Versions.FirstOrDefault(x => x.Id == versionId)
                        ?? throw new InvalidOperationException($"版本清单中没有 {versionId}");

            Post(new { type = "install-phase", versionId, phase = "Preparing", message = $"读取版本信息（{source}）" }, id);
            var json = await manifestService.GetVersionJsonAsync(entry.Url, token).ConfigureAwait(false);

            var paths = GetGamePaths();
            paths.EnsureSharedDirectories();

            using var engine = new DownloadEngine(
                maxConnections: 8,
                chunkSizeKb: 1024,
                speedLimitBytesPerSecond: Math.Max(0, speedLimitKb) * 1024);
            var installer = new VersionInstaller(engine);
            var progress = new SyncProgress<InstallProgress>(p => Post(new
            {
                type = "install-progress",
                versionId,
                phase = p.Phase.ToString(),
                fraction = Math.Round(Math.Clamp(p.Fraction, 0, 1), 4),
                message = p.Message,
            }, id));

            var result = await installer
                .InstallAsync(versionId, json, paths, downloadAssets: true, progress, token)
                .ConfigureAwait(false);

            Post(new
            {
                type = "install-done",
                versionId,
                success = result.Success,
                files = result.Files,
                skipped = result.Skipped,
                bytes = result.Bytes,
                error = result.Error,
                target,
            }, id);
        }
        catch (OperationCanceledException)
        {
            Post(new { type = "install-cancelled", versionId }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "install-done", versionId, success = false, error = error.Message, target }, id);
        }
        finally
        {
            lock (_gate)
            {
                _installing = false;
                _installCts?.Dispose();
                _installCts = null;
            }
        }
    }

    // ------------------------------------------------------------------ install-loader

    private async Task InstallLoaderAsync(JsonElement root, JsonElement? id)
    {
        var versionId = GetString(root, "versionId");
        var loader = (GetString(root, "loader") ?? string.Empty).ToLowerInvariant();
        var speedKb = GetLong(root, "speedLimitKb") ?? 0;

        if (string.IsNullOrWhiteSpace(versionId))
        {
            Post(new { type = "loader-done", ok = false, versionId, loader, versionIdResult = (string?)null, error = "缺少版本号" }, id);
            return;
        }

        if (loader is not ("fabric" or "forge" or "neoforge"))
        {
            Post(new { type = "loader-done", ok = false, versionId, loader, versionIdResult = (string?)null, error = "不支持的加载器：" + loader }, id);
            return;
        }

        lock (_gate)
        {
            if (_loaderRunning)
            {
                Post(new { type = "loader-done", ok = false, versionId, loader, versionIdResult = (string?)null, error = "已有加载器安装任务在进行中" }, id);
                return;
            }

            _loaderRunning = true;
            _loaderCts = new CancellationTokenSource();
        }

        var token = _loaderCts!.Token;
        IProgress<InstallProgress> progress = new SyncProgress<InstallProgress>(p => Post(new
        {
            type = "loader-progress",
            versionId,
            loader,
            phase = p.Phase.ToString(),
            fraction = Math.Round(Math.Clamp(p.Fraction, 0, 1), 4),
            message = p.Message,
        }, id));

        try
        {
            Post(new { type = "loader-start", versionId, loader }, id);

            var paths = GetGamePaths();
            paths.EnsureSharedDirectories();
            if (!File.Exists(paths.VersionJsonPath(versionId)))
            {
                throw new InvalidOperationException($"未找到版本 {versionId}，请先安装原版。");
            }

            // 传入的可能是加载器版本（如 1.20.1-fabric-0.15.x）；加载器要基于它的 inheritsFrom 原版版本安装。
            var baseVersion = GameVersionLoader.Read(paths, versionId)?.InheritsFrom;
            if (string.IsNullOrWhiteSpace(baseVersion))
            {
                baseVersion = versionId;
            }

            if (!File.Exists(paths.VersionJsonPath(baseVersion)) || !File.Exists(paths.VersionJarPath(baseVersion)))
            {
                throw new InvalidOperationException($"原版 {baseVersion} 尚未安装完整，请先安装原版。");
            }

            var limitBps = Math.Max(0, speedKb) * 1024;
            using var engine = new DownloadEngine(
                maxConnections: 8,
                chunkSizeKb: 1024,
                speedLimitBytesPerSecond: limitBps);

            LoaderInstallResult result;
            if (loader == "fabric")
            {
                var fabric = new FabricInstaller(_http, engine);
                result = await fabric.InstallAsync(baseVersion, null, paths, progress, token).ConfigureAwait(false);
            }
            else
            {
                var javaMajor = ReadJavaMajor(paths, baseVersion);
                Post(new { type = "loader-progress", versionId, loader, phase = "Java", fraction = 0.05, message = $"准备 Java {javaMajor}…" }, id);
                var dataPaths = GetDataPaths();
                var java = await ResolveJavaAsync(
                    javaMajor,
                    dataPaths,
                    token,
                    msg => Post(new { type = "loader-progress", versionId, loader, phase = "Java", fraction = 0.05, message = msg }, id),
                    p => Post(new
                    {
                        type = "loader-progress",
                        versionId,
                        loader,
                        phase = "Java",
                        fraction = 0.05,
                        message = $"下载 Java {javaMajor}：{p.Percent:0}%",
                    }, id)).ConfigureAwait(false);

                if (loader == "forge")
                {
                    var forge = new ForgeInstaller(_http);
                    result = await forge.InstallAsync(baseVersion, null, paths, java.Path, progress, token).ConfigureAwait(false);
                }
                else
                {
                    var neoForge = new NeoForgeInstaller(_http);
                    result = await neoForge.InstallAsync(baseVersion, null, paths, java.Path, progress, token).ConfigureAwait(false);
                }
            }

            var ok = result.Success && !string.IsNullOrWhiteSpace(result.VersionId);
            var error = ok
                ? null
                : (result.Error ?? (result.Errors.Count > 0 ? string.Join("; ", result.Errors.Take(3)) : "加载器安装失败"));
            Post(new
            {
                type = "loader-done",
                ok,
                versionId,
                loader,
                versionIdResult = result.VersionId,
                error,
            }, id);
        }
        catch (OperationCanceledException)
        {
            Post(new { type = "loader-done", ok = false, versionId, loader, versionIdResult = (string?)null, error = "已取消" }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "loader-done", ok = false, versionId, loader, versionIdResult = (string?)null, error = error.Message }, id);
        }
        finally
        {
            lock (_gate)
            {
                _loaderRunning = false;
                _loaderCts?.Dispose();
                _loaderCts = null;
            }
        }
    }

    private static int ReadJavaMajor(McPaths paths, string versionId)
    {
        try
        {
            var jsonPath = paths.VersionJsonPath(versionId);
            if (File.Exists(jsonPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
                if (doc.RootElement.TryGetProperty("javaVersion", out var javaVersion) &&
                    javaVersion.TryGetProperty("majorVersion", out var majorElement) &&
                    majorElement.TryGetInt32(out var major) &&
                    major > 0)
                {
                    return major;
                }
            }
        }
        catch
        {
            // 退回按版本号推断
        }

        var match = Regex.Match(versionId, @"^1\.(\d+)(?:\.(\d+))?");
        if (match.Success)
        {
            var minor = int.Parse(match.Groups[1].Value);
            if (minor <= 16)
            {
                return 8;
            }

            if (minor == 20 && match.Groups[2].Success && int.Parse(match.Groups[2].Value) >= 5)
            {
                return 21;
            }

            return minor <= 20 ? 17 : 21;
        }

        return 21;
    }

    // ------------------------------------------------------------------ import-modpack

    private async Task ImportModpackAsync(JsonElement root, JsonElement? id)
    {
        var url = GetString(root, "url");
        var fileName = GetString(root, "fileName");
        var sha1 = GetString(root, "sha1");
        var packName = GetString(root, "packName");
        var speedKb = GetLong(root, "speedLimitKb") ?? 0;

        if (string.IsNullOrWhiteSpace(url))
        {
            Post(new { type = "modpack-done", ok = false, error = "缺少整合包下载地址" }, id);
            return;
        }

        lock (_gate)
        {
            if (_modpackRunning)
            {
                Post(new { type = "modpack-done", ok = false, error = "已有整合包导入任务在进行中" }, id);
                return;
            }

            _modpackRunning = true;
        }

        try
        {
            var modpackDir = Path.Combine(_config.DataRootPath, "downloads", "modpacks");
            Directory.CreateDirectory(modpackDir);
            var safeName = Path.GetFileName((string.IsNullOrWhiteSpace(fileName) ? (packName ?? "modpack") : fileName!.Trim()).Trim());
            if (string.IsNullOrWhiteSpace(safeName))
            {
                safeName = "modpack.mrpack";
            }

            if (!safeName.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase))
            {
                safeName += ".mrpack";
            }

            foreach (var bad in Path.GetInvalidFileNameChars())
            {
                safeName = safeName.Replace(bad, '_');
            }

            var packPath = Path.Combine(modpackDir, safeName);

            Post(new { type = "modpack-progress", stage = "download", fraction = 0.0, message = "下载整合包：" + safeName }, id);
            using (var engine = new DownloadEngine(
                maxConnections: 8,
                chunkSizeKb: 1024,
                speedLimitBytesPerSecond: Math.Max(0, speedKb) * 1024))
            {
                var downloaded = await engine.RunAsync(
                    new[]
                    {
                        new DownloadTaskItem
                        {
                            Url = url,
                            DestinationPath = packPath,
                            Sha1 = sha1,
                            Kind = DownloadKind.Other,
                            DisplayName = safeName,
                        },
                    },
                    new SyncProgress<DownloadProgress>(p => Post(new
                    {
                        type = "modpack-progress",
                        stage = "download",
                        fraction = Math.Round(Math.Clamp(p.Percent / 100.0, 0, 1) * 0.1, 4),
                        speedBps = p.BytesPerSecond,
                        message = $"下载整合包：{p.Percent:0}%",
                    }, id)),
                    CancellationToken.None).ConfigureAwait(false);
                if (!downloaded.Success)
                {
                    throw new InvalidOperationException("整合包下载失败：" + string.Join("; ", downloaded.Errors.Take(3)));
                }
            }

            Post(new { type = "modpack-progress", stage = "download", fraction = 0.1, message = "整合包下载完成" }, id);

            var displayName = string.IsNullOrWhiteSpace(packName) ? Path.GetFileNameWithoutExtension(safeName) : packName!;
            await RunModpackImportAsync(packPath, displayName, packPath, speedKb, id).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Post(new { type = "modpack-done", ok = false, error = string.IsNullOrWhiteSpace(error.Message) ? "导入失败（" + error.GetType().Name + "）" : error.Message }, id);
        }
        finally
        {
            lock (_gate)
            {
                _modpackRunning = false;
            }
        }
    }

    // ------------------------------------------------------------------ import-modpack-file（本地整合包 / PCL 导入包）

    /// <summary>本地整合包导入：支持 Modrinth .mrpack，以及 PCL 等启动器导出的「导入包」zip（内含 *.mrpack）。</summary>
    private async Task ImportModpackFileAsync(JsonElement root, JsonElement? id)
    {
        var path = GetString(root, "path");
        if (string.IsNullOrWhiteSpace(path))
        {
            using var dialog = new OpenFileDialog
            {
                Title = "导入本地整合包",
                Filter = "整合包文件 (*.mrpack;*.zip)|*.mrpack;*.zip|Modrinth 整合包 (*.mrpack)|*.mrpack|整合包导入包 (*.zip)|*.zip|所有文件|*.*",
                CheckFileExists = true,
            };
            var dr = dialog.ShowDialog(_owner.AsWindow);
            if (dr != DialogResult.OK)
            {
                Post(new { type = "modpack-done", ok = false, cancelled = true }, id);
                return;
            }

            path = dialog.FileName;
        }

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            Post(new { type = "modpack-done", ok = false, error = "找不到整合包文件：" + path }, id);
            return;
        }

        lock (_gate)
        {
            if (_modpackRunning)
            {
                Post(new { type = "modpack-done", ok = false, error = "已有整合包导入任务在进行中" }, id);
                return;
            }

            _modpackRunning = true;
        }

        try
        {
            var name = Path.GetFileNameWithoutExtension(path);
            Post(new { type = "modpack-progress", stage = "download", fraction = 0.1, message = "读取本地整合包：" + Path.GetFileName(path) }, id);
            await RunModpackImportAsync(path, name, path, 0, id).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Post(new { type = "modpack-done", ok = false, error = string.IsNullOrWhiteSpace(error.Message) ? "导入失败（" + error.GetType().Name + "）" : error.Message }, id);
        }
        finally
        {
            lock (_gate)
            {
                _modpackRunning = false;
            }
        }
    }

    /// <summary>整合包导入公共流程：调用 ModpackImporter 并回传进度与结果（调用方负责 _modpackRunning 锁）。</summary>
    private async Task RunModpackImportAsync(string packPath, string packName, string? zipPath, long speedKb, JsonElement? id)
    {
        try
        {
            var paths = GetGamePaths();
            var dataPaths = GetDataPaths();
            var importer = new ModpackImporter(
                paths,
                Math.Max(0, speedKb) * 1024,
                (stage, fraction, message) => Post(new
                {
                    type = "modpack-progress",
                    stage,
                    fraction = Math.Round(0.1 + 0.9 * Math.Clamp(fraction, 0, 1), 4),
                    message,
                }, id),
                (major, ct) => ResolveJavaAsync(
                    major,
                    dataPaths,
                    ct,
                    msg => Post(new { type = "modpack-progress", stage = "java", fraction = 0.2, message = msg }, id),
                    p => Post(new { type = "modpack-progress", stage = "java", fraction = 0.2, message = $"下载 Java {major}：{p.Percent:0}%" }, id)),
                _http);

            var result = await importer.ImportAsync(packPath, CancellationToken.None).ConfigureAwait(false);
            Post(new
            {
                type = "modpack-done",
                ok = result.Success,
                versionId = result.VersionId,
                loader = result.Loader,
                error = result.Error,
                skipped = result.SkippedFiles.Count,
                packPath,
                name = packName,
                zipPath = zipPath ?? packPath,
            }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "modpack-done", ok = false, error = string.IsNullOrWhiteSpace(error.Message) ? "导入失败（" + error.GetType().Name + "）" : error.Message }, id);
        }
    }

    // ------------------------------------------------------------------ 版本压缩包

    private void HandleImportVersionZip(JsonElement root, JsonElement? id)
    {
        var path = GetString(root, "path");
        if (string.IsNullOrWhiteSpace(path))
        {
            using var dialog = new OpenFileDialog
            {
                Title = "导入版本压缩包",
                Filter = "ZIP 压缩包|*.zip|所有文件|*.*",
                CheckFileExists = true,
            };
            if (dialog.ShowDialog(_owner.AsWindow) != DialogResult.OK)
            {
                Post(new { type = "version-imported", ok = false, cancelled = true }, id);
                return;
            }

            path = dialog.FileName;
        }

        try
        {
            var paths = GetGamePaths();
            var (versionId, versionDir) = VersionArchive.Import(path, paths);
            Post(new { type = "version-imported", ok = true, versionId, path = versionDir, versionDir, zipPath = path }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "version-imported", ok = false, error = error.Message, message = error.Message }, id);
        }
    }

    private void HandleExportVersionZip(JsonElement root, JsonElement? id)
    {
        var versionId = GetString(root, "versionId");
        if (string.IsNullOrWhiteSpace(versionId))
        {
            Post(new { type = "version-exported", ok = false, error = "缺少版本号" }, id);
            return;
        }

        try
        {
            var zipPath = VersionArchive.Export(versionId, GetGamePaths());
            Post(new { type = "version-exported", ok = true, versionId, path = zipPath }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "version-exported", ok = false, versionId, error = error.Message, message = error.Message }, id);
        }
    }

    // ------------------------------------------------------------------ launch / stop

    /// <summary>在程序内直接启动游戏：读本地版本 JSON、准备 Java、组装参数、拉起 java 进程。</summary>
    private async Task LaunchGameAsync(string versionId, string? username, int memoryMb, string? isolation, JsonElement? id)
    {
        CancellationToken token;
        lock (_gate)
        {
            if (_game is not null)
            {
                Post(new { type = "launch-error", versionId, message = $"游戏已在运行（{_runningVersion}），请先退出当前游戏。" }, id);
                return;
            }

            _gameCts = new CancellationTokenSource();
            token = _gameCts.Token;
        }

        var paths = GetGamePaths();
        var mode = NormalizeIsolationValue(isolation, _config);
        var instanceDir = InstanceDirFor(versionId, mode);
        try
        {
            Directory.CreateDirectory(instanceDir);
            Post(new { type = "launch-start", versionId, target = instanceDir, minecraftDir = paths.Root, instanceDir, isolation = mode }, id);

            var json = GameVersionLoader.Load(paths, versionId);
            var required = json.JavaVersion?.MajorVersion ?? 8;
            Post(new { type = "launch-phase", message = $"需要 Java {required}，正在检测…" }, id);
            var java = await ResolveJavaAsync(
                required,
                GetDataPaths(),
                token,
                msg => Post(new { type = "launch-phase", message = msg }, id),
                p => Post(new { type = "launch-phase", message = $"下载 Java {required}：{p.Percent:0}%" }, id)).ConfigureAwait(false);
            _activeJava = java;

            var name = string.IsNullOrWhiteSpace(username) ? _config.OfflineUsername : username;
            var session = OfflineAccount.Create(name);
            var memory = memoryMb > 0 ? memoryMb : _config.MemoryMb;

            var options = new LaunchOptions
            {
                Paths = paths,
                VersionId = versionId,
                Json = json,
                InstanceDir = instanceDir,
                Session = session,
                MemoryMb = memory,
                JavaPath = java.Path,
            };

            // v9.3.0 A07：首次启动默认游戏语言为简体中文（仅当 options.txt 缺少 lang 项时追加，不覆盖已有设置）
            try
            {
                var optionsFile = Path.Combine(instanceDir, "options.txt");
                var lines = File.Exists(optionsFile) ? new List<string>(File.ReadAllLines(optionsFile)) : new List<string>();
                if (!lines.Any(l => l.StartsWith("lang:", StringComparison.OrdinalIgnoreCase)))
                {
                    lines.Add("lang:zh_cn");
                    File.WriteAllLines(optionsFile, lines);
                }
            }
            catch { }

            var logPath = Path.Combine(paths.Logs, $"mchub-{versionId}-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            _gameLogTimer?.Dispose();
            _gameLogTimer = new System.Threading.Timer(_ => DrainGameLogs(), null, 200, 200);

            var game = GameLauncher.Start(options, logPath, line =>
            {
                if (_gameLogLines.Count < 20000)
                {
                    _gameLogLines.Enqueue(line);
                }
            });

            _game = game;
            _runningVersion = versionId;
            Post(new
            {
                type = "game-started",
                versionId,
                username = session.Username,
                java = java.Path,
                memoryMb = memory,
                logPath,
                isolation = mode,
                instanceDir,
            }, id);

            var code = await game.ExitTask.ConfigureAwait(false);
            var wasCancelled = _stopping;
            _stopping = false;
            Post(new { type = "game-exited", versionId, code, cancelled = wasCancelled });
        }
        catch (OperationCanceledException)
        {
            Post(new { type = "game-exited", versionId, code = -1, cancelled = true });
        }
        catch (Exception error)
        {
            Post(new { type = "launch-error", versionId, message = error.Message }, id);
        }
        finally
        {
            try { _gameLogTimer?.Dispose(); } catch { /* ignore */ }
            _gameLogTimer = null;
            DrainGameLogs();
            lock (_gate)
            {
                _game?.Dispose();
                _game = null;
                _runningVersion = null;
                _gameCts?.Dispose();
                _gameCts = null;
            }

            Post(BuildStatus());
        }
    }

    private void StopGame()
    {
        try
        {
            if (_game is { } game && !game.Process.HasExited)
            {
                _stopping = true;
                try { _gameCts?.Cancel(); } catch { /* ignore */ }
                game.Process.Kill(entireProcessTree: true);
                Post(new { type = "game-stopping" });
            }
        }
        catch (Exception error)
        {
            Post(new { type = "launch-error", message = "停止游戏失败：" + error.Message });
        }
    }

    private void DrainGameLogs()
    {
        if (_gameLogLines.IsEmpty)
        {
            return;
        }

        var batch = new List<string>();
        while (batch.Count < 200 && _gameLogLines.TryDequeue(out var line))
        {
            batch.Add(line);
        }

        if (batch.Count > 0)
        {
            Post(new { type = "game-log", lines = batch });
        }
    }

    // ------------------------------------------------------------------ PCL 兼容

    private void LaunchPcl()
    {
        var pcl = PclLocator.Detect(_config);
        if (pcl is null)
        {
            Post(new { type = "pcl-launch-error", message = "没有找到 PCL 主程序。请在「设置 → 选择 PCL 主程序…」里指定。" });
            return;
        }

        try
        {
            var dir = Path.GetDirectoryName(pcl);
            Process.Start(new ProcessStartInfo(pcl)
            {
                UseShellExecute = true,
                WorkingDirectory = string.IsNullOrEmpty(dir) ? AppContext.BaseDirectory : dir,
            });
            Post(new { type = "pcl-launched", path = pcl });
        }
        catch (Exception error)
        {
            Post(new { type = "pcl-launch-error", message = "启动 PCL 失败：" + error.Message });
        }
    }

    private void OpenPclDirectory()
    {
        var pcl = PclLocator.Detect(_config);
        if (pcl is null)
        {
            Post(new { type = "pcl-launch-error", message = "没有找到 PCL 主程序。" });
            return;
        }

        var dir = Path.GetDirectoryName(pcl) ?? AppContext.BaseDirectory;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
        }
        catch (Exception error)
        {
            Post(new { type = "pcl-launch-error", message = "打开目录失败：" + error.Message });
        }
    }

    // ------------------------------------------------------------------ 收藏夹 / 本地文件 / 上传

    private string FavoritesFilesDir()
    {
        var dir = Path.Combine(_config.DataRootPath, "data", "favorites", "files");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private string UploadsDir()
    {
        var dir = Path.Combine(_config.DataRootPath, "data", "uploads");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private string UploadTmpDir()
    {
        var dir = Path.Combine(_config.DataRootPath, "data", "tmp");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string SanitizeFileName(string? name, string fallback = "file.bin")
    {
        var safe = Path.GetFileName((name ?? string.Empty).Trim());
        if (string.IsNullOrWhiteSpace(safe))
        {
            safe = fallback;
        }

        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(safe.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(cleaned) || cleaned is "." or "..")
        {
            cleaned = fallback;
        }

        return cleaned;
    }

    private static string UniqueFilePath(string dir, string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var candidate = Path.Combine(dir, fileName);
        var i = 1;
        while (File.Exists(candidate))
        {
            candidate = Path.Combine(dir, $"{name} ({i}){ext}");
            i++;
        }

        return candidate;
    }

    private void HandlePickLocalMod(JsonElement? id)
    {
        try
        {
            using var dialog = new OpenFileDialog
            {
                Title = "选择本地模组",
                Filter = "模组 / 压缩包|*.jar;*.zip|所有文件|*.*",
                CheckFileExists = true,
            };
            if (dialog.ShowDialog(_owner.AsWindow) != DialogResult.OK)
            {
                Post(new { type = "local-mod-picked", ok = false, cancelled = true }, id);
                return;
            }

            var source = dialog.FileName;
            var dir = FavoritesFilesDir();
            var target = Path.Combine(dir, SanitizeFileName(Path.GetFileName(source)));
            if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(source, target, overwrite: true);
            }

            var info = new FileInfo(target);
            Post(new { type = "local-mod-picked", ok = true, path = target, name = info.Name, size = info.Length }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "local-mod-picked", ok = false, error = error.Message, message = error.Message }, id);
        }
    }

    private void HandleInstallLocalMod(JsonElement root, JsonElement? id)
    {
        var path = GetString(root, "path");
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            Post(new { type = "local-mod-installed", ok = false, error = "本地文件不存在。" }, id);
            return;
        }

        var kind = (GetString(root, "dirKind") ?? "mods").ToLowerInvariant();
        if (kind is not ("mods" or "datapacks" or "shaderpacks" or "resourcepacks"))
        {
            kind = "mods";
        }

        var versionId = GetString(root, "versionId");
        var isolation = GetString(root, "isolation");
        try
        {
            var dir = FolderInInstance(kind, versionId, isolation);
            Directory.CreateDirectory(dir);
            var target = Path.Combine(dir, SanitizeFileName(Path.GetFileName(path)));
            if (!string.Equals(Path.GetFullPath(path), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(path, target, overwrite: true);
            }

            Post(new { type = "local-mod-installed", ok = true, path = target, name = Path.GetFileName(target), dirKind = kind, versionId }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "local-mod-installed", ok = false, error = error.Message, message = error.Message }, id);
        }
    }

    private void HandleListLocalFiles(JsonElement root, JsonElement? id)
    {
        var kind = (GetString(root, "dirKind") ?? "mods").ToLowerInvariant();
        if (kind is not ("mods" or "datapacks" or "shaderpacks" or "resourcepacks"))
        {
            kind = "mods";
        }

        var minecraftDir = _config.ResolveMinecraftDir();
        var files = new List<LocalFileDto>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Scan(string dir, string? versionId)
        {
            if (!Directory.Exists(dir))
            {
                return;
            }

            try
            {
                foreach (var info in new DirectoryInfo(dir).EnumerateFiles())
                {
                    if (info.Name.StartsWith('.'))
                    {
                        continue;
                    }

                    var full = info.FullName;
                    if (!seen.Add(full))
                    {
                        continue;
                    }

                    files.Add(new LocalFileDto(
                        info.Name,
                        full,
                        info.Length,
                        info.LastWriteTimeUtc.ToString("o"),
                        versionId));
                }
            }
            catch
            {
                // 目录不可读时跳过
            }
        }

        Scan(Path.Combine(minecraftDir, kind), null);
        var versionsDir = Path.Combine(minecraftDir, "versions");
        if (Directory.Exists(versionsDir))
        {
            foreach (var versionDir in Directory.GetDirectories(versionsDir))
            {
                Scan(Path.Combine(versionDir, kind), Path.GetFileName(versionDir));
            }
        }

        var ordered = files.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToList();
        Post(new { type = "local-files", dirKind = kind, files = ordered }, id);
    }

    private void HandleCopyFile(JsonElement root, JsonElement? id)
    {
        var path = GetString(root, "path");
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            Post(new { type = "file-copied", ok = false, error = "文件不存在。" }, id);
            return;
        }

        try
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "选择要复制到的文件夹",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = true,
            };
            if (dialog.ShowDialog(_owner.AsWindow) != DialogResult.OK)
            {
                Post(new { type = "file-copied", ok = false, cancelled = true }, id);
                return;
            }

            var target = UniqueFilePath(dialog.SelectedPath, SanitizeFileName(Path.GetFileName(path)));
            File.Copy(path, target, overwrite: false);
            Post(new { type = "file-copied", ok = true, path = target, name = Path.GetFileName(target) }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "file-copied", ok = false, error = error.Message, message = error.Message }, id);
        }
    }

    private void HandleCopyText(JsonElement root, JsonElement? id)
    {
        var text = root.TryGetProperty("text", out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

        try
        {
            Clipboard.SetText(text);
            Post(new { type = "clipboard-copied", ok = true }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "clipboard-copied", ok = false, error = error.Message, message = error.Message }, id);
        }
    }

    private void HandleRevealFile(JsonElement root, JsonElement? id)
    {
        var path = GetString(root, "path");
        if (string.IsNullOrWhiteSpace(path))
        {
            Post(new { type = "file-revealed", ok = false, error = "缺少路径。" }, id);
            return;
        }

        try
        {
            if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
            }
            else if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
            }
            else
            {
                Post(new { type = "file-revealed", ok = false, error = "路径不存在。" }, id);
                return;
            }

            Post(new { type = "file-revealed", ok = true, path }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "file-revealed", ok = false, error = error.Message, message = error.Message }, id);
        }
    }

    private void HandleUploadBegin(JsonElement root, JsonElement? id)
    {
        try
        {
            var name = SanitizeFileName(GetString(root, "name") ?? "file.bin");
            var target = (GetString(root, "target") ?? "upload").ToLowerInvariant();
            var dir = target == "favorite-mod" ? FavoritesFilesDir() : UploadsDir();
            var uploadId = Guid.NewGuid().ToString("N");
            var session = new UploadSession
            {
                UploadId = uploadId,
                TempPath = Path.Combine(UploadTmpDir(), "up-" + uploadId + ".part"),
                TargetPath = Path.Combine(dir, name),
                Name = name,
                Size = GetLong(root, "size") ?? 0,
            };
            _uploads[uploadId] = session;
            Post(new { type = "upload-ready", uploadId, name, path = session.TargetPath }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "upload-ready", uploadId = "", ok = false, error = error.Message, message = error.Message }, id);
        }
    }

    private void HandleUploadChunk(JsonElement root, JsonElement? id)
    {
        var uploadId = GetString(root, "uploadId");
        var data = GetString(root, "data");
        var index = GetInt(root, "index") ?? 0;
        if (string.IsNullOrWhiteSpace(uploadId) || string.IsNullOrWhiteSpace(data) || !_uploads.TryGetValue(uploadId, out var session))
        {
            Post(new { type = "upload-ack", uploadId, index, ok = false, error = "上传会话不存在。" }, id);
            return;
        }

        try
        {
            var bytes = Convert.FromBase64String(data);
            using (var stream = new FileStream(session.TempPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            {
                stream.Write(bytes, 0, bytes.Length);
            }

            Post(new { type = "upload-ack", uploadId, index, ok = true }, id);
        }
        catch (Exception error)
        {
            Post(new { type = "upload-ack", uploadId, index, ok = false, error = error.Message, message = error.Message }, id);
        }
    }

    private void HandleUploadEnd(JsonElement root, JsonElement? id)
    {
        var uploadId = GetString(root, "uploadId");
        if (string.IsNullOrWhiteSpace(uploadId) || !_uploads.TryRemove(uploadId, out var session))
        {
            Post(new { type = "upload-done", uploadId, ok = false, error = "上传会话不存在。" }, id);
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(session.TargetPath)!);
            File.Move(session.TempPath, session.TargetPath, overwrite: true);
            var info = new FileInfo(session.TargetPath);
            Post(new { type = "upload-done", uploadId, ok = true, path = session.TargetPath, name = session.Name, size = info.Length }, id);
        }
        catch (Exception error)
        {
            try
            {
                if (File.Exists(session.TempPath))
                {
                    File.Delete(session.TempPath);
                }
            }
            catch
            {
                // ignore
            }

            Post(new { type = "upload-done", uploadId, ok = false, error = error.Message, message = error.Message }, id);
        }
    }

    private void HandleUploadCancel(JsonElement root, JsonElement? id)
    {
        var uploadId = GetString(root, "uploadId");
        if (!string.IsNullOrWhiteSpace(uploadId) && _uploads.TryRemove(uploadId, out var session))
        {
            try
            {
                if (File.Exists(session.TempPath))
                {
                    File.Delete(session.TempPath);
                }
            }
            catch
            {
                // ignore
            }
        }

        Post(new { type = "upload-cancelled", uploadId }, id);
    }

    // ------------------------------------------------------------------ 回传

    private void Post(object payload, JsonElement? id = null)
    {
        if (_disposed)
        {
            return;
        }

        string json;
        try
        {
            var node = JsonSerializer.SerializeToNode(payload);
            if (node is JsonObject obj && id is { } idValue)
            {
                obj["id"] = JsonNode.Parse(idValue.GetRawText());
            }

            json = node?.ToJsonString() ?? "{}";
        }
        catch
        {
            return;
        }

        try
        {
            _send(json);
        }
        catch
        {
            // 窗口关闭/页面切换期间回传失败
        }
    }

    // ------------------------------------------------------------------ JSON 读取辅助

    private static JsonElement? GetId(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("id", out var id) &&
            id.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
        {
            return id.Clone();
        }

        return null;
    }

    private static string? GetString(JsonElement root, string name)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString()!.Trim(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null,
        };
    }

    private static int? GetInt(JsonElement root, string name)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number)
        {
            if (value.TryGetInt32(out var number))
            {
                return number;
            }

            if (value.TryGetDouble(out var real))
            {
                return (int)Math.Round(real);
            }
        }
        else if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static long? GetLong(JsonElement root, string name)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number)
        {
            if (value.TryGetInt64(out var number))
            {
                return number;
            }

            if (value.TryGetDouble(out var real))
            {
                return (long)Math.Round(real);
            }
        }
        else if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static bool? GetBool(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String when bool.TryParse(value.GetString(), out var parsed) => parsed,
        JsonValueKind.Number when value.TryGetInt32(out var number) => number != 0,
        _ => null,
    };
}

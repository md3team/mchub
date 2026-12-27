using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using MChub.Core.Paths;

namespace MChub.Core.Minecraft;

/// <summary>Forge 安装器：下载 installer jar，静默执行 --installClient，产出继承版本的 Forge 客户端。</summary>
public sealed class ForgeInstaller
{
    public const string PromotionsUrl = "https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json";
    public const string MavenBase = "https://maven.minecraftforge.net";

    private readonly HttpClient _http;

    public ForgeInstaller(HttpClient http)
    {
        _http = http;
    }

    public async Task<string?> GetRecommendedVersionAsync(string mcVersion, CancellationToken cancellationToken = default)
    {
        var json = await _http.GetStringAsync(PromotionsUrl, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("promos", out var promos))
        {
            return null;
        }

        foreach (var key in new[] { mcVersion + "-recommended", mcVersion + "-latest" })
        {
            if (promos.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        return null;
    }

    public async Task<LoaderInstallResult> InstallAsync(
        string mcVersion,
        string? forgeVersion,
        McPaths paths,
        string javaPath,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        paths.EnsureSharedDirectories();

        if (!File.Exists(paths.VersionJsonPath(mcVersion)) || !File.Exists(paths.VersionJarPath(mcVersion)))
        {
            return new LoaderInstallResult(false, null, null, 0, 0, $"请先安装原版 {mcVersion}。", []);
        }

        progress?.Report(new InstallProgress(InstallPhase.Preparing, 0, "查询 Forge 版本"));

        var version = string.IsNullOrWhiteSpace(forgeVersion)
            ? await GetRecommendedVersionAsync(mcVersion, cancellationToken).ConfigureAwait(false)
            : forgeVersion.Trim();

        if (string.IsNullOrWhiteSpace(version))
        {
            return new LoaderInstallResult(false, null, null, 0, 0, $"Forge 没有适配 {mcVersion} 的稳定版本。", []);
        }

        var fullVersion = $"{mcVersion}-{version}";
        var customId = $"{mcVersion}-forge-{version}";
        var installerUrl = $"{MavenBase}/net/minecraftforge/forge/{fullVersion}/forge-{fullVersion}-installer.jar";
        var installerPath = Path.Combine(paths.Cache, $"forge-{fullVersion}-installer.jar");

        progress?.Report(new InstallProgress(InstallPhase.Preparing, 0.02, "下载 Forge 安装器"));
        try
        {
            await InstallerSupport.DownloadAsync(_http, installerUrl, installerPath, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return new LoaderInstallResult(false, null, version, 0, 0, "下载 Forge 安装器失败：" + ex.Message, [ex.ToString()]);
        }

        await InstallerSupport.EnsureLauncherProfilesAsync(paths, cancellationToken).ConfigureAwait(false);

        // v9.1.1：先从国内镜像补齐安装器 version.json / install_profile.json 中列出的库，
        // 避免境内网络访问 maven.minecraftforge.net / maven.neoforged.net 逐库超时。
        var prefetchedForge = await InstallerSupport.PrefetchLibrariesFromInstallerAsync(_http, installerPath, paths, cancellationToken).ConfigureAwait(false);
        if (prefetchedForge > 0)
        {
            progress?.Report(new InstallProgress(InstallPhase.Preparing, 0.09, $"已从国内镜像补齐 {prefetchedForge} 个库"));
        }

        progress?.Report(new InstallProgress(InstallPhase.Preparing, 0.1, "运行 Forge 安装器（下载库与补丁）"));

        var (exitCode, lines) = await InstallerSupport.RunInstallerAsync(
            javaPath,
            installerPath,
            paths.Root,
            cancellationToken).ConfigureAwait(false);

        var installed = File.Exists(paths.VersionJsonPath(customId));
        progress?.Report(new InstallProgress(InstallPhase.Completed, 1, installed ? "Forge 安装完成" : "Forge 安装失败"));

        return new LoaderInstallResult(
            installed,
            installed ? customId : null,
            version,
            0,
            0,
            installed ? null : $"Forge 安装器失败（退出码 {exitCode}）",
            lines);
    }
}

/// <summary>NeoForge 安装器：与 Forge 相同的 installer 流程，版本来自 maven-metadata。</summary>
public sealed class NeoForgeInstaller
{
    public const string MetadataUrl = "https://maven.neoforged.net/releases/net/neoforged/neoforge/maven-metadata.xml";
    public const string MavenBase = "https://maven.neoforged.net/releases";

    /// <summary>v8：官方源优先，失败后回退到 BMCLAPI 镜像（国内加速）。</summary>
    public static readonly string[] MetadataUrls =
    {
        MetadataUrl,
        "https://bmclapi2.bangbang93.com/maven/net/neoforged/neoforge/maven-metadata.xml",
    };

    public static readonly string[] MavenBases =
    {
        MavenBase,
        "https://bmclapi2.bangbang93.com/maven",
    };

    private readonly HttpClient _http;

    public NeoForgeInstaller(HttpClient http)
    {
        _http = http;
    }

    /// <summary>按 MC 版本推断 NeoForge 版本线：1.21.1 → 21.1.x。</summary>
    public static string VersionLine(string mcVersion)
    {
        var parts = mcVersion.Split('.');
        if (parts.Length >= 3 && int.TryParse(parts[1], out var minor))
        {
            return $"{parts[1]}.{parts[2]}.";
        }

        return mcVersion + ".";
    }

    public async Task<IReadOnlyList<string>> GetVersionsAsync(string mcVersion, CancellationToken cancellationToken = default)
    {
        string? xml = null;
        Exception? last = null;
        foreach (var url in MetadataUrls)
        {
            try
            {
                xml = await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(xml))
                {
                    break;
                }
            }
            catch (Exception ex)
            {
                last = ex;
            }
        }

        if (string.IsNullOrWhiteSpace(xml))
        {
            throw last ?? new InvalidOperationException("无法获取 NeoForge 版本列表。");
        }

        var document = System.Xml.Linq.XDocument.Parse(xml);
        var line = VersionLine(mcVersion);
        return document.Descendants("version")
            .Select(e => e.Value)
            .Where(v => v.StartsWith(line, StringComparison.Ordinal))
            .Reverse()
            .ToList();
    }

    public async Task<LoaderInstallResult> InstallAsync(
        string mcVersion,
        string? neoforgeVersion,
        McPaths paths,
        string javaPath,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        paths.EnsureSharedDirectories();

        if (!File.Exists(paths.VersionJsonPath(mcVersion)) || !File.Exists(paths.VersionJarPath(mcVersion)))
        {
            return new LoaderInstallResult(false, null, null, 0, 0, $"请先安装原版 {mcVersion}。", []);
        }

        progress?.Report(new InstallProgress(InstallPhase.Preparing, 0, "查询 NeoForge 版本"));

        string? version = neoforgeVersion?.Trim();
        if (string.IsNullOrWhiteSpace(version))
        {
            try
            {
                var versions = await GetVersionsAsync(mcVersion, cancellationToken).ConfigureAwait(false);
                version = versions.FirstOrDefault();
            }
            catch (Exception ex)
            {
                return new LoaderInstallResult(false, null, null, 0, 0, "读取 NeoForge 版本列表失败：" + ex.Message, [ex.ToString()]);
            }
        }

        if (string.IsNullOrWhiteSpace(version))
        {
            return new LoaderInstallResult(false, null, null, 0, 0, $"NeoForge 没有适配 {mcVersion} 的版本。", []);
        }

        var customId = $"{mcVersion}-neoforge-{version}";
        var installerPath = Path.Combine(paths.Cache, $"neoforge-{version}-installer.jar");

        progress?.Report(new InstallProgress(InstallPhase.Preparing, 0.02, "下载 NeoForge 安装器"));
        Exception? downloadError = null;
        foreach (var mavenBase in MavenBases)
        {
            var installerUrl = $"{mavenBase}/net/neoforged/neoforge/{version}/neoforge-{version}-installer.jar";
            try
            {
                await InstallerSupport.DownloadAsync(_http, installerUrl, installerPath, cancellationToken).ConfigureAwait(false);
                downloadError = null;
                break;
            }
            catch (Exception ex)
            {
                downloadError = ex;
            }
        }

        if (downloadError is not null)
        {
            return new LoaderInstallResult(false, null, version, 0, 0, "下载 NeoForge 安装器失败（官方源与镜像源均不可用）：" + downloadError.Message, [downloadError.ToString()]);
        }

        await InstallerSupport.EnsureLauncherProfilesAsync(paths, cancellationToken).ConfigureAwait(false);

        // v9.1.1：先从国内镜像补齐安装器 version.json / install_profile.json 中列出的库，
        // 避免境内网络访问 maven.neoforged.net 逐库超时。
        var prefetched = await InstallerSupport.PrefetchLibrariesFromInstallerAsync(_http, installerPath, paths, cancellationToken).ConfigureAwait(false);
        if (prefetched > 0)
        {
            progress?.Report(new InstallProgress(InstallPhase.Preparing, 0.09, $"已从国内镜像补齐 {prefetched} 个库"));
        }

        progress?.Report(new InstallProgress(InstallPhase.Preparing, 0.1, "运行 NeoForge 安装器（下载库与补丁）"));

        var (exitCode, lines) = await InstallerSupport.RunInstallerAsync(
            javaPath,
            installerPath,
            paths.Root,
            cancellationToken).ConfigureAwait(false);

        // v9.1.1：NeoForge 安装器实际写入的版本目录是 "neoforge-<version>"（如 neoforge-21.1.218），
        // 并不是 "<mc>-neoforge-<version>"；两种命名都探测，避免“退出码 0 但判定失败”。
        var installedId = new[] { $"neoforge-{version}", customId }.FirstOrDefault(id => File.Exists(paths.VersionJsonPath(id)));
        var installed = installedId is not null;
        progress?.Report(new InstallProgress(InstallPhase.Completed, 1, installed ? "NeoForge 安装完成" : "NeoForge 安装失败"));

        return new LoaderInstallResult(
            installed,
            installedId,
            version,
            0,
            0,
            installed ? null : $"NeoForge 安装器失败（退出码 {exitCode}）",
            lines);
    }
}

internal static class InstallerSupport
{
    /// <summary>国内可用的 Maven 镜像基址（BMCLAPI 会 302 到 USTC 等镜像）。</summary>
    private static readonly string[] LibraryMirrorBases =
    {
        "https://bmclapi2.bangbang93.com/maven/",
    };

    /// <summary>
    /// v9.1.1：读取安装器 jar 内 version.json / install_profile.json 的 libraries[].downloads.artifact，
    /// 把 libraries/ 下缺失的文件从 BMCLAPI 镜像预取回来（校验 sha1）。返回补齐的数量。
    /// 安装器直接连 maven.neoforged.net 在境内常超时（每个库等 20s+ 后失败），预取后安装器直接命中本地文件。
    /// </summary>
    public static async Task<int> PrefetchLibrariesFromInstallerAsync(
        HttpClient http,
        string installerPath,
        McPaths paths,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(installerPath))
        {
            return 0;
        }

        var wanted = new List<(string Path, string? Sha1)>();
        try
        {
            using var zip = ZipFile.OpenRead(installerPath);
            foreach (var entryName in new[] { "version.json", "install_profile.json" })
            {
                var entry = zip.GetEntry(entryName);
                if (entry is null)
                {
                    continue;
                }

                await using var stream = entry.Open();
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (!doc.RootElement.TryGetProperty("libraries", out var libs) || libs.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var lib in libs.EnumerateArray())
                {
                    if (lib.ValueKind != JsonValueKind.Object || !lib.TryGetProperty("downloads", out var downloads) || downloads.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    if (!downloads.TryGetProperty("artifact", out var artifact) || artifact.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    var rel = artifact.TryGetProperty("path", out var pv) ? pv.GetString() : null;
                    if (string.IsNullOrWhiteSpace(rel))
                    {
                        continue;
                    }

                    var sha1 = artifact.TryGetProperty("sha1", out var sv) ? sv.GetString() : null;
                    wanted.Add((rel!, sha1));
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return 0;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fetched = 0;
        foreach (var (rel, sha1) in wanted)
        {
            if (!seen.Add(rel) || rel.Contains("..") || rel.StartsWith('/'))
            {
                continue;
            }

            var dest = Path.Combine(paths.Libraries, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(dest) && new FileInfo(dest).Length > 0)
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            foreach (var baseUrl in LibraryMirrorBases)
            {
                try
                {
                    var url = baseUrl.TrimEnd('/') + "/" + rel;
                    await DownloadAsync(http, url, dest, cancellationToken).ConfigureAwait(false);
                    if (!string.IsNullOrEmpty(sha1) && !string.Equals(Sha1Of(dest), sha1, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(dest); } catch { /* ignore */ }
                        continue;
                    }

                    fetched++;
                    break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    try { File.Delete(dest); } catch { /* ignore */ }
                }
            }
        }

        return fetched;
    }

    private static string Sha1Of(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA1.HashData(stream)).ToLowerInvariant();
    }

    public static async Task DownloadAsync(HttpClient http, string url, string destination, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        await using var stream = await http.GetStreamAsync(url, cancellationToken).ConfigureAwait(false);
        await using var file = File.Create(destination);
        await stream.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Forge/NeoForge 安装器要求目标目录存在原版启动器 profile 文件。</summary>
    public static async Task EnsureLauncherProfilesAsync(McPaths paths, CancellationToken cancellationToken)
    {
        var profilesPath = Path.Combine(paths.Root, "launcher_profiles.json");
        if (!File.Exists(profilesPath))
        {
            await File.WriteAllTextAsync(profilesPath, "{\"profiles\":{},\"settings\":{},\"version\":3}", cancellationToken).ConfigureAwait(false);
        }
    }

    public static async Task<(int ExitCode, IReadOnlyList<string> Lines)> RunInstallerAsync(
        string javaPath,
        string installerPath,
        string root,
        CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = javaPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = root,
        };
        psi.ArgumentList.Add("-jar");
        psi.ArgumentList.Add(installerPath);
        psi.ArgumentList.Add("--installClient");
        psi.ArgumentList.Add(root);

        var lines = new List<string>();
        using var process = new Process { StartInfo = psi };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (lines)
                {
                    lines.Add(e.Data);
                }
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (lines)
                {
                    lines.Add(e.Data);
                }
            }
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        lock (lines)
        {
            return (process.ExitCode, lines.TakeLast(40).ToList());
        }
    }
}

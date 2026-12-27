using System.Text.Json;
using MChub.Core.Download;
using MChub.Core.Models;
using MChub.Core.Paths;

namespace MChub.Core.Minecraft;

public sealed record LoaderInstallResult(
    bool Success,
    string? VersionId,
    string? LoaderVersion,
    int Files,
    long Bytes,
    string? Error,
    IReadOnlyList<string> Errors);

public sealed record FabricLoaderVersion(string Version, bool Stable);

/// <summary>Fabric 加载器安装：从 meta API 取 profile，下载加载器库并写入版本目录。</summary>
public sealed class FabricInstaller
{
    public const string MetaBase = "https://meta.fabricmc.net";

    private readonly HttpClient _http;
    private readonly DownloadEngine _engine;

    public FabricInstaller(HttpClient http, DownloadEngine engine)
    {
        _http = http;
        _engine = engine;
    }

    public async Task<IReadOnlyList<FabricLoaderVersion>> GetLoaderVersionsAsync(
        string mcVersion,
        CancellationToken cancellationToken = default)
    {
        var url = $"{MetaBase}/v2/versions/loader/{Uri.EscapeDataString(mcVersion)}";
        var json = await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);

        var result = new List<FabricLoaderVersion>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (!item.TryGetProperty("loader", out var loader))
            {
                continue;
            }

            var version = loader.TryGetProperty("version", out var v) ? v.GetString() : null;
            var stable = loader.TryGetProperty("stable", out var s) && s.ValueKind == JsonValueKind.True;
            if (!string.IsNullOrWhiteSpace(version))
            {
                result.Add(new FabricLoaderVersion(version, stable));
            }
        }

        return result;
    }

    /// <summary>安装 Fabric：需要原版版本已安装（版本 JSON 与客户端 jar 存在）。</summary>
    public async Task<LoaderInstallResult> InstallAsync(
        string mcVersion,
        string? loaderVersion,
        McPaths paths,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        paths.EnsureSharedDirectories();

        if (!File.Exists(paths.VersionJsonPath(mcVersion)) || !File.Exists(paths.VersionJarPath(mcVersion)))
        {
            return new LoaderInstallResult(false, null, null, 0, 0, $"请先安装原版 {mcVersion}。", []);
        }

        progress?.Report(new InstallProgress(InstallPhase.Preparing, 0, "查询 Fabric 加载器版本"));

        var versions = await GetLoaderVersionsAsync(mcVersion, cancellationToken).ConfigureAwait(false);
        if (versions.Count == 0)
        {
            return new LoaderInstallResult(false, null, null, 0, 0, $"Fabric 没有适配 {mcVersion} 的加载器版本。", []);
        }

        var chosen = string.IsNullOrWhiteSpace(loaderVersion)
            ? versions.OrderByDescending(v => v.Stable).ThenByDescending(v => v.Version, StringComparer.OrdinalIgnoreCase).First().Version
            : loaderVersion.Trim();

        progress?.Report(new InstallProgress(InstallPhase.Preparing, 0.05, $"下载 Fabric {chosen} 的 profile"));

        var profileUrl = $"{MetaBase}/v2/versions/loader/{Uri.EscapeDataString(mcVersion)}/{Uri.EscapeDataString(chosen)}/profile/json";
        string profileJson;
        try
        {
            profileJson = await _http.GetStringAsync(profileUrl, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return new LoaderInstallResult(false, null, chosen, 0, 0, "获取 Fabric profile 失败：" + ex.Message, [ex.ToString()]);
        }

        VersionJson? profile;
        try
        {
            profile = JsonSerializer.Deserialize<VersionJson>(profileJson);
        }
        catch (JsonException ex)
        {
            return new LoaderInstallResult(false, null, chosen, 0, 0, "Fabric profile 解析失败：" + ex.Message, [ex.ToString()]);
        }

        if (profile is null)
        {
            return new LoaderInstallResult(false, null, chosen, 0, 0, "Fabric profile 为空。", []);
        }

        var customId = $"{mcVersion}-fabric-{chosen}";
        profile.Id = customId;
        profile.InheritsFrom = mcVersion;

        var versionDir = paths.VersionDir(customId);
        Directory.CreateDirectory(versionDir);
        await File.WriteAllTextAsync(
            paths.VersionJsonPath(customId),
            JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }),
            cancellationToken).ConfigureAwait(false);

        var tasks = new List<DownloadTaskItem>();
        foreach (var library in profile.Libraries)
        {
            var artifact = library.Downloads?.Artifact;
            string relativePath;
            string url;
            if (artifact is not null && !string.IsNullOrWhiteSpace(artifact.Path) && !string.IsNullOrWhiteSpace(artifact.Url))
            {
                relativePath = artifact.Path;
                url = artifact.Url;
            }
            else
            {
                relativePath = MavenHelper.ToRelativePath(library.Name);
                var baseUrl = string.IsNullOrWhiteSpace(library.Url) ? MavenHelper.OfficialLibrariesBase : library.Url;
                url = baseUrl.TrimEnd('/') + "/" + relativePath;
            }

            tasks.Add(new DownloadTaskItem
            {
                Url = url,
                DestinationPath = paths.LibraryPath(relativePath),
                Sha1 = artifact?.Sha1,
                Size = artifact?.Size,
                Kind = DownloadKind.Library,
                DisplayName = library.Name,
                Mirrors = MirrorUrls.MirrorsFor(url),
            });
        }

        var mapper = new Progress<DownloadProgress>(p =>
        {
            var fraction = p.TotalFiles > 0 ? (double)p.CompletedFiles / p.TotalFiles : 0;
            progress?.Report(new InstallProgress(
                InstallPhase.DownloadingVersion,
                0.05 + fraction * 0.93,
                p.CurrentFile is null ? "下载 Fabric 库" : "下载 Fabric 库：" + p.CurrentFile));
        });

        var result = await _engine.RunAsync(tasks, mapper, cancellationToken).ConfigureAwait(false);
        progress?.Report(new InstallProgress(InstallPhase.Completed, 1, result.Success ? "Fabric 安装完成" : "Fabric 安装失败"));

        return new LoaderInstallResult(
            result.Success,
            customId,
            chosen,
            result.DownloadedFiles,
            result.DownloadedBytes,
            result.Success ? null : "Fabric 库下载失败",
            result.Errors);
    }
}

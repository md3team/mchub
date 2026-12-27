using System.Text.Json;
using MChub.Core.Download;
using MChub.Core.Models;
using MChub.Core.Paths;

namespace MChub.Core.Minecraft;

public enum InstallPhase
{
    Preparing,
    DownloadingVersion,
    DownloadingAssets,
    Completed,
}

public sealed record InstallProgress(InstallPhase Phase, double Fraction, string Message);

public sealed record InstallResult(
    bool Success,
    int Files,
    int Skipped,
    long Bytes,
    string? Error,
    IReadOnlyList<string> Errors);

/// <summary>把一个版本从清单 JSON 安装到本地：版本文件 + 资源对象。</summary>
public sealed class VersionInstaller
{
    private readonly DownloadEngine _engine;

    public VersionInstaller(DownloadEngine engine)
    {
        _engine = engine;
    }

    public async Task<InstallResult> InstallAsync(
        string versionId,
        VersionJson json,
        McPaths paths,
        bool downloadAssets = true,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(json);

        paths.EnsureSharedDirectories();
        progress?.Report(new InstallProgress(InstallPhase.Preparing, 0, $"写入版本信息：{versionId}"));

        var versionDir = paths.VersionDir(versionId);
        Directory.CreateDirectory(versionDir);
        await File.WriteAllTextAsync(
            paths.VersionJsonPath(versionId),
            JsonSerializer.Serialize(json, new JsonSerializerOptions { WriteIndented = true }),
            cancellationToken).ConfigureAwait(false);

        var plan = VersionPlanner.Create(json, paths, versionId, PlatformContext.CreateCurrent());

        var versionProgress = new Progress<DownloadProgress>(p =>
        {
            var fraction = p.TotalFiles > 0 ? (double)p.CompletedFiles / p.TotalFiles : 0;
            progress?.Report(new InstallProgress(
                InstallPhase.DownloadingVersion,
                fraction * 0.65,
                p.CurrentFile ?? "下载版本文件"));
        });

        var versionResult = await _engine
            .RunAsync(plan.Tasks, versionProgress, cancellationToken)
            .ConfigureAwait(false);

        var files = versionResult.DownloadedFiles;
        var skipped = versionResult.SkippedFiles;
        var bytes = versionResult.DownloadedBytes;

        if (!versionResult.Success)
        {
            return new InstallResult(false, files, skipped, bytes, "版本文件下载失败", versionResult.Errors);
        }

        if (downloadAssets && json.AssetIndex is { } assetIndex)
        {
            var indexPath = paths.AssetIndexPath(assetIndex.Id);
            if (File.Exists(indexPath))
            {
                progress?.Report(new InstallProgress(InstallPhase.DownloadingAssets, 0.65, "读取资源索引"));

                AssetIndexJson index;
                try
                {
                    var indexJson = await File.ReadAllTextAsync(indexPath, cancellationToken).ConfigureAwait(false);
                    index = JsonSerializer.Deserialize<AssetIndexJson>(indexJson) ?? new AssetIndexJson();
                }
                catch (JsonException ex)
                {
                    return new InstallResult(false, files, skipped, bytes, $"资源索引解析失败：{ex.Message}", [ex.ToString()]);
                }

                var assetTasks = VersionPlanner.CreateAssetTasks(paths, index);
                var assetProgress = new Progress<DownloadProgress>(p =>
                {
                    var fraction = p.TotalFiles > 0 ? (double)p.CompletedFiles / p.TotalFiles : 0;
                    progress?.Report(new InstallProgress(
                        InstallPhase.DownloadingAssets,
                        0.65 + fraction * 0.35,
                        p.CurrentFile is null ? "下载游戏资源" : "下载资源：" + p.CurrentFile));
                });

                var assetResult = await _engine
                    .RunAsync(assetTasks, assetProgress, cancellationToken)
                    .ConfigureAwait(false);

                files += assetResult.DownloadedFiles;
                skipped += assetResult.SkippedFiles;
                bytes += assetResult.DownloadedBytes;

                if (!assetResult.Success)
                {
                    return new InstallResult(false, files, skipped, bytes, "游戏资源下载失败", assetResult.Errors);
                }
            }
            else
            {
                progress?.Report(new InstallProgress(InstallPhase.DownloadingAssets, 0.65, "缺少资源索引，跳过资源下载"));
            }
        }

        progress?.Report(new InstallProgress(InstallPhase.Completed, 1, "安装完成"));
        return new InstallResult(true, files, skipped, bytes, null, []);
    }
}

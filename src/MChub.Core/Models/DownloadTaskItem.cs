namespace MChub.Core.Models;

/// <summary>下载任务类型，用于分组统计与展示。</summary>
public enum DownloadKind
{
    ClientJar,
    Library,
    Native,
    AssetIndex,
    AssetObject,
    LogConfig,
    JavaRuntime,
    Other,
}

/// <summary>一条可断点续传的下载任务。</summary>
public sealed class DownloadTaskItem
{
    /// <summary>主下载地址（源站）。</summary>
    public required string Url { get; init; }

    /// <summary>最终落盘路径（绝对路径）。</summary>
    public required string DestinationPath { get; init; }

    /// <summary>期望的 SHA1（小写十六进制），为空则跳过校验。</summary>
    public string? Sha1 { get; init; }

    /// <summary>期望字节数，用于分片与校验，未知时可为 null。</summary>
    public long? Size { get; init; }

    public DownloadKind Kind { get; init; }

    /// <summary>展示名（默认取相对路径）。</summary>
    public string? DisplayName { get; init; }

    /// <summary>镜像地址，按顺序在主地址失败后尝试。</summary>
    public IReadOnlyList<string> Mirrors { get; init; } = [];

    /// <summary>下载完成后解压到的目录（natives 用），为空则不解压。</summary>
    public string? ExtractTo { get; init; }

    /// <summary>解压时跳过的前缀（例如 META-INF/）。</summary>
    public IReadOnlyList<string> ExtractExclude { get; init; } = [];

    public string EffectiveDisplayName =>
        DisplayName ?? Path.GetFileName(DestinationPath);
}

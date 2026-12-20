namespace MChub.Core.Download;

/// <summary>下载进度快照。</summary>
public sealed record DownloadProgress(
    long CompletedBytes,
    long TotalBytes,
    int CompletedFiles,
    int TotalFiles,
    double BytesPerSecond,
    string? CurrentFile)
{
    public double Percent => TotalBytes > 0
        ? Math.Clamp(CompletedBytes * 100.0 / TotalBytes, 0, 100)
        : (TotalFiles > 0 ? Math.Clamp(CompletedFiles * 100.0 / TotalFiles, 0, 100) : 0);

    public TimeSpan? Eta =>
        BytesPerSecond > 1024 && TotalBytes > CompletedBytes
            ? TimeSpan.FromSeconds((TotalBytes - CompletedBytes) / BytesPerSecond)
            : null;
}

/// <summary>一次下载批次的结果。</summary>
public sealed record DownloadResult(
    bool Success,
    int DownloadedFiles,
    int SkippedFiles,
    int FailedFiles,
    long DownloadedBytes,
    IReadOnlyList<string> Errors,
    TimeSpan Elapsed);

using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using MChub.Core.Models;

namespace MChub.Core.Download;

/// <summary>
/// 多文件并发 + 单文件分片 + 断点续传 + SHA1 校验的下载器。
/// 默认 8 个并发文件、1MB 分片；取消后可凭 .part 与 .mchub.json 续传。
/// </summary>
public sealed class DownloadEngine : IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;
    private readonly int _maxConnections;
    private readonly int _chunkSize;
    private long _speedLimitBytesPerSecond;

    public DownloadEngine(
        int maxConnections = 8,
        int chunkSizeKb = 1024,
        HttpClient? httpClient = null,
        long speedLimitBytesPerSecond = 0)
    {
        _maxConnections = Math.Clamp(maxConnections, 1, 32);
        _chunkSize = Math.Clamp(chunkSizeKb, 64, 8192) * 1024;
        _speedLimitBytesPerSecond = Math.Max(0, speedLimitBytesPerSecond);

        if (httpClient is null)
        {
            _http = new HttpClient(new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                AllowAutoRedirect = true,
            })
            {
                // 单次请求上限：避免服务端卡住连接时整个下载永远挂起；分片请求 1MB/片，正常远低于此值。
                Timeout = TimeSpan.FromMinutes(8),
            };
            // 部分镜像站（BMCLAPI 重定向到的 CERNET / USTC 镜像等）会拒绝空 User-Agent 的请求（403）。
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("MChub/9.1");
            _ownsHttpClient = true;
        }
        else
        {
            _http = httpClient;
        }
    }

    /// <summary>每秒字节上限（0=不限速）；所有并发下载共享同一份额度。</summary>
    public long SpeedLimitBytesPerSecond
    {
        get => _speedLimitBytesPerSecond;
        set => _speedLimitBytesPerSecond = Math.Max(0, value);
    }

    public async Task<DownloadResult> RunAsync(
        IReadOnlyList<DownloadTaskItem> tasks,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var limiter = _speedLimitBytesPerSecond > 0 ? new BandwidthLimiter(_speedLimitBytesPerSecond) : null;
        var stopwatch = Stopwatch.StartNew();
        var totalBytes = tasks.Sum(t => t.Size ?? 0);
        var errors = new ConcurrentQueue<string>();
        long completedBytes = 0;
        int completedFiles = 0, skippedFiles = 0, failedFiles = 0;
        string? currentFile = null;
        long lastReportMs = -300;

        void Report(bool force)
        {
            var now = stopwatch.ElapsedMilliseconds;
            if (!force && now - lastReportMs < 200)
            {
                return;
            }

            lastReportMs = now;
            var done = Interlocked.Read(ref completedBytes);
            var speed = stopwatch.Elapsed.TotalSeconds > 0.5 ? done / stopwatch.Elapsed.TotalSeconds : 0;
            progress?.Report(new DownloadProgress(
                done, totalBytes,
                Volatile.Read(ref completedFiles), tasks.Count,
                speed, Volatile.Read(ref currentFile)));
        }

        void AddBytes(long delta)
        {
            Interlocked.Add(ref completedBytes, delta);
            Report(false);
        }

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = _maxConnections,
            CancellationToken = cancellationToken,
        };

        await Parallel.ForEachAsync(tasks, parallelOptions, async (task, ct) =>
        {
            Volatile.Write(ref currentFile, task.EffectiveDisplayName);

            if (IsAlreadyCompleted(task))
            {
                // 已下载的 jar 仍可能没有解压（例如上次中断或旧版本漏解压），补一次。
                if (task.ExtractTo is not null)
                {
                    try
                    {
                        ExtractIfNeeded(task);
                    }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref failedFiles);
                        errors.Enqueue($"{task.EffectiveDisplayName}: {ex.Message}");
                        return;
                    }
                }

                Interlocked.Increment(ref skippedFiles);
                Interlocked.Add(ref completedBytes, task.Size ?? 0);
                Report(false);
                return;
            }

            try
            {
                await DownloadFileAsync(task, AddBytes, ct, limiter);
                Interlocked.Increment(ref completedFiles);
                Report(true);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref failedFiles);
                errors.Enqueue($"{task.EffectiveDisplayName}: {ex.Message}");
            }
        });

        Report(true);
        return new DownloadResult(
            failedFiles == 0,
            completedFiles, skippedFiles, failedFiles,
            Interlocked.Read(ref completedBytes),
            errors.ToArray(), stopwatch.Elapsed);
    }

    private async Task DownloadFileAsync(DownloadTaskItem task, Action<long> addBytes, CancellationToken ct, BandwidthLimiter? limiter)
    {
        var destination = task.DestinationPath;
        var directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var part = destination + ".part";
        var statePath = destination + ".mchub.json";

        var urls = new List<string> { task.Url };
        urls.AddRange(task.Mirrors.Where(m => !string.IsNullOrWhiteSpace(m)));

        Exception? lastError = null;
        for (var i = 0; i < urls.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await DownloadFromUrlAsync(urls[i], task, part, statePath, addBytes, ct, limiter);
                VerifySha1(part, task.Sha1);

                if (task.ExtractTo is not null)
                {
                    ExtractArchive(part, task.ExtractTo, task.ExtractExclude);
                }

                File.Move(part, destination, overwrite: true);
                TryDelete(statePath);
                return;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (InvalidDataException)
            {
                // SHA1 不符：已下载内容不可信，删掉重来。
                TryDelete(part);
                TryDelete(statePath);
                lastError = new InvalidDataException("SHA1 校验失败");
            }
            catch (Exception ex)
            {
                lastError = ex;
                if (i < urls.Count - 1)
                {
                    await Task.Delay(500, ct);
                }
            }
        }

        throw new IOException(
            $"下载失败（已尝试 {urls.Count} 个地址）：{lastError?.Message}", lastError);
    }

    private async Task DownloadFromUrlAsync(
        string url,
        DownloadTaskItem task,
        string part,
        string statePath,
        Action<long> addBytes,
        CancellationToken ct,
        BandwidthLimiter? limiter)
    {
        var state = TryLoadState(statePath, part);
        if (state is not null && task.Size is { } declaredSize && state.TotalSize != declaredSize)
        {
            state = null;
        }

        if (state is null)
        {
            TryDelete(part);
        }

        var total = state?.TotalSize ?? task.Size ?? 0;
        if (total <= 0)
        {
            total = await GetContentLengthAsync(url, ct);
        }

        // 小文件（或大小未知）直接整文件下载，不写分片状态。
        if (total <= 0 || total <= _chunkSize)
        {
            await DownloadWholeAsync(url, part, addBytes, ct, limiter);
            if (state is not null)
            {
                TryDelete(statePath);
            }

            return;
        }

        state ??= new FileChunkState(total, _chunkSize);
        using (var fs = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
        {
            fs.SetLength(total);
        }

        SaveState(statePath, state);

        for (var i = 0; i < state.Done.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (state.Done[i])
            {
                continue;
            }

            var start = (long)i * state.ChunkSize;
            var end = Math.Min(total - 1, start + state.ChunkSize - 1);
            var rangeSupported = await DownloadRangeAsync(url, part, start, end, addBytes, ct, limiter);
            if (!rangeSupported)
            {
                // 服务器忽略 Range：整文件重下；重下期间不再重复计数。
                await DownloadWholeAsync(url, part, _ => { }, ct, limiter);
                Array.Fill(state.Done, true);
                SaveState(statePath, state);
                return;
            }

            state.Done[i] = true;
            SaveState(statePath, state);
        }
    }

    private async Task<bool> DownloadRangeAsync(
        string url,
        string part,
        long start,
        long end,
        Action<long> addBytes,
        CancellationToken ct,
        BandwidthLimiter? limiter)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Range = new RangeHeaderValue(start, end);
        // 分片级超时：1MB 分片 90 秒无进展即放弃该地址，交给 DownloadFileAsync 换下一个镜像继续续传。
        using var rangeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        rangeCts.CancelAfter(TimeSpan.FromSeconds(90));
        var rangeToken = rangeCts.Token;
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, rangeToken);

            if (response.StatusCode == HttpStatusCode.PartialContent)
            {
                await using var fs = new FileStream(part, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                fs.Seek(start, SeekOrigin.Begin);
                await using var stream = await response.Content.ReadAsStreamAsync(rangeToken);
                var buffer = new byte[ChunkBufferSize(limiter, 64 * 1024)];
                int read;
                while ((read = await stream.ReadAsync(buffer, rangeToken)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, read), rangeToken);
                    addBytes(read);
                    if (limiter is not null)
                    {
                        await limiter.WaitAsync(read, rangeToken);
                    }
                }

                return true;
            }

            if (response.StatusCode == HttpStatusCode.OK)
            {
                return false;
            }

            response.EnsureSuccessStatusCode();
            return false;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("分片下载超时（90 秒无进展）");
        }
    }

    private async Task DownloadWholeAsync(string url, string part, Action<long> addBytes, CancellationToken ct, BandwidthLimiter? limiter)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        await using var fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[ChunkBufferSize(limiter, 128 * 1024)];
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            await fs.WriteAsync(buffer.AsMemory(0, read), ct);
            addBytes(read);
            if (limiter is not null)
            {
                await limiter.WaitAsync(read, ct);
            }
        }
    }

    /// <summary>限速时缩小读块（约 1/4 秒的额度），让 sleep 更平滑、取消更及时。</summary>
    private static int ChunkBufferSize(BandwidthLimiter? limiter, int max)
    {
        if (limiter is null)
        {
            return max;
        }

        return (int)Math.Clamp(limiter.BytesPerSecond / 4, 8 * 1024, max);
    }

    private async Task<long> GetContentLengthAsync(string url, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, url);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.IsSuccessStatusCode)
            {
                return response.Content.Headers.ContentLength ?? 0;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // HEAD 失败时退回未知大小，由 GET 的响应流完成。
        }

        return 0;
    }

    private static bool IsAlreadyCompleted(DownloadTaskItem task)
    {
        var destination = task.DestinationPath;
        if (!File.Exists(destination))
        {
            return false;
        }

        var info = new FileInfo(destination);
        if (task.Size is { } expectedSize && info.Length != expectedSize)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(task.Sha1))
        {
            return true;
        }

        try
        {
            return string.Equals(ComputeSha1(destination), task.Sha1, StringComparison.OrdinalIgnoreCase);
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static void VerifySha1(string filePath, string? expectedSha1)
    {
        if (string.IsNullOrWhiteSpace(expectedSha1))
        {
            return;
        }

        var actual = ComputeSha1(filePath);
        if (!string.Equals(actual, expectedSha1, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"SHA1 不匹配：期望 {expectedSha1}，实际 {actual}");
        }
    }

    private static string ComputeSha1(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        return Convert.ToHexString(SHA1.HashData(stream)).ToLowerInvariant();
    }

    private static void ExtractIfNeeded(DownloadTaskItem task)
    {
        var target = task.ExtractTo!;
        if (Directory.Exists(target)
            && ArchiveFullyExtracted(task.DestinationPath, target, task.ExtractExclude))
        {
            return;
        }

        ExtractArchive(task.DestinationPath, target, task.ExtractExclude);
    }

    private static bool ArchiveFullyExtracted(
        string archivePath,
        string targetDirectory,
        IReadOnlyList<string> exclude)
    {
        try
        {
            using var archive = ZipFile.OpenRead(archivePath);
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name))
                {
                    continue;
                }

                if (exclude.Count > 0
                    && exclude.Any(prefix => entry.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var destination = Path.GetFullPath(Path.Combine(targetDirectory, entry.FullName));
                if (!File.Exists(destination) || new FileInfo(destination).Length != entry.Length)
                {
                    return false;
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void ExtractArchive(string archivePath, string targetDirectory, IReadOnlyList<string> exclude)
    {
        Directory.CreateDirectory(targetDirectory);
        var root = Path.GetFullPath(targetDirectory) + Path.DirectorySeparatorChar;

        using var archive = ZipFile.OpenRead(archivePath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                continue;
            }

            if (exclude.Count > 0
                && exclude.Any(prefix => entry.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var destination = Path.GetFullPath(Path.Combine(targetDirectory, entry.FullName));
            if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
        }
    }

    private static FileChunkState? TryLoadState(string statePath, string part)
    {
        try
        {
            if (!File.Exists(statePath) || !File.Exists(part))
            {
                return null;
            }

            var json = File.ReadAllText(statePath);
            var state = JsonSerializer.Deserialize<FileChunkState>(json);
            if (state is null
                || state.TotalSize <= 0
                || state.ChunkSize <= 0
                || state.Done is null
                || state.Done.Length != (state.TotalSize + state.ChunkSize - 1) / state.ChunkSize)
            {
                return null;
            }

            return state;
        }
        catch
        {
            return null;
        }
    }

    private static void SaveState(string statePath, FileChunkState state)
    {
        try
        {
            File.WriteAllText(statePath, JsonSerializer.Serialize(state));
        }
        catch (IOException)
        {
            // 状态写失败只影响续传，不影响本次下载。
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
            // 忽略清理失败。
        }
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _http.Dispose();
        }
    }

    private sealed class FileChunkState
    {
        public long TotalSize { get; set; }
        public int ChunkSize { get; set; }
        public bool[] Done { get; set; } = [];

        public FileChunkState()
        {
        }

        public FileChunkState(long totalSize, int chunkSize)
        {
            TotalSize = totalSize;
            ChunkSize = chunkSize;
            Done = new bool[(totalSize + chunkSize - 1) / chunkSize];
        }
    }
}

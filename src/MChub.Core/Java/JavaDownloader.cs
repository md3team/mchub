using System.IO.Compression;
using System.Text.Json;
using MChub.Core.Download;
using MChub.Core.Paths;

namespace MChub.Core.Java;

/// <summary>
/// 缺失 Java 时的自动补全：优先 Microsoft Build of OpenJDK（aka.ms 稳定链接），
/// 失败时退到 Eclipse Temurin 的 Adoptium API。
/// </summary>
public sealed class JavaDownloader
{
    private readonly HttpClient _http;

    public JavaDownloader(HttpClient? httpClient = null)
    {
        // 复用外部 HttpClient 时不能再改 Timeout（请求已发出会抛异常），
        // 超时交给调用方的 CancellationToken；自建时用无限超时，避免大文件被默认 100 秒截断。
        _http = httpClient ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <param name="forceDownload">
    /// 为 true 时只复用主版本完全匹配的运行时；没有精确匹配就下载该主版本（用于用户显式请求下载某个 Java 版本）。
    /// </param>
    public async Task<JavaRuntime> EnsureAsync(
        int majorVersion,
        McPaths paths,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default,
        bool forceDownload = false)
    {
        var installed = JavaLocator.FindInstalled(majorVersion, paths);
        if (installed is not null &&
            (installed.MajorVersion == majorVersion || (!forceDownload && installed.MajorVersion > majorVersion)))
        {
            return installed;
        }

        var targetDir = paths.JavaDir("microsoft", majorVersion);
        var existing = Path.Combine(targetDir, "bin", "java.exe");
        if (File.Exists(existing))
        {
            return new JavaRuntime(existing, majorVersion, "Microsoft Build of OpenJDK", true);
        }

        var (url, vendor) = await ResolveAsync(majorVersion, cancellationToken).ConfigureAwait(false);
        Directory.CreateDirectory(paths.Cache);

        var tempZip = Path.Combine(paths.Cache, $"jdk-{majorVersion}-{Guid.NewGuid():N}.zip");
        var extractRoot = Path.Combine(paths.Cache, $"jdk-extract-{Guid.NewGuid():N}");

        try
        {
            await DownloadAsync(url, tempZip, majorVersion, progress, cancellationToken).ConfigureAwait(false);

            Directory.CreateDirectory(extractRoot);
            ZipFile.ExtractToDirectory(tempZip, extractRoot, overwriteFiles: true);

            var inner = Directory.GetDirectories(extractRoot).FirstOrDefault() ?? extractRoot;
            var parent = Path.GetDirectoryName(targetDir)!;
            Directory.CreateDirectory(parent);
            if (Directory.Exists(targetDir))
            {
                Directory.Delete(targetDir, recursive: true);
            }

            Directory.Move(inner, targetDir);

            var javaExe = Path.Combine(targetDir, "bin", "java.exe");
            if (!File.Exists(javaExe))
            {
                throw new IOException($"Java 解压完成但未找到 bin\\java.exe：{targetDir}");
            }

            return new JavaRuntime(javaExe, majorVersion, vendor, true);
        }
        finally
        {
            TryDelete(tempZip);
            TryDelete(extractRoot);
        }
    }

    private async Task<(string Url, string Vendor)> ResolveAsync(int majorVersion, CancellationToken cancellationToken)
    {
        var arch = Environment.Is64BitOperatingSystem ? "x64" : "x86";
        var microsoft = $"https://aka.ms/download-jdk/microsoft-jdk-{majorVersion}-windows-{arch}.zip";

        try
        {
            using var head = new HttpRequestMessage(HttpMethod.Head, microsoft);
            using var response = await _http
                .SendAsync(head, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (response.IsSuccessStatusCode && response.Content.Headers.ContentLength > 0)
            {
                return (microsoft, $"Microsoft Build of OpenJDK {majorVersion}");
            }
        }
        catch
        {
            // 继续尝试 Adoptium。
        }

        var api = $"https://api.adoptium.net/v3/assets/latest/{majorVersion}/hotspot?architecture={arch}&image_type=jdk&os=windows&vendor=eclipse";
        var json = await _http.GetStringAsync(api, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        var first = document.RootElement.EnumerateArray().FirstOrDefault();
        if (first.ValueKind == JsonValueKind.Undefined)
        {
            throw new InvalidOperationException($"Adoptium API 未返回 Java {majorVersion} 的下载信息：{api}");
        }

        var link = first.GetProperty("binary").GetProperty("package").GetProperty("link").GetString();
        if (string.IsNullOrWhiteSpace(link))
        {
            throw new InvalidOperationException("Adoptium API 返回的下载地址为空。");
        }

        return (link, $"Eclipse Temurin JDK {majorVersion}");
    }

    private async Task DownloadAsync(
        string url,
        string destination,
        int majorVersion,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var response = await _http
            .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? 0;
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var target = File.Create(destination);

        var buffer = new byte[81920];
        long completed = 0;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            completed += read;
            var speed = completed / Math.Max(0.001, stopwatch.Elapsed.TotalSeconds);
            progress?.Report(new DownloadProgress(completed, total, 0, 1, speed, $"Java {majorVersion}"));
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
            else if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // 临时文件清理失败不影响主流程。
        }
    }
}

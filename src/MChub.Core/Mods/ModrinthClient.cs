using System.Text.Json;
using System.Text.Json.Serialization;
using MChub.Core.Download;

namespace MChub.Core.Mods;

public sealed record ModrinthHit(
    string ProjectId,
    string Slug,
    string Title,
    string Description,
    long Downloads,
    string? IconUrl,
    string? Author);

public sealed record ModrinthFile(string Url, string Filename, string? Sha1, long Size);

public sealed record ModrinthVersion(
    string Id,
    string Name,
    string VersionNumber,
    IReadOnlyList<string> GameVersions,
    IReadOnlyList<string> Loaders,
    IReadOnlyList<ModrinthFile> Files);

/// <summary>Modrinth v2 API 客户端：搜索 mod、查询适配版本、下载文件（带 SHA1 校验）。</summary>
public sealed class ModrinthClient
{
    public const string BaseUrl = "https://api.modrinth.com/v2";
    private const string UserAgent = "MChub/0.1.0 (Minecraft launcher; local test)";

    private readonly HttpClient _http;

    public ModrinthClient(HttpClient http)
    {
        _http = http;
        if (!_http.DefaultRequestHeaders.UserAgent.Any())
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        }
    }

    public async Task<IReadOnlyList<ModrinthHit>> SearchAsync(
        string query,
        string? mcVersion = null,
        string? loader = null,
        int limit = 12,
        CancellationToken cancellationToken = default)
    {
        var facets = new List<string> { "[\"project_type:mod\"]" };
        if (!string.IsNullOrWhiteSpace(mcVersion))
        {
            facets.Add($"[\"versions:{mcVersion}\"]");
        }

        if (!string.IsNullOrWhiteSpace(loader))
        {
            facets.Add($"[\"categories:{loader}\"]");
        }

        var url = $"{BaseUrl}/search?query={Uri.EscapeDataString(query)}&limit={limit}&index=relevance&facets={Uri.EscapeDataString("[" + string.Join(",", facets) + "]")}";
        var json = await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);

        var result = new List<ModrinthHit>();
        if (!document.RootElement.TryGetProperty("hits", out var hits))
        {
            return result;
        }

        foreach (var hit in hits.EnumerateArray())
        {
            result.Add(new ModrinthHit(
                GetString(hit, "project_id") ?? string.Empty,
                GetString(hit, "slug") ?? string.Empty,
                GetString(hit, "title") ?? string.Empty,
                GetString(hit, "description") ?? string.Empty,
                hit.TryGetProperty("downloads", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetInt64() : 0,
                GetString(hit, "icon_url"),
                hit.TryGetProperty("author", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null));
        }

        return result;
    }

    public async Task<IReadOnlyList<ModrinthVersion>> GetVersionsAsync(
        string projectId,
        string? mcVersion = null,
        string? loader = null,
        CancellationToken cancellationToken = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(mcVersion))
        {
            query.Add("game_versions=" + Uri.EscapeDataString($"[\"{mcVersion}\"]"));
        }

        if (!string.IsNullOrWhiteSpace(loader))
        {
            query.Add("loaders=" + Uri.EscapeDataString($"[\"{loader}\"]"));
        }

        var url = $"{BaseUrl}/project/{Uri.EscapeDataString(projectId)}/version";
        if (query.Count > 0)
        {
            url += "?" + string.Join("&", query);
        }

        var json = await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<ModrinthVersion>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            var files = new List<ModrinthFile>();
            if (item.TryGetProperty("files", out var fileArray) && fileArray.ValueKind == JsonValueKind.Array)
            {
                foreach (var file in fileArray.EnumerateArray())
                {
                    var fileUrl = GetString(file, "url");
                    var filename = GetString(file, "filename");
                    if (string.IsNullOrWhiteSpace(fileUrl) || string.IsNullOrWhiteSpace(filename))
                    {
                        continue;
                    }

                    string? sha1 = null;
                    if (file.TryGetProperty("hashes", out var hashes) && hashes.TryGetProperty("sha1", out var s))
                    {
                        sha1 = s.GetString();
                    }

                    files.Add(new ModrinthFile(
                        fileUrl,
                        filename,
                        sha1,
                        file.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Number ? size.GetInt64() : 0));
                }
            }

            result.Add(new ModrinthVersion(
                GetString(item, "id") ?? string.Empty,
                GetString(item, "name") ?? string.Empty,
                GetString(item, "version_number") ?? string.Empty,
                ReadStringArray(item, "game_versions"),
                ReadStringArray(item, "loaders"),
                files));
        }

        return result;
    }

    /// <summary>下载 mod 文件到目标路径，返回实际文件大小；SHA1 不匹配时抛异常。</summary>
    public async Task<long> DownloadAsync(
        ModrinthFile file,
        string destinationPath,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        var tempPath = destinationPath + ".part";

        using (var response = await _http.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? file.Size;
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var target = File.Create(tempPath);

            var buffer = new byte[81920];
            long done = 0;
            int read;
            var lastReport = DateTime.UtcNow;
            while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                done += read;
                if (progress is not null && (DateTime.UtcNow - lastReport).TotalMilliseconds > 150)
                {
                    lastReport = DateTime.UtcNow;
                    progress.Report(new DownloadProgress(done, total, 1, 1, 0, file.Filename));
                }
            }

            if (progress is not null)
            {
                progress.Report(new DownloadProgress(total, total, 1, 1, 0, file.Filename));
            }
        }

        if (!string.IsNullOrWhiteSpace(file.Sha1))
        {
            var actual = ComputeSha1(tempPath);
            if (!actual.Equals(file.Sha1, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(tempPath);
                throw new InvalidDataException($"SHA1 校验失败：{file.Filename}（期望 {file.Sha1}，实际 {actual}）");
            }
        }

        File.Move(tempPath, destinationPath, overwrite: true);
        return new FileInfo(destinationPath).Length;
    }

    public static string ComputeSha1(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(stream)).ToLowerInvariant();
    }

    private static string? GetString(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static IReadOnlyList<string> ReadStringArray(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return array.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString() ?? string.Empty)
            .Where(item => item.Length > 0)
            .ToList();
    }
}

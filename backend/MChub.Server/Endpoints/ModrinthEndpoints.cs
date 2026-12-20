using System.Net;
using System.Text;
using System.Text.Json;

namespace MChub.Server.Endpoints;

/// <summary>Modrinth 代理：搜索与项目版本（避免浏览器 CORS，字段归一成契约形状）。</summary>
public static class ModrinthEndpoints
{
    private const string UpstreamError = "Modrinth 服务暂时不可用，请稍后再试。";
    private const string NotFoundMessage = "未找到该项目。";

    private static readonly HashSet<string> AllowedProjectTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "mod", "shader", "datapack", "modpack", "resourcepack",
    };

    private static readonly Dictionary<string, string> SortIndex = new(StringComparer.OrdinalIgnoreCase)
    {
        ["relevance"] = "relevance",
        ["downloads"] = "downloads",
        ["newest"] = "newest",
    };

    public static void MapModrinthEndpoints(this WebApplication app)
    {
        // GET /api/modrinth/search
        app.MapGet("/api/modrinth/search", async (
            string? query,
            string? projectType,
            string? gameVersion,
            string? loader,
            int? limit,
            int? offset,
            string? sort,
            IHttpClientFactory httpClientFactory,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var projectTypeValue = string.IsNullOrWhiteSpace(projectType) ? null : projectType.Trim().ToLowerInvariant();
            if (projectTypeValue is not null && !AllowedProjectTypes.Contains(projectTypeValue))
            {
                return Results.BadRequest(new { message = "projectType 可选 mod、shader、datapack、modpack、resourcepack。" });
            }

            var sortValue = string.IsNullOrWhiteSpace(sort) ? "relevance" : sort.Trim().ToLowerInvariant();
            if (!SortIndex.TryGetValue(sortValue, out var index))
            {
                return Results.BadRequest(new { message = "sort 可选 relevance、downloads、newest。" });
            }

            var take = Math.Clamp(limit ?? 20, 1, 100);
            var skip = Math.Max(offset ?? 0, 0);

            var facets = new List<string>();
            if (projectTypeValue is not null)
            {
                facets.Add($"[\"project_type:{projectTypeValue}\"]");
            }

            if (!string.IsNullOrWhiteSpace(gameVersion))
            {
                facets.Add($"[\"versions:{EscapeFacetValue(gameVersion)}\"]");
            }

            if (!string.IsNullOrWhiteSpace(loader))
            {
                facets.Add($"[\"categories:{EscapeFacetValue(loader)}\"]");
            }

            var url = new StringBuilder("search?");
            url.Append("query=").Append(Uri.EscapeDataString((query ?? string.Empty).Trim()));
            url.Append("&limit=").Append(take);
            url.Append("&offset=").Append(skip);
            url.Append("&index=").Append(Uri.EscapeDataString(index));
            if (facets.Count > 0)
            {
                url.Append("&facets=").Append(Uri.EscapeDataString("[" + string.Join(",", facets) + "]"));
            }

            var (document, error) = await SendAsync(httpClientFactory, url.ToString(), loggerFactory, cancellationToken);
            if (error is not null)
            {
                return error;
            }

            using (document)
            {
                try
                {
                    var root = document!.RootElement;
                    var hits = new List<object>();
                    if (root.TryGetProperty("hits", out var hitsElement) && hitsElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var hit in hitsElement.EnumerateArray())
                        {
                            if (hit.ValueKind != JsonValueKind.Object)
                            {
                                continue;
                            }

                            hits.Add(new
                            {
                                projectId = GetString(hit, "project_id"),
                                slug = GetString(hit, "slug"),
                                title = GetString(hit, "title"),
                                description = GetString(hit, "description"),
                                iconUrl = GetString(hit, "icon_url"),
                                downloads = GetLong(hit, "downloads"),
                                author = GetString(hit, "author"),
                                categories = GetStringList(hit, "categories"),
                                // Modrinth 的 project_type:datapack facet 会同时命中"带 datapack 版本"的 mod
                                //（如 Terralith，上游返回 project_type=mod）。既然按某个类型过滤，就回显请求的类型，
                                // 否则前端按项目类型分派安装目录（mods/datapacks/...）时会落错。
                                projectType = projectTypeValue ?? GetString(hit, "project_type"),
                            });
                        }
                    }

                    return Results.Ok(new
                    {
                        hits,
                        totalHits = GetLong(root, "total_hits"),
                        // 上游 /search 的 offset 字段不回声请求值（实测传 offset=1 仍返回 0），按请求参数回显更可靠。
                        offset = skip,
                        limit = take,
                    });
                }
                catch (Exception ex) when (ex is InvalidOperationException or JsonException)
                {
                    return Results.Json(new { message = UpstreamError }, statusCode: StatusCodes.Status502BadGateway);
                }
            }
        });

        // GET /api/modrinth/project/{idOrSlug}/versions
        app.MapGet("/api/modrinth/project/{idOrSlug}/versions", async (
            string idOrSlug,
            string? gameVersion,
            string? loader,
            IHttpClientFactory httpClientFactory,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var slug = (idOrSlug ?? string.Empty).Trim();
            if (slug.Length == 0)
            {
                return Results.NotFound(new { message = NotFoundMessage });
            }

            var (document, error) = await SendAsync(
                httpClientFactory,
                $"project/{Uri.EscapeDataString(slug)}/version",
                loggerFactory,
                cancellationToken);
            if (error is not null)
            {
                return error;
            }

            using (document)
            {
                try
                {
                    var root = document!.RootElement;
                    if (root.ValueKind != JsonValueKind.Array)
                    {
                        return Results.Json(new { message = UpstreamError }, statusCode: StatusCodes.Status502BadGateway);
                    }

                    var gameFilter = string.IsNullOrWhiteSpace(gameVersion) ? null : gameVersion.Trim();
                    var loaderFilter = string.IsNullOrWhiteSpace(loader) ? null : loader.Trim();
                    var result = new List<object>();
                    foreach (var version in root.EnumerateArray())
                    {
                        if (version.ValueKind != JsonValueKind.Object)
                        {
                            continue;
                        }

                        var gameVersions = GetStringList(version, "game_versions");
                        var loaders = GetStringList(version, "loaders");
                        if (gameFilter is not null && !gameVersions.Contains(gameFilter, StringComparer.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        if (loaderFilter is not null && !loaders.Contains(loaderFilter, StringComparer.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var files = new List<object>();
                        if (version.TryGetProperty("files", out var filesElement) && filesElement.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var file in filesElement.EnumerateArray())
                            {
                                if (file.ValueKind != JsonValueKind.Object)
                                {
                                    continue;
                                }

                                var sha1 = string.Empty;
                                if (file.TryGetProperty("hashes", out var hashes) && hashes.ValueKind == JsonValueKind.Object)
                                {
                                    sha1 = GetString(hashes, "sha1", string.Empty);
                                }

                                files.Add(new
                                {
                                    filename = GetString(file, "filename"),
                                    url = GetString(file, "url"),
                                    sha1,
                                    size = GetLong(file, "size"),
                                    primary = file.TryGetProperty("primary", out var primary) && primary.ValueKind == JsonValueKind.True,
                                });
                            }
                        }

                        result.Add(new
                        {
                            id = GetString(version, "id"),
                            name = GetString(version, "name"),
                            versionNumber = GetString(version, "version_number"),
                            gameVersions,
                            loaders,
                            files,
                        });
                    }

                    return Results.Ok(result);
                }
                catch (Exception ex) when (ex is InvalidOperationException or JsonException)
                {
                    return Results.Json(new { message = UpstreamError }, statusCode: StatusCodes.Status502BadGateway);
                }
            }
        });
    }

    private static async Task<(JsonDocument? Document, IResult? Error)> SendAsync(
        IHttpClientFactory httpClientFactory,
        string relativeUrl,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("Modrinth");
        try
        {
            var client = httpClientFactory.CreateClient("modrinth");
            using var response = await client.GetAsync(relativeUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
            {
                return (null, Results.NotFound(new { message = NotFoundMessage }));
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Modrinth 上游返回 {StatusCode}：{Url}", (int)response.StatusCode, relativeUrl);
                return (null, Results.Json(new { message = UpstreamError }, statusCode: StatusCodes.Status502BadGateway));
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return (document, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Modrinth 请求失败：{Url}", relativeUrl);
            return (null, Results.Json(new { message = UpstreamError }, statusCode: StatusCodes.Status502BadGateway));
        }
    }

    private static string EscapeFacetValue(string value) => value.Trim().Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string GetString(JsonElement element, string name, string fallback = "")
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? fallback
            : fallback;

    private static long GetLong(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? number
            : 0;

    private static List<string> GetStringList(JsonElement element, string name)
    {
        var list = new List<string>();
        if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { } text)
                {
                    list.Add(text);
                }
            }
        }

        return list;
    }
}

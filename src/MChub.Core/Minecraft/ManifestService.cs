using System.Text.Json;
using MChub.Core.Models;

namespace MChub.Core.Minecraft;

/// <summary>版本清单获取：官方源优先，镜像源兜底；两源都失败时抛聚合异常保留错误链。</summary>
public sealed class ManifestService
{
    public const string OfficialUrl = "https://launchermeta.mojang.com/mc/game/version_manifest.json";
    public const string MirrorUrl = "https://bmclapi2.bangbang93.com/mc/game/version_manifest.json";

    private readonly HttpClient _http;

    public ManifestService(HttpClient? httpClient = null)
    {
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
    }

    public async Task<(VersionManifest Manifest, string Source)> GetManifestAsync(
        bool mirrorFallback = true,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return (await GetOneAsync(OfficialUrl, cancellationToken).ConfigureAwait(false), "官方源（Mojang）");
        }
        catch (Exception officialError)
        {
            if (!mirrorFallback)
            {
                throw new AggregateException("官方源不可用，且未启用镜像兜底。", officialError);
            }

            try
            {
                return (await GetOneAsync(MirrorUrl, cancellationToken).ConfigureAwait(false), "镜像源（BMCLAPI）");
            }
            catch (Exception mirrorError)
            {
                throw new AggregateException("官方源与镜像源均不可用", officialError, mirrorError);
            }
        }
    }

    public async Task<VersionJson> GetVersionJsonAsync(string url, CancellationToken cancellationToken = default)
    {
        var text = await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<VersionJson>(text)
            ?? throw new InvalidDataException("版本 JSON 为空：" + url);
    }

    private async Task<VersionManifest> GetOneAsync(string url, CancellationToken cancellationToken)
    {
        var text = await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<VersionManifest>(text)
            ?? throw new InvalidDataException("版本清单为空：" + url);
    }
}

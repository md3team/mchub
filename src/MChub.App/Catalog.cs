using System.Drawing;
using System.Net.Http;
using System.Text.Json;

namespace MChub.App;

public sealed class CatalogVersion
{
    public string Id = "";
    public string Type = "";
}

/// <summary>Minecraft 原版版本清单（本地缓存 + Mojang / BMCLAPI 镜像）。用于模组商店「目标版本」的未安装版本选择。</summary>
public static class Catalog
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(13) };
    private static List<CatalogVersion> _all = new();
    private static bool _loading;
    private static readonly object Gate = new();

    public static List<CatalogVersion> All { get { lock (Gate) return _all; } }
    public static bool Loaded { get { lock (Gate) return _all.Count > 0; } }
    public static bool Loading { get { lock (Gate) return _loading; } }
    public static event Action? Changed;

    public static async Task LoadAsync(bool force = false)
    {
        lock (Gate)
        {
            if (_loading) return;
            if (!force && _all.Count > 0) return;
            _loading = true;
        }
        Changed?.Invoke();
        var urls = new[]
        {
            "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json",
            "https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json",
        };
        foreach (var url in urls)
        {
            try
            {
                var json = await Http.GetStringAsync(url).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("versions", out var vers) || vers.ValueKind != JsonValueKind.Array) continue;
                var list = new List<CatalogVersion>();
                foreach (var v in vers.EnumerateArray())
                {
                    var id = v.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String ? idEl.GetString() ?? "" : "";
                    var type = v.TryGetProperty("type", out var tEl) && tEl.ValueKind == JsonValueKind.String ? tEl.GetString() ?? "" : "";
                    if (id.Length == 0) continue;
                    list.Add(new CatalogVersion { Id = id, Type = type });
                }
                if (list.Count > 0)
                {
                    lock (Gate) { _all = list; _loading = false; }
                    Changed?.Invoke();
                    return;
                }
            }
            catch { }
        }
        lock (Gate) _loading = false;
        Changed?.Invoke();
    }
}

/// <summary>Modrinth 图标等远程图片的异步缓存（不阻塞 UI 线程）。</summary>
public static class WebImages
{
    private static readonly Dictionary<string, Image?> Cache = new();
    private static readonly HashSet<string> Loading = new();
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(12) };
    public static event Action? Changed;

    public static Image? Get(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        lock (Cache) { if (Cache.TryGetValue(url, out var im)) return im; }
        lock (Loading)
        {
            if (Loading.Contains(url)) return null;
            Loading.Add(url);
        }
        _ = Task.Run(() =>
        {
            try
            {
                var dir = Path.Combine(App.NativeDir, "icon-cache");
                Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, AvatarPainter.Hash(url).ToString("x8") + ".img");
                byte[] data;
                if (File.Exists(file)) data = File.ReadAllBytes(file);
                else
                {
                    data = Http.GetByteArrayAsync(url).GetAwaiter().GetResult();
                    try { File.WriteAllBytes(file, data); } catch { }
                }
                using var ms = new MemoryStream(data);
                using var tmp = Image.FromStream(ms);
                var im = new Bitmap(tmp);
                lock (Cache) Cache[url] = im;
            }
            catch
            {
                lock (Cache) Cache[url] = null;
            }
            finally
            {
                lock (Loading) Loading.Remove(url);
            }
            Changed?.Invoke();
        });
        return null;
    }
}

namespace MChub.Core.Download;

/// <summary>下载地址镜像规则（BMCLAPI 为主镜像）。</summary>
public static class MirrorUrls
{
    public const string Bmclapi = "https://bmclapi2.bangbang93.com";

    /// <summary>把 Mojang 官方地址映射到 BMCLAPI 镜像；无法映射时返回 null。</summary>
    public static string? ToMirror(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var rest = uri.PathAndQuery.TrimStart('/');
        return uri.Host switch
        {
            "launchermeta.mojang.com" or "piston-meta.mojang.com" or "piston-data.mojang.com"
                => $"{Bmclapi}/{rest}",
            "resources.download.minecraft.net" => $"{Bmclapi}/assets/{rest}",
            "libraries.minecraft.net" => $"{Bmclapi}/maven/{rest}",
            _ => null,
        };
    }

    public static IReadOnlyList<string> MirrorsFor(string url)
    {
        var mirror = ToMirror(url);
        return mirror is null ? [] : [mirror];
    }
}

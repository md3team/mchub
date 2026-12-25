using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Security.Cryptography;
using System.Text;
using MChub.Desktop;

namespace MChub.App;

/// <summary>头像绘制：MChub 平台头像（图片/首字母）与离线 MC 账号像素头像（默认按用户名稳定随机 + 自定义上传）。</summary>
public static class AvatarPainter
{
    private static readonly Dictionary<string, Image?> UrlCache = new();

    /// <summary>稳定哈希（FNV-1a 32 位）。</summary>
    public static uint Hash(string s)
    {
        unchecked
        {
            uint h = 2166136261u;
            foreach (var ch in s ?? "") { h ^= ch; h *= 16777619u; }
            return h;
        }
    }

    /// <summary>默认离线像素头像：按离线用户名稳定生成（同一用户名永远同一张脸）。</summary>
    public static void DrawOfflineFace(Graphics g, RectangleF rect, string? username)
    {
        var name = string.IsNullOrWhiteSpace(username) ? "Player" : username.Trim();
        var h = Hash(name.ToLowerInvariant());
        var skin = (uint)((h >> 3) & 31) switch
        {
            0 => "#c99a6b", 1 => "#e8b98f", 2 => "#b07a52", 3 => "#f1c9a5", 4 => "#9a6b45",
            5 => "#d8a37e", 6 => "#edc6a9", 7 => "#a97c58", 8 => "#d9b08c", 9 => "#c08a5e",
            _ => "#c99a6b",
        };
        var hair = (uint)(h & 7) switch
        {
            0 => "#3b2a1c", 1 => "#5b3a1f", 2 => "#8a5a2b", 3 => "#2c2c34", 4 => "#b98a3d",
            5 => "#a33b2b", 6 => "#4a5a2e", 7 => "#d8c27a", _ => "#3b2a1c",
        };
        var eye = "#3d4a9c";
        var mouth = "#8a5a4c";

        var rows = new[]
        {
            (uint)(h >> 8) & 3, (uint)(h >> 10) & 3, (uint)(h >> 12) & 3, (uint)(h >> 14) & 3,
            (uint)(h >> 16) & 3, (uint)(h >> 18) & 3, (uint)(h >> 20) & 7, (uint)(h >> 23) & 1,
        };

        float cw = rect.Width / 8f, ch = rect.Height / 8f;
        using var sb = new SolidBrush(ColorTranslator.FromHtml(skin));
        using var hb = new SolidBrush(ColorTranslator.FromHtml(hair));
        using var eb = new SolidBrush(ColorTranslator.FromHtml(eye));
        using var mb = new SolidBrush(ColorTranslator.FromHtml(mouth));
        g.FillRectangle(sb, rect);

        // 头发：前 2 行 + 顶部两侧（按用户名变化刘海形状）
        g.FillRectangle(hb, rect.X, rect.Y, rect.Width, ch * 2);
        var fringeLeft = 1 + (int)((h >> 26) & 1);
        var fringeRight = 1 + (int)((h >> 27) & 1);
        g.FillRectangle(hb, rect.X, rect.Y + ch * 2, cw * fringeLeft, ch);
        g.FillRectangle(hb, rect.X + rect.Width - cw * fringeRight, rect.Y + ch * 2, cw * fringeRight, ch);

        // 眼睛：3/4 行
        g.FillRectangle(eb, rect.X + cw * 1, rect.Y + ch * 3, cw, ch);
        g.FillRectangle(eb, rect.X + cw * 5, rect.Y + ch * 3, cw * 2, ch);
        // 鼻子/嘴
        g.FillRectangle(mb, rect.X + cw * 3, rect.Y + ch * 5, cw * 2, ch);
        if ((h & 1) == 0) g.FillRectangle(mb, rect.X + cw * 2, rect.Y + ch * 6, cw * 4, ch * 0.6f);
        else { g.FillRectangle(mb, rect.X + cw * 2, rect.Y + ch * 6, cw, ch * 0.6f); g.FillRectangle(mb, rect.X + cw * 5, rect.Y + ch * 6, cw, ch * 0.6f); }
    }

    /// <summary>离线头像：优先本机上传图片 → 服务器缓存的图片 → 随机默认像素脸。</summary>
    public static void DrawOffline(Graphics g, RectangleF rect, string? username)
    {
        var name = string.IsNullOrWhiteSpace(username) ? "" : username.Trim();
        if (name.Length > 0)
        {
            var file = App.OfflineAvatarPath(name);
            if (file is not null)
            {
                try
                {
                    using var img = Image.FromFile(file);
                    DrawImageCover(g, img, rect);
                    return;
                }
                catch { }
            }
        }
        DrawOfflineFace(g, rect, name);
    }

    public static void DrawImageCover(Graphics g, Image img, RectangleF rect)
    {
        var scale = Math.Max(rect.Width / img.Width, rect.Height / img.Height);
        var w = img.Width * scale;
        var h = img.Height * scale;
        var old = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(img, rect.X + (rect.Width - w) / 2f, rect.Y + (rect.Height - h) / 2f, w, h);
        g.InterpolationMode = old;
    }

    /// <summary>平台账号头像：有 avatarUrl 用图片（带本地缓存），否则用首字母 + 渐变。</summary>
    public static void DrawPlatform(Graphics g, RectangleF rect, AuthUser? user, int radius = 10)
    {
        if (user is not null && !string.IsNullOrEmpty(user.AvatarUrl))
        {
            var img = LoadRemote(user.AvatarUrl);
            if (img is not null)
            {
                using var path = Ui.Round(rect, radius);
                var state = g.Save();
                g.SetClip(path);
                DrawImageCover(g, img, rect);
                g.Restore(state);
                return;
            }
        }
        var name = user?.Username ?? "?";
        var hue = Hash(name.ToLowerInvariant()) % 360;
        Color a = Hsv(hue, 0.55, 0.90), b = Hsv((hue + 40) % 360, 0.60, 0.72);
        Ui.FillRoundGrad(g, rect, a, b, radius, 35);
        var ch = name.Length > 0 ? name.Substring(0, 1).ToUpperInvariant() : "?";
        using var f = Ui.F(rect.Height * 0.42f, true);
        using var br = new SolidBrush(Color.White);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(ch, f, br, rect, sf);
    }

    public static Image? LoadRemote(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var full = url.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? url : ServerConfig.OfficialOrigin + url;
        lock (UrlCache) { if (UrlCache.TryGetValue(full, out var cached)) return cached; }
        try
        {
            var dir = Path.Combine(App.NativeDir, "avatar-cache");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, Hash(full).ToString("x8") + ".img");
            if (File.Exists(file))
            {
                try
                {
                    var bytes = File.ReadAllBytes(file);
                    using var ms = new MemoryStream(bytes);
                    var img = Image.FromStream(ms);
                    lock (UrlCache) UrlCache[full] = img;
                    return img;
                }
                catch { }
            }
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var data = http.GetByteArrayAsync(full).GetAwaiter().GetResult();
            File.WriteAllBytes(file, data);
            using var ms2 = new MemoryStream(data);
            var img2 = Image.FromStream(ms2);
            lock (UrlCache) UrlCache[full] = img2;
            return img2;
        }
        catch
        {
            lock (UrlCache) UrlCache[full] = null;
            return null;
        }
    }

    public static void InvalidateRemoteCache() { lock (UrlCache) UrlCache.Clear(); }

    private static Color Hsv(double h, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        var m = v - c;
        double r = 0, g = 0, b = 0;
        if (h < 60) { r = c; g = x; }
        else if (h < 120) { r = x; g = c; }
        else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; }
        else if (h < 300) { r = x; b = c; }
        else { r = c; b = x; }
        return Color.FromArgb((int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
    }
}

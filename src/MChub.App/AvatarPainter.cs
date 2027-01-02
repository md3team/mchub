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

    /// <summary>默认离线像素头像：史蒂夫（Steve）固定 8×8 像素脸（v9.3.0 A06；不再按用户名随机）。</summary>
    public static void DrawOfflineFace(Graphics g, RectangleF rect, string? username)
    {
        var hair = "#3b2416";
        var hairDark = "#2a1a10";
        var skin = "#b6865f";
        var skinLight = "#c79a76";
        var eyeWhite = "#f2f2f2";
        var iris = "#4a3d8f";
        var nose = "#8a5c3d";
        var mouth = "#6b4630";

        float cw = rect.Width / 8f, ch = rect.Height / 8f;
        using var sb = new SolidBrush(ColorTranslator.FromHtml(skin));
        g.FillRectangle(sb, rect);
        void Px(int x, int y, string c)
        {
            using var b = new SolidBrush(ColorTranslator.FromHtml(c));
            g.FillRectangle(b, rect.X + cw * x, rect.Y + ch * y, cw + 0.5f, ch + 0.5f);
        }

        // 头发：顶部两行 + 两侧鬓角
        for (var x = 0; x < 8; x++) { Px(x, 0, hair); Px(x, 1, hair); }
        Px(0, 2, hair); Px(1, 2, hair); Px(6, 2, hair); Px(7, 2, hair);
        Px(0, 3, hairDark); Px(7, 3, hairDark);
        Px(0, 4, hairDark); Px(7, 4, hairDark);
        Px(2, 2, skinLight); Px(5, 2, skinLight);
        // 眼睛：白 + 蓝紫瞳
        Px(1, 3, eyeWhite); Px(2, 3, iris); Px(5, 3, eyeWhite); Px(6, 3, iris);
        // 鼻子
        Px(3, 4, nose); Px(4, 4, nose);
        // 胡须 / 嘴
        Px(2, 5, mouth); Px(3, 5, mouth); Px(4, 5, mouth); Px(5, 5, mouth);
        Px(2, 6, hairDark); Px(5, 6, hairDark);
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

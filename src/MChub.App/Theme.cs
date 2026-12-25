using System.Drawing.Drawing2D;

namespace MChub.App;

public sealed record ThemeInfo(string Id, string NameKey, string A, string B, bool Free);

public sealed class Palette
{
    public string Id = "bluewhite";
    public Color Accent, Accent2, AccentSoft, Bg, Bg2, Sidebar, Card, CardAlt, Border, Text, Muted, Faint, Danger, Success;
    public Color TitleBar;
}

public static class ThemeManager
{
    public const string DefaultTheme = "bluewhite";

    public static readonly ThemeInfo[] Themes =
    {
        new("bluewhite", "theme.bluewhite", "#2563eb", "#60a5fa", true),
        new("cyan", "theme.cyan", "#0891b2", "#22d3ee", true),
        new("cyan-purple", "theme.cyanPurple", "#0891b2", "#8b5cf6", true),
        new("blue-purple", "theme.bluePurple", "#3b82f6", "#8b5cf6", true),
        new("yellow-red", "theme.yellowRed", "#ca8a04", "#f43f5e", false),
        new("yellow-blue", "theme.yellowBlue", "#ca8a04", "#2563eb", false),
        new("cyan-red", "theme.cyanRed", "#0891b2", "#e11d48", false),
        new("pink-red", "theme.pinkRed", "#db2777", "#e11d48", false),
        new("pink-blue", "theme.pinkBlue", "#db2777", "#2563eb", false),
        new("pink-orange", "theme.pinkOrange", "#db2777", "#ea580c", false),
        new("pink-purple", "theme.pinkPurple", "#7c3aed", "#db2777", false),
        new("pink-white", "theme.pinkWhite", "#db2777", "#f472b6", false),
    };

    public static readonly (string Id, string NameKey)[] Backgrounds =
    {
        ("default", "bg.default"), ("aurora", "bg.aurora"), ("nebula", "bg.nebula"),
        ("sunset", "bg.sunset"), ("forest", "bg.forest"), ("ocean", "bg.ocean"),
    };

    public static Palette Pal { get; private set; } = Build("bluewhite");
    public static event Action? Changed;

    public static ThemeInfo? Find(string? id) => Themes.FirstOrDefault(t => t.Id == id);
    public static bool IsFree(string? id) => Find(id)?.Free == true;

    public static void Set(string? id, string? backgroundId, bool support)
    {
        if (!IsFree(id) && !support) id = DefaultTheme;
        if (Find(id) is null) id = DefaultTheme;
        Pal = Build(id!, backgroundId);
        Changed?.Invoke();
    }

    private static Palette Build(string id, string? bg = null)
    {
        var t = Find(id) ?? Themes[0];
        var a = ColorTranslator.FromHtml(t.A);
        var b = ColorTranslator.FromHtml(t.B);
        var p = new Palette
        {
            Id = id,
            Accent = a,
            Accent2 = b,
            AccentSoft = Mix(Color.White, a, 0.12f),
            Bg = ColorTranslator.FromHtml("#f2f6fd"),
            Bg2 = Mix(ColorTranslator.FromHtml("#e9f1ff"), b, 0.10f),
            Sidebar = Color.FromArgb(245, 255, 255, 255),
            Card = Color.White,
            CardAlt = ColorTranslator.FromHtml("#f5f8fe"),
            Border = ColorTranslator.FromHtml("#e2e8f3"),
            Text = ColorTranslator.FromHtml("#172033"),
            Muted = ColorTranslator.FromHtml("#64708a"),
            Faint = ColorTranslator.FromHtml("#94a0b8"),
            Danger = ColorTranslator.FromHtml("#e11d48"),
            Success = ColorTranslator.FromHtml("#16a34a"),
            TitleBar = ColorTranslator.FromHtml("#ffffff"),
        };
        return p;
    }

    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    public static Color Alpha(Color c, int alpha) => Color.FromArgb(Math.Clamp(alpha, 0, 255), c.R, c.G, c.B);

    /// <summary>背景预设：返回页面渐变的两端颜色。</summary>
    public static (Color From, Color To) BackgroundColors(string? bgId, Palette p)
    {
        switch (bgId)
        {
            case "aurora": return (ColorTranslator.FromHtml("#e6fff5"), ColorTranslator.FromHtml("#dbeafe"));
            case "nebula": return (ColorTranslator.FromHtml("#efe7ff"), ColorTranslator.FromHtml("#fde7f3"));
            case "sunset": return (ColorTranslator.FromHtml("#fff1e6"), ColorTranslator.FromHtml("#ffe4ec"));
            case "forest": return (ColorTranslator.FromHtml("#e9f9ec"), ColorTranslator.FromHtml("#e4f3f8"));
            case "ocean": return (ColorTranslator.FromHtml("#e0f4ff"), ColorTranslator.FromHtml("#e8f0ff"));
            default: return (ColorTranslator.FromHtml("#eef4ff"), ColorTranslator.FromHtml("#f8fbff"));
        }
    }
}

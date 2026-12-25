using System.Reflection;
using System.Text.Json;

namespace MChub.App;

/// <summary>原生版国际化：词典来自网页版的 js/lang 提取（866 键 × 5 语言）。</summary>
public static class I18n
{
    public static readonly string[] Codes = { "zh-CN", "en-GB", "en-US", "ru", "fr" };

    private static readonly Dictionary<string, Dictionary<string, string>> Cache = new();
    private static Dictionary<string, string> _cur = new();
    private static Dictionary<string, string> _fallback = new();

    public static string Lang { get; private set; } = "zh-CN";
    public static event Action? Changed;

    public static bool IsValid(string? code) => !string.IsNullOrEmpty(code) && Array.IndexOf(Codes, code) >= 0;

    public static void Load(string? code)
    {
        Lang = IsValid(code) ? code! : "zh-CN";
        _cur = Dict(Lang);
        _fallback = Dict("zh-CN");
        Changed?.Invoke();
    }

    private static Dictionary<string, string> Dict(string code)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(code, out var d)) return d;
            try
            {
                using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("lang." + code + ".json");
                if (s is not null)
                {
                    d = JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? new();
                    Cache[code] = d;
                    return d;
                }
            }
            catch
            {
                // ignore: fall through
            }

            d = new Dictionary<string, string>();
            Cache[code] = d;
            return d;
        }
    }

    public static string T(string key)
    {
        if (string.IsNullOrEmpty(key)) return "";
        if (_cur.TryGetValue(key, out var s) && !string.IsNullOrEmpty(s)) return s;
        if (_fallback.TryGetValue(key, out s) && !string.IsNullOrEmpty(s)) return s;
        return key;
    }

    /// <summary>t(key, {k: v, ...})：把 {k} 替换为 v。</summary>
    public static string T(string key, params (string k, string v)[] args)
    {
        var s = T(key);
        foreach (var (k, v) in args) s = s.Replace("{" + k + "}", v ?? "");
        return s;
    }

    public static string Fmt(string template, params (string k, string v)[] args)
    {
        var s = template ?? "";
        foreach (var (k, v) in args) s = s.Replace("{" + k + "}", v ?? "");
        return s;
    }
}

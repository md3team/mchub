using System.Text.Json;

namespace MChub.App;

/// <summary>启动页小组件（原生版）：位置/大小/层级持久化到 %LOCALAPPDATA%\MChubDesktop\widgets.json。</summary>
public sealed class WidgetItem
{
    public string Type { get; set; } = ""; // clock | date | news | favorites | modpack
    public int X { get; set; } = 24;
    public int Y { get; set; } = 24;
    public int W { get; set; } = 280;
    public int H { get; set; } = 140;
    public int Z { get; set; } = 1;
}

public static class WidgetStore
{
    public const int MinW = 180;
    public const int MinH = 110;
    public const int MaxW = 900;
    public const int MaxH = 720;

    public static readonly (string Type, string Icon, string NameKey, string DescKey)[] Defs =
    {
        ("clock", "clock", "widget.clock", "widget.clockDesc"),
        ("date", "calendar", "widget.date", "widget.dateDesc"),
        ("news", "globe", "widget.news", "widget.newsDesc"),
        ("favorites", "star", "widget.favorites", "widget.favoritesDesc"),
        ("modpack", "folder", "widget.modpack", "widget.modpackDesc"),
    };

    public static readonly WidgetItem[] Defaults =
    {
        new() { Type = "clock", X = 24, Y = 24, W = 280, H = 140, Z = 1 },
        new() { Type = "date", X = 324, Y = 24, W = 280, H = 140, Z = 2 },
    };

    private static readonly object Gate = new();
    private static List<WidgetItem>? _items;
    private static int _z;

    public static event Action? Changed;

    private static string FilePath => Path.Combine(App.NativeDir, "widgets.json");

    public static List<WidgetItem> Items
    {
        get
        {
            if (_items is null) Load();
            return _items!;
        }
    }

    public static bool Has(string type) => Items.Any(i => i.Type == type);

    public static WidgetItem? Find(string type) => Items.FirstOrDefault(i => i.Type == type);

    public static string NameOf(string type) => Defs.FirstOrDefault(d => d.Type == type).NameKey is { Length: > 0 } k ? I18n.T(k) : I18n.T("widget.unknown");

    public static string IconOf(string type) => Defs.FirstOrDefault(d => d.Type == type).Icon is { Length: > 0 } g ? g : "info";

    public static WidgetItem Add(string type)
    {
        lock (Gate)
        {
            Load();
            if (_items!.Any(i => i.Type == type)) return _items!.First(i => i.Type == type);
            var count = _items!.Count;
            var item = new WidgetItem
            {
                Type = type,
                X = 24 + (count % 3) * 300,
                Y = 24 + (count / 3) * 170,
                W = 280, H = 140,
                Z = ++_z,
            };
            _items.Add(item);
            Save();
            return item;
        }
    }

    public static void Remove(string type)
    {
        lock (Gate)
        {
            Load();
            _items!.RemoveAll(i => i.Type == type);
            Save();
        }
    }

    public static void Reset()
    {
        lock (Gate)
        {
            Load();
            _items = Clone(Defaults);
            _z = _items.Count == 0 ? 0 : _items.Max(i => i.Z);
            Save();
        }
    }

    public static void BringToFront(WidgetItem item)
    {
        lock (Gate)
        {
            item.Z = ++_z;
            Save();
        }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(App.NativeDir);
            var json = JsonSerializer.Serialize(new { z = _z, items = _items }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(FilePath, json);
        }
        catch { /* 持久化失败不影响使用 */ }
    }

    public static void RaiseChanged() => Changed?.Invoke();

    private static void Load()
    {
        if (_items is not null) return;
        try
        {
            if (File.Exists(FilePath))
            {
                var doc = JsonDocument.Parse(File.ReadAllText(FilePath));
                var arr = doc.RootElement.Arr("items");
                var list = new List<WidgetItem>();
                foreach (var e in arr)
                {
                    var t = e.Str("Type", e.Str("type", ""));
                    if (t.Length == 0 || !Defs.Any(d => d.Type == t) || list.Any(i => i.Type == t)) continue;
                    list.Add(new WidgetItem
                    {
                        Type = t,
                        X = e.Int("X", 24), Y = e.Int("Y", 24), W = e.Int("W", 280), H = e.Int("H", 140), Z = e.Int("Z", 1),
                    });
                }
                _items = list;
                _z = _items.Count == 0 ? 0 : _items.Max(i => i.Z);
                return;
            }
        }
        catch { /* 损坏的文件回退默认布局 */ }
        _items = Clone(Defaults);
        _z = _items.Count;
    }

    private static List<WidgetItem> Clone(IEnumerable<WidgetItem> src) => src.Select(i => new WidgetItem { Type = i.Type, X = i.X, Y = i.Y, W = i.W, H = i.H, Z = i.Z }).ToList();
}

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MChub.App.Pages;
using MChub.Desktop;
using MChub.Core.Java;
using MChub.Core.Minecraft;

namespace MChub.App;

public static class Jx
{
    public static JsonElement? Get(this JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in e.EnumerateObject()) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }

    public static string Str(this JsonElement e, string name, string fallback = "")
    {
        var v = e.Get(name);
        if (v is null) return fallback;
        return v.Value.ValueKind switch
        {
            JsonValueKind.String => v.Value.GetString() ?? fallback,
            JsonValueKind.Number => v.Value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => fallback,
        };
    }

    public static int Int(this JsonElement e, string name, int fallback = 0)
    {
        var v = e.Get(name);
        if (v is null) return fallback;
        if (v.Value.ValueKind == JsonValueKind.Number && v.Value.TryGetInt32(out var i)) return i;
        if (v.Value.ValueKind == JsonValueKind.Number && v.Value.TryGetInt64(out var l)) return (int)l;
        if (v.Value.ValueKind == JsonValueKind.String && int.TryParse(v.Value.GetString(), out var s)) return s;
        return fallback;
    }

    public static long Long(this JsonElement e, string name, long fallback = 0)
    {
        var v = e.Get(name);
        if (v is null) return fallback;
        if (v.Value.ValueKind == JsonValueKind.Number && v.Value.TryGetInt64(out var l)) return l;
        return fallback;
    }

    public static double Dbl(this JsonElement e, string name, double fallback = 0)
    {
        var v = e.Get(name);
        if (v is null) return fallback;
        if (v.Value.ValueKind == JsonValueKind.Number && v.Value.TryGetDouble(out var d)) return d;
        return fallback;
    }

    public static bool Bool(this JsonElement e, string name, bool fallback = false)
    {
        var v = e.Get(name);
        if (v is null) return fallback;
        return v.Value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => string.Equals(v.Value.GetString(), "true", StringComparison.OrdinalIgnoreCase),
            _ => fallback,
        };
    }

    public static List<JsonElement> Arr(this JsonElement e, string name)
    {
        var v = e.Get(name);
        if (v is null || v.Value.ValueKind != JsonValueKind.Array) return new List<JsonElement>();
        return v.Value.EnumerateArray().ToList();
    }

    public static List<string> StrList(this JsonElement e, string name)
    {
        var v = e.Get(name);
        if (v is null || v.Value.ValueKind != JsonValueKind.Array) return new List<string>();
        return v.Value.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString() ?? "").ToList();
    }
}

public sealed class ApiException : Exception
{
    public int Status { get; }
    public ApiException(int status, string message) : base(message) { Status = status; }
}

public sealed class ApiClient
{
    private readonly HttpClient _http = new() { BaseAddress = new Uri(ServerConfig.OfficialServerUrl), Timeout = TimeSpan.FromSeconds(30) };
    public string? Token;
    public string? RefreshToken;

    public async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body = null, bool auth = true, int timeoutMs = 20000, bool retry = true)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        using var req = new HttpRequestMessage(method, path.TrimStart('/'));
        if (auth && !string.IsNullOrEmpty(Token)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        if (body is not null)
        {
            var json = body is string s ? s : JsonSerializer.Serialize(body);
            req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        HttpResponseMessage resp;
        try
        {
            resp = await _http.SendAsync(req, cts.Token).ConfigureAwait(false);
        }
        catch (TaskCanceledException)
        {
            throw new ApiException(0, I18n.T("err.timeout"));
        }
        catch (HttpRequestException)
        {
            throw new ApiException(0, I18n.T("err.network"));
        }

        using (resp)
        {
            var text = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized && auth && retry && !string.IsNullOrEmpty(RefreshToken) && !path.Contains("/auth/"))
            {
                if (await TryRefreshAsync().ConfigureAwait(false))
                {
                    return await SendAsync(method, path, body, auth, timeoutMs, retry: false).ConfigureAwait(false);
                }
            }

            JsonElement? parsed = null;
            if (!string.IsNullOrWhiteSpace(text))
            {
                try { using var doc = JsonDocument.Parse(text); parsed = doc.RootElement.Clone(); } catch { }
            }

            if (!resp.IsSuccessStatusCode)
            {
                var msg = "";
                if (parsed is { } p)
                {
                    msg = p.Str("message", "");
                    if (msg.Length == 0) msg = p.Str("error", "");
                    if (msg.Length == 0 && p.ValueKind == JsonValueKind.String) msg = p.GetString() ?? "";
                }

                if (msg.Length == 0) msg = resp.StatusCode == System.Net.HttpStatusCode.Unauthorized ? I18n.T("err.unauthorized") : ("HTTP " + (int)resp.StatusCode);
                throw new ApiException((int)resp.StatusCode, msg);
            }

            return parsed ?? default;
        }
    }

    private async Task<bool> TryRefreshAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(15000);
            var body = JsonSerializer.Serialize(new { refreshToken = RefreshToken });
            using var req = new HttpRequestMessage(HttpMethod.Post, "api/auth/refresh") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            using var resp = await _http.SendAsync(req, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return false;
            var text = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            Token = root.Str("accessToken");
            RefreshToken = root.Str("refreshToken");
            var u = root.Get("user");
            if (u is { } ue) App.ApplyUser(AuthUser.From(ue));
            App.SaveLocal();
            return !string.IsNullOrEmpty(Token);
        }
        catch
        {
            return false;
        }
    }
}

public sealed class AuthUser
{
    public Guid Id;
    public string Email = "", Username = "";
    public int Level = 1, Experience = 0;
    public bool IsSupport, IsAdmin;
    public string? AvatarUrl;
    public DateTimeOffset CreatedAt;
    public int Uid;
    public string Nickname = "";
    public bool OnlineRestricted, IsMuted, RulesAccepted;

    /// <summary>对外显示名：优先昵称，其次系统用户名。</summary>
    public string Display => string.IsNullOrWhiteSpace(Nickname) ? Username : Nickname;

    public static AuthUser From(JsonElement e) => new()
    {
        Id = Guid.TryParse(e.Str("id"), out var id) ? id : Guid.Empty,
        Email = e.Str("email"),
        Username = e.Str("username"),
        Level = e.Int("level", 1),
        Experience = e.Int("experience"),
        IsSupport = e.Bool("isSupport"),
        IsAdmin = e.Bool("isAdmin"),
        AvatarUrl = e.Str("avatarUrl", "").Length > 0 ? e.Str("avatarUrl") : null,
        CreatedAt = DateTimeOffset.TryParse(e.Str("createdAt"), out var c) ? c : DateTimeOffset.UtcNow,
        Uid = e.Int("uid"),
        Nickname = e.Str("nickname", e.Str("username")),
        OnlineRestricted = e.Bool("onlineRestricted"),
        IsMuted = e.Bool("isMuted"),
        RulesAccepted = e.Bool("rulesAccepted"),
    };
}

public sealed class AppSettings
{
    public string Language { get; set; } = "zh-CN";
    public string ThemeColor { get; set; } = "bluewhite";
    public string BackgroundId { get; set; } = "default";
    public bool ShowTerms { get; set; } = true;
    public bool NewsEmail { get; set; }
    public bool ShowReligionTerms { get; set; }
    public string VersionIsolation { get; set; } = "isolated";
    public int DownloadSpeedLimitKb { get; set; }
    /// <summary>下载 UI 物理动效档位：off（默认）/ low（10FPS）/ high（30FPS）/ max（60FPS）。v9。</summary>
    public string DownloadMotion { get; set; } = "off";
    public double MemoryGb { get; set; } = 4;
    public string Signature { get; set; } = "";
    /// <summary>联机设置（v9）：创建房间的默认值。</summary>
    public int RoomDefaultMaxPlayers { get; set; } = 8;
    public bool RoomDefaultVerifyOfficial { get; set; }
    public bool RoomDefaultTunnel { get; set; } = true;
    public bool RoomAutoAcceptFriends { get; set; }
}

public sealed class SavedAccount
{
    public string Email { get; set; } = "";
    public string Token { get; set; } = "";
    public string RefreshToken { get; set; } = "";
    public string Username { get; set; } = "";
    public bool Remember { get; set; } = true;
    public bool AutoLogin { get; set; }
}

public sealed class FavItem
{
    public string Type { get; set; } = ""; // version | mod | shader | datapack | modpack | localmod
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public string Id { get; set; } = "";
    public string ProjectId { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string IconUrl { get; set; } = "";
    public string Url { get; set; } = "";
    public string Path { get; set; } = "";
    public string FileName { get; set; } = "";
    public string DirKind { get; set; } = "";
    public long AddedAt { get; set; }
}

public sealed class PackRecord
{
    public string Kind { get; set; } = ""; // import | export | modpack
    public string VersionId { get; set; } = "";
    public string Name { get; set; } = "";
    public string ZipPath { get; set; } = "";
    public string VersionDir { get; set; } = "";
    public long At { get; set; }
}

public sealed class OfflineAvatarEntry
{
    public string Url { get; set; } = "";
    public bool Synced { get; set; }
}

public sealed class NativeStore
{
    public List<SavedAccount> Accounts { get; set; } = new();
    public string ActiveEmail { get; set; } = "";
    public AppSettings Settings { get; set; } = new();
    public List<FavItem> Favorites { get; set; } = new();
    public long FavoritesUpdatedAt { get; set; }
    public List<PackRecord> PackHistory { get; set; } = new();
    public string SelectedVersion { get; set; } = "";
    public Dictionary<string, OfflineAvatarEntry> OfflineAvatars { get; set; } = new();
    public bool BootAutoLogin { get; set; } = true;
}

/// <summary>全局状态与本地持久化（原生版）。</summary>
public static class App
{
    public static ServerConfig Config = ServerConfig.Current;
    public static ApiClient Api = new();
    public static Bridge Bridge = null!;
    public static NativeStore Store = new();
    public static AuthUser? User;
    public static List<string> InstalledVersions = new();
    public static bool VersionsLoaded;
    public static bool GameRunning, GameStarting, GameStopping;
    public static string? RunningVersion;
    public static bool InstallBusy;
    public static string InstallVersion = "";
    public static double InstallFraction;
    public static string InstallMessage = "";
    public static string InstallPhase = "";
    public static string InstallError = "";
    public static bool InstallDone;
    public static bool LoaderBusy;
    public static string LoaderMessage = "";
    public static double LoaderFraction;
    public static string ModpackMessage = "";
    public static bool ModpackBusy;
    public static double ModpackFraction;
    public static string LaunchMessage = "";
    public static string LoaderVersionId = "";
    public static readonly List<string> GameLog = new();
    public static bool ShowSplashLog;
    public static void AppendGameLog(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            GameLog.Add(line);
        }
        if (GameLog.Count > 1200) GameLog.RemoveRange(0, GameLog.Count - 1200);
    }
    public static string OfflineUsername => Config.OfflineUsername;
    public static bool Support => User?.IsSupport == true;
    public static bool IsAdmin => User?.IsAdmin == true;
    public static string DisplayName => User is null ? "" : (string.IsNullOrWhiteSpace(User.Nickname) ? User.Username : User.Nickname);
    /// <summary>重新拉取 /api/me 并应用（徽章、规则同意、封禁/禁言/在线限制等状态）。</summary>
    public static async Task<bool> RefreshMeAsync()
    {
        if (string.IsNullOrWhiteSpace(Api.Token)) return false;
        try
        {
            var me = await Api.SendAsync(HttpMethod.Get, "api/me", null, auth: true, timeoutMs: 8000);
            var data = me.Get("data") ?? me;
            ApplyUser(AuthUser.From(data));
            return true;
        }
        catch { return false; }
    }
    /// <summary>上报在线状态（"single" 表示正在单人游戏，空串表示空闲在线）；同时作为在线心跳。</summary>
    public static async Task ReportOnlineStatusAsync()
    {
        if (User is null || string.IsNullOrWhiteSpace(Api.Token)) return;
        try
        {
            await Api.SendAsync(HttpMethod.Post, "api/me/online-status", new { status = GameRunning ? "single" : "" }, auth: true, timeoutMs: 6000, retry: false);
        }
        catch { }
    }
    // ---- v9 成长 / 成就 ----
    /// <summary>最近一次 /api/growth 快照（等级/经验/今日来源/成就）。</summary>
    public static System.Text.Json.JsonElement? Growth;
    public static event Action? GrowthChanged;
    public static event Action<string>? AchievementUnlocked;
    public static void RaiseGrowth() => GrowthChanged?.Invoke();
    private static void RaiseUnlocked(System.Text.Json.JsonElement res)
    {
        foreach (var a in res.Arr("unlocked"))
        {
            var name = a.Str("name", "");
            if (name.Length > 0) { try { AchievementUnlocked?.Invoke(name); } catch { } }
        }
    }
    public static async Task<System.Text.Json.JsonElement?> FetchGrowthAsync()
    {
        if (User is null || string.IsNullOrWhiteSpace(Api.Token)) return null;
        try
        {
            var g = await Api.SendAsync(HttpMethod.Get, "api/growth", null, auth: true, timeoutMs: 8000, retry: false);
            Growth = g; RaiseGrowth();
            return g;
        }
        catch { return null; }
    }
    public static async Task ReportGrowthEventAsync(string key, int count = 1)
    {
        if (User is null || string.IsNullOrWhiteSpace(Api.Token)) return;
        try
        {
            var r = await Api.SendAsync(HttpMethod.Post, "api/growth/event", new { key, count }, auth: true, timeoutMs: 8000, retry: false);
            RaiseUnlocked(r);
        }
        catch { }
    }
    public static async Task ReportLaunchAsync()
    {
        if (User is null || string.IsNullOrWhiteSpace(Api.Token)) return;
        try
        {
            var r = await Api.SendAsync(HttpMethod.Post, "api/growth/launch", new { }, auth: true, timeoutMs: 8000, retry: false);
            RaiseUnlocked(r);
        }
        catch { }
    }
    public static async Task ReportWorldAsync(int minutes)
    {
        if (User is null || string.IsNullOrWhiteSpace(Api.Token)) return;
        try
        {
            var r = await Api.SendAsync(HttpMethod.Post, "api/growth/world", new { minutes }, auth: true, timeoutMs: 8000, retry: false);
            RaiseUnlocked(r);
        }
        catch { }
    }
    public static string DataDir => Config.DataRootPath;
    public static string NativeDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MChubDesktop");
    private static string StorePath => Path.Combine(NativeDir, "native.json");
    public static string OfflineAvatarDir => Path.Combine(NativeDir, "offline-avatars");
    public static string AvatarsDir => Path.Combine(Config.DataRootPath, "favorites", "mods");

    // ---- events (all raised on UI thread by callers) ----
    public static event Action? SettingsChanged;
    public static event Action? UserChanged;
    public static event Action? VersionsChanged;
    public static event Action? GameChanged;
    public static event Action? InstallChanged;
    public static event Action? FavoritesChanged;
    public static event Action? PackHistoryChanged;
    public static event Action? OfflineAvatarChanged;

    public static void RaiseSettings() => SettingsChanged?.Invoke();
    public static void RaiseUser() => UserChanged?.Invoke();
    public static void RaiseVersions() => VersionsChanged?.Invoke();
    public static void RaiseGame() => GameChanged?.Invoke();
    public static void RaiseInstall() => InstallChanged?.Invoke();
    public static void RaiseFavorites() => FavoritesChanged?.Invoke();
    public static void RaisePackHistory() => PackHistoryChanged?.Invoke();
    public static void RaiseOfflineAvatar() => OfflineAvatarChanged?.Invoke();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void LoadLocal()
    {
        try
        {
            Directory.CreateDirectory(NativeDir);
            Directory.CreateDirectory(OfflineAvatarDir);
            Directory.CreateDirectory(AvatarsDir);
            if (File.Exists(StorePath))
            {
                Store = JsonSerializer.Deserialize<NativeStore>(File.ReadAllText(StorePath), JsonOpts) ?? new NativeStore();
            }
        }
        catch
        {
            Store = new NativeStore();
        }

        Store.Settings ??= new AppSettings();
        Store.Accounts ??= new();
        Store.Favorites ??= new();
        Store.PackHistory ??= new();
        Store.OfflineAvatars ??= new();

        // 迁移旧的离线用户名
        if (!string.IsNullOrWhiteSpace(Config.OfflineUsername)) { /* config 已保存 */ }
        if (!string.IsNullOrWhiteSpace(Store.SelectedVersion)) { }
        // 应用语言/主题
        if (!I18n.IsValid(Store.Settings.Language)) Store.Settings.Language = "zh-CN";
        I18n.Load(Store.Settings.Language);
        ApplyLocalSettingsToConfig();
        ThemeManager.Set(Store.Settings.ThemeColor, Store.Settings.BackgroundId, false);
        // 恢复活动账号（token）
        var acc = Store.Accounts.FirstOrDefault(a => a.Email.Equals(Store.ActiveEmail, StringComparison.OrdinalIgnoreCase));
        if (acc is not null && !string.IsNullOrWhiteSpace(acc.Token))
        {
            Api.Token = acc.Token;
            Api.RefreshToken = acc.RefreshToken;
        }
    }

    public static void SaveLocal()
    {
        try
        {
            Directory.CreateDirectory(NativeDir);
            File.WriteAllText(StorePath, JsonSerializer.Serialize(Store, JsonOpts));
        }
        catch { /* ignore */ }
    }

    public static void ApplyLocalSettingsToConfig()
    {
        try
        {
            var s = Store.Settings;
            var changed = false;
            if (Config.VersionIsolation != s.VersionIsolation) { Config.VersionIsolation = s.VersionIsolation == "shared" ? "shared" : "isolated"; changed = true; }
            var memMb = (int)Math.Round(Math.Clamp(s.MemoryGb, 0.1, 100) * 1024);
            if (Config.MemoryMb != memMb) { Config.MemoryMb = memMb; changed = true; }
            if (changed) { Config.Save(); }
        }
        catch { }
    }

    public static void ApplyUser(AuthUser? u)
    {
        User = u;
        if (u is not null)
        {
            var acc = Store.Accounts.FirstOrDefault(a => a.Email.Equals(u.Email, StringComparison.OrdinalIgnoreCase));
            if (acc is not null)
            {
                acc.Username = u.Username;
                acc.Token = Api.Token ?? acc.Token;
                acc.RefreshToken = Api.RefreshToken ?? acc.RefreshToken;
            }
        }
        else
        {
            Api.Token = null;
            Api.RefreshToken = null;
        }
        SaveLocal();
        RaiseUser();
    }

    public static void ApplyTheme()
    {
        ThemeManager.Set(Store.Settings.ThemeColor, Store.Settings.BackgroundId, Support);
        RaiseSettings();
    }

    public static void SetSetting(Action<AppSettings> apply, bool pushServer = true, string? serverKey = null)
    {
        apply(Store.Settings);
        SaveLocal();
        ApplyLocalSettingsToConfig();
        if (pushServer && User is not null && serverKey is not null)
        {
            _ = PushSettingAsync(serverKey, typeof(AppSettings).GetProperty(serverKey)?.GetValue(Store.Settings));
        }
    }

    private static async Task PushSettingAsync(string key, object? value)
    {
        try
        {
            var jsonKey = char.ToLowerInvariant(key[0]) + key[1..];
            var body = new Dictionary<string, object?> { [jsonKey] = value };
            await Api.SendAsync(HttpMethod.Put, "api/me/settings", body).ConfigureAwait(false);
        }
        catch { }
    }

    // ------------------------------------------------------------------ Favorites / pack history

    public static string ItemKey(FavItem it) => it.Type switch
    {
        "version" => "version:" + it.Id,
        "localmod" => "localmod:" + it.Path.ToLowerInvariant(),
        _ => it.Type + ":" + (it.ProjectId.Length > 0 ? it.ProjectId : it.Id),
    };

    public static bool IsFavorite(string key) => Store.Favorites.Any(f => f.Key == key);

    public static bool ToggleFavorite(FavItem item)
    {
        var key = ItemKey(item);
        var idx = Store.Favorites.FindIndex(f => f.Key == key);
        if (idx >= 0)
        {
            Store.Favorites.RemoveAt(idx);
            SaveLocal();
            RaiseFavorites();
            _ = SyncFavoritesPushAsync();
            return false;
        }
        item.Key = key;
        item.AddedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Store.Favorites.Insert(0, item);
        Store.FavoritesUpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        SaveLocal();
        RaiseFavorites();
        _ = SyncFavoritesPushAsync();
        return true;
    }

    public static void RemoveFavorite(string key)
    {
        if (Store.Favorites.RemoveAll(f => f.Key == key) > 0)
        {
            Store.FavoritesUpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            SaveLocal();
            RaiseFavorites();
            _ = SyncFavoritesPushAsync();
        }
    }

    public static async Task SyncFavoritesPushAsync()
    {
        if (User is null) return;
        try
        {
            var data = new { items = Store.Favorites, folders = Array.Empty<object>(), updatedAt = Store.FavoritesUpdatedAt };
            await Api.SendAsync(HttpMethod.Put, "api/me/favorites", new { data }).ConfigureAwait(false);
        }
        catch { }
    }

    public static async Task SyncFavoritesPullAsync()
    {
        if (User is null) return;
        try
        {
            var resp = await Api.SendAsync(HttpMethod.Get, "api/me/favorites").ConfigureAwait(false);
            var data = resp.Get("data");
            if (data is null || data.Value.ValueKind != JsonValueKind.Object) return;
            var serverAt = (long)data.Value.Dbl("updatedAt", 0);
            var items = data.Value.Arr("items");
            if (items.Count == 0 && Store.Favorites.Count > 0) { _ = SyncFavoritesPushAsync(); return; }
            if (serverAt <= Store.FavoritesUpdatedAt) { _ = SyncFavoritesPushAsync(); return; }
            var list = new List<FavItem>();
            foreach (var it in items)
            {
                var f = new FavItem
                {
                    Type = it.Str("type"), Title = it.Str("title"), Id = it.Str("id"), ProjectId = it.Str("projectId"),
                    Subtitle = it.Str("subtitle"), IconUrl = it.Str("iconUrl"), Url = it.Str("url"), Path = it.Str("path"),
                    FileName = it.Str("fileName"), DirKind = it.Str("dirKind", "mods"), AddedAt = it.Long("addedAt"),
                };
                if (string.IsNullOrEmpty(f.Id)) f.Id = it.Str("projectId");
                if (string.IsNullOrEmpty(f.ProjectId)) f.ProjectId = it.Str("id");
                f.Key = ItemKey(f);
                if (!string.IsNullOrEmpty(f.Key) && f.Key != "version:" && f.Key != "localmod:") list.Add(f);
            }
            var merged = list.Concat(Store.Favorites.Where(f => f.Type == "localmod" || !list.Any(x => x.Key == f.Key))).GroupBy(f => f.Key).Select(g => g.First()).Take(400).ToList();
            Store.Favorites = merged;
            Store.FavoritesUpdatedAt = serverAt > 0 ? serverAt : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            SaveLocal();
            RaiseFavorites();
        }
        catch { }
    }

    public static void RecordPack(PackRecord rec)
    {
        rec.At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (Store.PackHistory.Any(p => p.Kind == rec.Kind && p.VersionId == rec.VersionId && p.ZipPath == rec.ZipPath && Math.Abs(p.At - rec.At) < 8000)) return;
        Store.PackHistory.Insert(0, rec);
        if (Store.PackHistory.Count > 80) Store.PackHistory.RemoveRange(80, Store.PackHistory.Count - 80);
        SaveLocal();
        RaisePackHistory();
    }

    public static void RemovePack(PackRecord rec)
    {
        Store.PackHistory.Remove(rec);
        SaveLocal();
        RaisePackHistory();
    }

    // ------------------------------------------------------------------ Offline avatars

    public static string OfflineAvatarFile(string name) => Path.Combine(OfflineAvatarDir, (name ?? "").Trim().ToLowerInvariant() + ".png");

    public static string? OfflineAvatarPath(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var f = OfflineAvatarFile(name);
        return File.Exists(f) ? f : null;
    }

    /// <summary>本地保存一张离线头像（PNG，256x256）。登录时同时上传到服务器。</summary>
    public static async Task<bool> SaveOfflineAvatarAsync(string name, string sourceImagePath)
    {
        try
        {
            Directory.CreateDirectory(OfflineAvatarDir);
            var target = OfflineAvatarFile(name);
            using (var src = Image.FromFile(sourceImagePath))
            {
                // 裁成正方形居中，输出 256x256 PNG
                var side = Math.Min(src.Width, src.Height);
                var sx = (src.Width - side) / 2;
                var sy = (src.Height - side) / 2;
                using var bmp = new Bitmap(256, 256);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                    g.DrawImage(src, new Rectangle(0, 0, 256, 256), new Rectangle(sx, sy, side, side), GraphicsUnit.Pixel);
                }
                bmp.Save(target, System.Drawing.Imaging.ImageFormat.Png);
            }

            var entry = Store.OfflineAvatars.TryGetValue(name, out var e) ? e : (Store.OfflineAvatars[name] = new OfflineAvatarEntry());
            entry.Synced = false;
            SaveLocal();
            RaiseOfflineAvatar();

            if (User is not null && !string.IsNullOrEmpty(Api.Token))
            {
                try
                {
                    var bytes = await File.ReadAllBytesAsync(target).ConfigureAwait(false);
                    var res = await Api.SendAsync(HttpMethod.Post, "api/me/offline-avatars/" + Uri.EscapeDataString(name), new { dataUrl = "data:image/png;base64," + Convert.ToBase64String(bytes) }).ConfigureAwait(false);
                    entry.Url = res.Str("url");
                    entry.Synced = true;
                    SaveLocal();
                }
                catch { }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>登录后：把本机未同步的离线头像上传，并拉取服务器上的离线头像（本机优先）。</summary>
    public static async Task SyncOfflineAvatarsAsync()
    {
        if (User is null) return;
        try
        {
            var list = await Api.SendAsync(HttpMethod.Get, "api/me/offline-avatars").ConfigureAwait(false);
            var server = new Dictionary<string, OfflineAvatarEntry>(StringComparer.OrdinalIgnoreCase);
            if (list.ValueKind == JsonValueKind.Array)
            {
                foreach (var it in list.EnumerateArray())
                {
                    var n = it.Str("offlineName");
                    var url = it.Str("url");
                    if (n.Length > 0) server[n] = new OfflineAvatarEntry { Url = url, Synced = true };
                }
            }

            // 本机优先：上传本机已有但未同步（或服务器没有）的头像
            foreach (var kv in Store.OfflineAvatars.ToList())
            {
                var file = OfflineAvatarFile(kv.Key);
                if (!File.Exists(file)) continue;
                if (kv.Value.Synced && server.ContainsKey(kv.Key)) continue;
                try
                {
                    var bytes = await File.ReadAllBytesAsync(file).ConfigureAwait(false);
                    var res = await Api.SendAsync(HttpMethod.Post, "api/me/offline-avatars/" + Uri.EscapeDataString(kv.Key), new { dataUrl = "data:image/png;base64," + Convert.ToBase64String(bytes) }).ConfigureAwait(false);
                    kv.Value.Url = res.Str("url");
                    kv.Value.Synced = true;
                }
                catch { }
            }

            // 拉取服务器有、本机没有的头像
            foreach (var kv in server)
            {
                if (File.Exists(OfflineAvatarFile(kv.Key))) continue;
                try
                {
                    var url = kv.Value.Url.StartsWith("http") ? kv.Value.Url : ServerConfig.OfficialOrigin + kv.Value.Url;
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    var bytes = await http.GetByteArrayAsync(url).ConfigureAwait(false);
                    Directory.CreateDirectory(OfflineAvatarDir);
                    await File.WriteAllBytesAsync(OfflineAvatarFile(kv.Key), bytes).ConfigureAwait(false);
                    Store.OfflineAvatars[kv.Key] = kv.Value;
                }
                catch { }
            }
            SaveLocal();
            RaiseOfflineAvatar();
        }
        catch { }
    }
}

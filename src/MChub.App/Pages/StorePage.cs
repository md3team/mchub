using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text;
using System.Text.Json;
using static MChub.App.Ui;

namespace MChub.App.Pages;

/// <summary>
/// 资源商店（原生）：shader = 光影包；modpack = 整合包（含版本 ZIP 导入导出）；mods = MOD / 数据包。
/// 支持刷新、分页（上一页/下一页/跳页）、目标版本可任意（含未安装版本）、收藏、本地模组。
/// </summary>
public sealed class StorePage : PageBase
{
    private sealed class Hit
    {
        public string ProjectId = "", Slug = "", Title = "", Description = "", IconUrl = "", Author = "", ProjectType = "";
        public long Downloads;
        public List<string> Categories = new();
    }

    private sealed class LocalFile
    {
        public string Name = "", Path = "", VersionId = "";
        public long Size;
        public string ModifiedAt = "";
    }

    private const int PageSize = 24;

    private readonly string _kind; // shader | modpack | mods
    private string _tab = "mod";
    private string _query = "";
    private string _target = "";
    private string _loader = "fabric";
    private string _sort = "relevance";
    private int _page = 1;
    private int _total;
    private bool _loaded, _loading;
    private string _error = "";
    private int _seq;
    private readonly List<Hit> _hits = new();
    private string _busyId = "";
    private bool _zipBusy;
    private bool _modpackImporting;
    private List<LocalFile> _localFiles = new();
    private bool _localLoaded;
    private ResultsView? _results;
    private LocalView? _localView;

    public StorePage(IPageHost host, string kind) : base(host)
    {
        _kind = kind is "shader" or "modpack" or "mods" ? kind : "mods";
        Catalog.Changed += OnCatalogChanged;
        WebImages.Changed += OnImagesChanged;
        App.FavoritesChanged += OnFavChanged;
        App.SettingsChanged += OnSettingsChanged;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Catalog.Changed -= OnCatalogChanged;
            WebImages.Changed -= OnImagesChanged;
            App.FavoritesChanged -= OnFavChanged;
            App.SettingsChanged -= OnSettingsChanged;
        }
        base.Dispose(disposing);
    }

    private void OnUi(Action a)
    {
        try
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired) BeginInvoke(a); else a();
        }
        catch { }
    }

    private void OnImagesChanged() => OnUi(() => { _results?.Invalidate(); _localView?.Invalidate(); });
    private void OnFavChanged() => OnUi(() => { _results?.Invalidate(); _localView?.Invalidate(); });
    private void OnSettingsChanged() => OnUi(() => { if (Visible) Rebuild(); });

    private void OnCatalogChanged() => OnUi(() =>
    {
        if (IsDisposed || !Visible) return;
        bool changed = false;
        if (_target.Length == 0 || !KnownVersion(_target)) { var t = DefaultTarget(); if (t != _target) { _target = t; changed = true; } }
        Rebuild();
        if (changed && !_loading) _ = RunSearch();
    });

    private static bool IsOld(string type) => type is "old_beta" or "old_alpha";
    private List<string> InstalledIds() => App.InstalledVersions.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    private bool KnownVersion(string id) => id.Length > 0 && (InstalledIds().Contains(id, StringComparer.OrdinalIgnoreCase) || Catalog.All.Any(v => v.Id == id && !IsOld(v.Type)));

    private string DefaultTarget()
    {
        var sel = App.Store.SelectedVersion;
        if (sel.Length > 0 && KnownVersion(sel)) return sel;
        var inst = InstalledIds();
        if (inst.Count > 0) return inst[0];
        var cat = Catalog.All;
        var rel = cat.FirstOrDefault(v => v.Type == "release");
        return rel?.Id ?? (cat.Count > 0 ? cat[0].Id : "");
    }

    public override void OnShow(object? arg)
    {
        if (_kind == "mods" && arg is string s && s.Length > 0 && (s == "mod" || s == "datapack")) _tab = s;
        if (_target.Length == 0 || !KnownVersion(_target)) _target = DefaultTarget();
        Rebuild();
        if (!Catalog.Loaded && !Catalog.Loading) _ = Catalog.LoadAsync();
        if (!_loaded && !_loading) _ = RunSearch();
        if (_kind == "mods" && !_localLoaded) _ = LoadLocalAsync();
    }

    // ------------------------------------------------------------------ data

    private async Task<List<Hit>> FetchSearchAsync(int seq)
    {
        var sb = new StringBuilder("api/modrinth/search?");
        var q = _query.Trim();
        if (q.Length > 0) sb.Append("query=").Append(Uri.EscapeDataString(q)).Append('&');
        string projectType = _kind == "shader" ? "shader" : _kind == "modpack" ? "modpack" : (_tab == "mod" ? "mod" : "datapack");
        sb.Append("projectType=").Append(projectType).Append('&');
        if (_target.Length > 0) sb.Append("gameVersion=").Append(Uri.EscapeDataString(_target)).Append('&');
        if (_kind == "mods" && _tab == "mod") sb.Append("loader=").Append(_loader).Append('&');
        sb.Append("sort=").Append(_sort).Append('&');
        sb.Append("limit=").Append(PageSize).Append('&');
        sb.Append("offset=").Append((Math.Max(1, _page) - 1) * PageSize);

        var resp = await App.Api.SendAsync(HttpMethod.Get, sb.ToString());
        var list = new List<Hit>();
        foreach (var h in resp.Arr("hits"))
        {
            if (h.ValueKind != JsonValueKind.Object) continue;
            var pid = h.Str("projectId");
            if (pid.Length == 0) pid = h.Str("slug");
            if (pid.Length == 0) continue;
            var hit = new Hit
            {
                ProjectId = pid,
                Slug = h.Str("slug", pid),
                Title = h.Str("title", h.Str("slug", pid)),
                Description = h.Str("description", ""),
                IconUrl = h.Str("iconUrl", h.Str("icon_url", "")),
                Downloads = DownloadsOf(h),
                Author = h.Str("author", ""),
                ProjectType = h.Str("projectType", projectType),
            };
            foreach (var c in h.Arr("categories")) if (c.ValueKind == JsonValueKind.String) hit.Categories.Add(c.GetString() ?? "");
            list.Add(hit);
        }
        return list;
    }

    private static long DownloadsOf(JsonElement h)
    {
        var v = h.Get("downloads");
        return v is { ValueKind: JsonValueKind.Number } ? v.Value.GetInt64() : 0;
    }

    private static long DownloadCount(JsonElement h) => DownloadsOf(h);

    private async Task<List<JsonElement>> FetchProjectVersionsAsync(string projectId, string gameVersion, string loader)
    {
        var sb = new StringBuilder("api/modrinth/project/").Append(Uri.EscapeDataString(projectId)).Append("/versions");
        var sep = '?';
        if (gameVersion.Length > 0) { sb.Append(sep).Append("gameVersion=").Append(Uri.EscapeDataString(gameVersion)); sep = '&'; }
        if (loader.Length > 0) { sb.Append(sep).Append("loader=").Append(Uri.EscapeDataString(loader)); }
        var resp = await App.Api.SendAsync(HttpMethod.Get, sb.ToString());
        var list = new List<JsonElement>();
        if (resp.ValueKind == JsonValueKind.Array)
            foreach (var v in resp.EnumerateArray()) list.Add(v.Clone());
        return list;
    }

    private static (string url, string fileName, string sha1)? PrimaryFile(JsonElement version)
    {
        if (version.ValueKind != JsonValueKind.Object || !version.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array || files.GetArrayLength() == 0) return null;
        JsonElement pick = default;
        bool found = false;
        foreach (var f in files.EnumerateArray())
        {
            if (f.ValueKind != JsonValueKind.Object) continue;
            if (!found && f.Str("primary").Length > 0) { pick = f; found = true; }
            else if (!found && f.Bool("primary")) { pick = f; found = true; }
            else if (!found && f.TryGetProperty("primary", out var pr) && pr.ValueKind == JsonValueKind.True) { pick = f; found = true; }
            if (!found) { pick = f; }
        }
        if (!found) return null;
        var url = pick.Str("url");
        if (url.Length == 0) return null;
        return (url, pick.Str("filename"), pick.Str("sha1"));
    }

    private async Task RunSearch(bool keepPage = false)
    {
        var seq = ++_seq;
        if (!keepPage) _page = 1;
        _loading = true;
        _error = "";
        Rebuild();
        try
        {
            var hits = await FetchSearchAsync(seq);
            if (seq != _seq) return;
            var resp = await App.Api.SendAsync(HttpMethod.Get, SearchUrlForTotal());
            if (seq != _seq) return;
            var total = (int)resp.Long("totalHits", hits.Count);
            int pages = Math.Max(1, (total + PageSize - 1) / PageSize);
            if (_page > pages) { _page = pages; _loading = false; await RunSearch(true); return; }
            _hits.Clear();
            _hits.AddRange(hits);
            _total = total;
            _loaded = true;
            _error = "";
        }
        catch (Exception ex)
        {
            if (seq != _seq) return;
            _hits.Clear();
            _total = 0;
            _loaded = true;
            _error = ex is ApiException ae ? ae.Message : (ex.Message ?? T("store.searchFailed"));
        }
        _loading = false;
        if (!IsDisposed && Visible) Rebuild();
    }

    private string SearchUrlForTotal() => _kind == "modpack" ? "api/modrinth/search?projectType=modpack&limit=1&offset=0" : "api/modrinth/search?limit=1&offset=0&projectType=" + (_kind == "shader" ? "shader" : _tab == "mod" ? "mod" : "datapack");

    private async Task<string> EnsureDirAsync(string kind)
    {
        var resp = await Host.Bridge.RequestAsync("ensure-dir", new { kind, versionId = _target, isolation = App.Store.Settings.VersionIsolation }, new[] { "dir" }, 15000);
        var path = resp.Str("path");
        if (path.Length == 0) throw new Exception(resp.Str("error", resp.Str("message", T("store.dirFailed"))));
        return path;
    }

    private async Task InstallFileAsync(Hit h, string dirKind)
    {
        if (_busyId.Length > 0 || App.InstallBusy || App.LoaderBusy || App.ModpackBusy) { Toast(T("store.busy"), "warn"); return; }
        var target = _target;
        if (target.Length == 0) { Toast(T("store.needVersion"), "warn"); return; }
        _busyId = h.ProjectId;
        _results?.Invalidate();
        try
        {
            var dir = await EnsureDirAsync(dirKind);
            var versions = await FetchProjectVersionsAsync(h.ProjectId, target, _kind == "mods" && _tab == "mod" ? _loader : "");
            if (versions.Count == 0) throw new Exception(T("store.noVersionMatch"));
            var pf = PrimaryFile(versions[0]);
            if (pf is null || pf.Value.url.Length == 0) throw new Exception(T("store.noVersionMatch"));
            var dl = await Host.Bridge.RequestAsync("download-file", new
            {
                url = pf.Value.url,
                dir,
                fileName = pf.Value.fileName,
                sha1 = pf.Value.sha1,
                speedLimitKb = App.Store.Settings.DownloadSpeedLimitKb,
            }, new[] { "download-done" }, 30 * 60 * 1000);
            if (!dl.Bool("ok")) throw new Exception(dl.Str("error", T("store.installFailed")));
            Toast(T("store.installDone", ("name", h.Title), ("version", target)), "success");
        }
        catch (Exception ex)
        {
            Toast(ex is ApiException ae ? ae.Message : ex.Message, "error");
        }
        finally
        {
            _busyId = "";
            if (!IsDisposed) { try { BeginInvoke(new Action(() => _results?.Invalidate())); } catch { } }
        }
    }

    private async Task InstallModpackAsync(Hit h)
    {
        if (_busyId.Length > 0 || App.ModpackBusy || App.InstallBusy || App.LoaderBusy) { Toast(T("store.busy"), "warn"); return; }
        _busyId = h.ProjectId;
        _results?.Invalidate();
        try
        {
            var versions = await FetchProjectVersionsAsync(h.ProjectId, "", "");
            if (versions.Count == 0) throw new Exception(T("store.noVersionMatch"));
            var pf = PrimaryFile(versions[0]);
            if (pf is null || pf.Value.url.Length == 0) throw new Exception(T("store.noVersionMatch"));
            await Host.Bridge.RequestAsync("import-modpack", new
            {
                url = pf.Value.url,
                fileName = pf.Value.fileName,
                sha1 = pf.Value.sha1,
                packName = h.Title,
                speedLimitKb = App.Store.Settings.DownloadSpeedLimitKb,
            }, new[] { "modpack-done" }, 40 * 60 * 1000);
        }
        catch (Exception ex)
        {
            Toast(ex is ApiException ae ? ae.Message : ex.Message, "error");
        }
        finally
        {
            _busyId = "";
            if (!IsDisposed) { try { BeginInvoke(new Action(() => _results?.Invalidate())); } catch { } }
        }
    }

    private async Task DoZipAsync(string cmd, string? versionId)
    {
        if (_zipBusy) { Toast(T("store.busy"), "warn"); return; }
        _zipBusy = true;
        try
        {
            if (cmd == "import-version-zip")
            {
                Toast(T("store.zipImporting"), "info");
                await Host.Bridge.RequestAsync("import-version-zip", new { }, new[] { "version-imported" }, 20 * 60 * 1000);
            }
            else
            {
                var installed = InstalledIds();
                var vid = versionId ?? "";
                if (vid.Length == 0 || !installed.Contains(vid)) vid = installed.Contains(_target) ? _target : installed.FirstOrDefault() ?? "";
                if (vid.Length == 0) { Toast(T("store.zipExportPick"), "warn"); return; }
                Toast(T("store.zipExporting"), "info");
                await Host.Bridge.RequestAsync("export-version-zip", new { versionId = vid }, new[] { "version-exported" }, 20 * 60 * 1000);
            }
        }
        catch (Exception ex) { Toast(T("store.zipFailed") + "：" + ex.Message, "error"); }
        finally { _zipBusy = false; }
    }

    private async Task LoadLocalAsync()
    {
        try
        {
            var resp = await Host.Bridge.RequestAsync("list-local-files", new { dirKind = "mods" }, new[] { "local-files" }, 15000);
            _localFiles = new List<LocalFile>();
            foreach (var f in resp.Arr("files"))
            {
                if (f.ValueKind != JsonValueKind.Object) continue;
                _localFiles.Add(new LocalFile { Name = f.Str("name"), Path = f.Str("path"), VersionId = f.Str("versionId"), ModifiedAt = f.Str("modifiedAt"), Size = f.Long("size") });
            }
            _localLoaded = true;
            OnUi(() => { if (Visible) Rebuild(); });
        }
        catch { _localLoaded = true; }
    }

    private static string FavKeyFor(Hit h) => App.ItemKey(new FavItem { Type = h.ProjectType, ProjectId = h.ProjectId, Id = h.ProjectId });

    private void ToggleFav(Hit h)
    {
        var type = h.ProjectType.Length > 0 ? h.ProjectType : (_kind == "shader" ? "shader" : _kind == "modpack" ? "modpack" : (_tab == "mod" ? "mod" : "datapack"));
        var item = new FavItem
        {
            Type = type,
            ProjectId = h.ProjectId,
            Id = h.ProjectId,
            Title = h.Title,
            Subtitle = h.Author,
            IconUrl = h.IconUrl,
            Url = "https://modrinth.com/project/" + Uri.EscapeDataString(h.Slug.Length > 0 ? h.Slug : h.ProjectId),
        };
        var added = App.ToggleFavorite(item);
        Toast(T(added ? "store.favAdded" : "store.favRemoved"), added ? "success" : "info");
    }

    private void ToggleLocalFav(LocalFile f)
    {
        var item = new FavItem
        {
            Type = "localmod",
            Path = f.Path,
            FileName = f.Name,
            Title = f.Name,
            DirKind = "mods",
            Subtitle = f.VersionId.Length > 0 ? f.VersionId : "全局",
        };
        var added = App.ToggleFavorite(item);
        Toast(T(added ? "store.favAdded" : "store.favRemoved"), added ? "success" : "info");
    }

    private async void PickLocalMod()
    {
        try
        {
            var resp = await Host.Bridge.RequestAsync("pick-local-mod", new { }, new[] { "local-mod-picked" }, 120000);
            if (!resp.Bool("ok")) return;
            var path = resp.Str("path");
            var name = resp.Str("name", Path.GetFileName(path));
            if (path.Length == 0) return;
            var item = new FavItem { Type = "localmod", Path = path, FileName = name, Title = name, DirKind = "mods", Subtitle = T("store.localTitle") };
            var added = App.ToggleFavorite(item);
            Toast(T(added ? "store.favAdded" : "store.favRemoved"), added ? "success" : "info");
            await LoadLocalAsync();
        }
        catch (Exception ex) { Toast(ex.Message, "error"); }
    }

    private void QuerySearch()
    {
        if (_loading) return;
        _ = RunSearch();
    }

    private void OpenTargetPicker()
    {
        var items = new List<PickItem>();
        var installed = InstalledIds();
        items.Add(new PickItem { Header = true, Label = T("store.groupInstalled") });
        foreach (var id in installed) items.Add(new PickItem { Value = id, Label = id });
        var cat = Catalog.All.Where(v => !IsOld(v.Type)).ToList();
        if (cat.Count == 0)
        {
            if (_target.Length > 0 && !installed.Contains(_target)) items.Add(new PickItem { Value = _target, Label = _target });
        }
        else
        {
            var rel = cat.Where(v => v.Type == "release" && !installed.Contains(v.Id)).ToList();
            if (rel.Count > 0)
            {
                items.Add(new PickItem { Header = true, Label = T("store.groupAllVersions") });
                foreach (var v in rel) items.Add(new PickItem { Value = v.Id, Label = v.Id });
            }
            var other = cat.Where(v => v.Type != "release" && !installed.Contains(v.Id)).ToList();
            if (other.Count > 0)
            {
                items.Add(new PickItem { Header = true, Label = T("store.groupOtherVersions") });
                foreach (var v in other) items.Add(new PickItem { Value = v.Id, Label = v.Id });
            }
        }
        if (items.Count == 0) { Toast(T("store.needVersionHint"), "warn"); if (!Catalog.Loaded) _ = Catalog.LoadAsync(); return; }
        var pick = PickerForm.Pick(Host.Window, T("store.targetVersion"), items, _target);
        if (pick is null || pick == _target) return;
        _target = pick;
        _ = RunSearch();
    }

    // ------------------------------------------------------------------ build

    private void BuildToolbar(int y)
    {
        var bar = new FlowLayoutPanel
        {
            Location = new Point(PX, y),
            Width = PW,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        void AddBar(Control c) { c.Margin = new Padding(0, 0, 8, 8); bar.Controls.Add(c); }

        var targetText = T("store.targetVersion") + "：" + (_target.Length > 0 ? _target : T("store.noVersionOption"));
        var targetBtn = Btn(targetText, UiKind.Secondary, 34, "down");
        targetBtn.Click += (_, _) => OpenTargetPicker();
        AddBar(targetBtn);

        if (_kind == "mods" && _tab == "mod")
        {
            var loaders = new (string Id, string Label)[] { ("fabric", "Fabric"), ("forge", "Forge"), ("neoforge", "NeoForge"), ("quilt", "Quilt") };
            foreach (var (id, label) in loaders)
            {
                var b = Btn(label, _loader == id ? UiKind.Soft : UiKind.Ghost, 34, "", 60);
                b.Click += (_, _) => { if (_loader == id) return; _loader = id; Rebuild(); _ = RunSearch(); };
                AddBar(b);
            }
        }

        var sorts = new (string Id, string Key)[] { ("relevance", "store.sortRelevance"), ("downloads", "store.sortDownloads"), ("newest", "store.sortNewest") };
        foreach (var (id, key) in sorts)
        {
            var b = Btn(T(key), _sort == id ? UiKind.Soft : UiKind.Ghost, 34, "", 60);
            b.Click += (_, _) => { if (_sort == id) return; _sort = id; Rebuild(); _ = RunSearch(); };
            AddBar(b);
        }

        var search = new UiInput(T("store.searchPlaceholder"), 34, false, 220) { Value = _query };
        _searchBox = search;
        search.Submitted += (_, _) => { _query = search.Value; QuerySearch(); };
        AddBar(search);

        var go = Btn(T("store.search"), UiKind.Primary, 34, "search");
        go.Click += (_, _) => { _query = search.Value; QuerySearch(); };
        AddBar(go);

        var refresh = Btn(T("store.refresh"), UiKind.Secondary, 34, "refresh");
        refresh.Click += (_, _) => { if (!_loading) _ = RunSearch(true); };
        AddBar(refresh);

        Controls.Add(bar);
        bar.PerformLayout();
        _y = y + bar.PreferredSize.Height + 2;
    }

    private UiInput? _searchBox;

    protected override void Build()
    {
        var w = PW;
        _y = Head(_kind == "shader" ? T("nav.shadersEyebrow") : _kind == "modpack" ? T("nav.modpacksEyebrow") : T("nav.modsEyebrow"),
            _kind == "shader" ? T("nav.shaders") : _kind == "modpack" ? T("nav.modpacks") : T("nav.mods"),
            _kind == "shader" ? T("shaders.sub") : _kind == "modpack" ? T("modpack.sub") : T("mods.sub")) + 2;

        if (_kind == "mods")
        {
            var bm = Btn(T("store.tabMod"), _tab == "mod" ? UiKind.Soft : UiKind.Ghost, 34, "", 80);
            bm.Location = new Point(PX, _y);
            bm.Click += (_, _) => { if (_tab == "mod") return; _tab = "mod"; _query = ""; Rebuild(); _ = RunSearch(); };
            Controls.Add(bm);
            var bd = Btn(T("store.tabDatapack"), _tab == "datapack" ? UiKind.Soft : UiKind.Ghost, 34, "", 80);
            bd.Location = new Point(bm.Right + 8, _y);
            bd.Click += (_, _) => { if (_tab == "datapack") return; _tab = "datapack"; _query = ""; Rebuild(); _ = RunSearch(); };
            Controls.Add(bd);
            _y += 34 + 10;
        }

        BuildToolbar(_y);

        // 提示条
        if (App.InstalledVersions.Count == 0 && Catalog.Loaded) AddNotice(T("store.noInstalledHint"));
        if (_kind != "modpack" && _target.Length > 0 && !InstalledIds().Contains(_target, StringComparer.OrdinalIgnoreCase) && Catalog.Loaded)
            AddNotice(T("store.targetNotInstalled", ("version", _target)));

        if (_kind == "modpack") BuildModpackImportCard();

        if (_loading || !_loaded)
        {
            var h = 130;
            var c = Card(PX, _y, w, h);
            var loadingText = _loading ? T("store.loading") : T("store.searchFailed");
            var l = Lbl(loadingText, 11f, true, TextC, 0, 0, w, 30); l.TextAlign = ContentAlignment.MiddleCenter;
            Add(l, PX, _y + 46, w, 30);
            _y += h + 12;
            SetContentHeight(_y + 10);
            return;
        }

        if (_error.Length > 0)
        {
            AddNotice(T("store.searchFailed") + "：" + _error);
            var retry = Btn(T("store.refresh"), UiKind.Primary, 36, "refresh");
            retry.Location = new Point(PX, _y);
            retry.Click += (_, _) => { if (!_loading) _ = RunSearch(true); };
            Controls.Add(retry);
            _y += 36 + 12;
            SetContentHeight(_y + 10);
            return;
        }

        var pages = Math.Max(1, (_total + PageSize - 1) / PageSize);
        var shown = _hits.Count;
        var countText = T("store.resultsCount", ("count", _total.ToString()), ("shown", shown.ToString()));
        Lbl(countText, 9f, false, Muted, PX, _y, w, 22);
        _y += 26;

        if (_hits.Count == 0)
        {
            var h = 130;
            var c = Card(PX, _y, w, h);
            var t1 = Lbl(T("store.noResults"), 11f, true, TextC, 0, 0, w, 28); t1.TextAlign = ContentAlignment.MiddleCenter;
            Add(t1, PX, _y + 40, w, 28);
            var t2 = Lbl(T("store.noResultsSub"), 9f, false, Muted, 0, 0, w, 22); t2.TextAlign = ContentAlignment.MiddleCenter;
            Add(t2, PX, _y + 72, w, 22);
            _y += h + 10;
        }
        else
        {
            _results = new ResultsView(this) { Location = new Point(PX, _y), Width = w };
            _results.SetHits(_hits);
            Controls.Add(_results);
            _y += _results.Height + 10;
            AddPager(pages);
        }

        if (_kind == "modpack") BuildZipCard();

        if (_kind == "mods" && _tab == "mod") BuildLocalMods();

        SetContentHeight(_y + 16);
    }

    private void AddNotice(string msg)
    {
        var f = Ui.F(9f);
        var sz = TextRenderer.MeasureText(msg, f, new Size(Math.Max(200, PW - 70), 0), TextFormatFlags.WordBreak);
        int h = Math.Max(36, sz.Height + 18);
        var n = new NoticeBar(msg) { Location = new Point(PX, _y), Size = new Size(PW, h) };
        Controls.Add(n);
        _y += h + 8;
    }

    private void AddPager(int pages)
    {
        int y = _y;
        var prev = Btn(T("store.pagePrev"), UiKind.Secondary, 32, "left");
        prev.Location = new Point(PX, y);
        prev.Enabled = _page > 1;
        prev.Click += (_, _) => { if (_page > 1) { _page--; _ = RunSearch(true); } };
        Controls.Add(prev);

        var info = Lbl(T("store.pageInfo", ("page", _page.ToString()), ("pages", pages.ToString())), 9.2f, false, Muted, prev.Right + 10, y, 130, 32);
        info.TextAlign = ContentAlignment.MiddleLeft;

        var next = Btn(T("store.pageNext"), UiKind.Secondary, 32, "right");
        next.Location = new Point(prev.Right + 148, y);
        next.Enabled = _page < pages;
        next.Click += (_, _) => { if (_page < pages) { _page++; _ = RunSearch(true); } };
        Controls.Add(next);

        var jump = new UiInput(T("store.pageJump"), 32, false, 110) { Location = new Point(next.Right + 18, y) };
        jump.Submitted += (_, _) =>
        {
            if (int.TryParse(jump.Value.Trim(), out var pg))
            {
                var target = Math.Clamp(pg, 1, pages);
                if (target != _page) { _page = target; _ = RunSearch(true); }
            }
        };
        Controls.Add(jump);
        var go = Btn(T("store.pageGo"), UiKind.Secondary, 32, "right");
        go.Location = new Point(jump.Right + 8, y);
        go.Click += (_, _) =>
        {
            if (int.TryParse(jump.Value.Trim(), out var pg))
            {
                var target = Math.Clamp(pg, 1, pages);
                if (target != _page) { _page = target; _ = RunSearch(true); }
            }
        };
        Controls.Add(go);
        _y = y + 32 + 14;
    }

    private void BuildZipCard()
    {
        var card = Card(PX, _y, PW, 112);
        card.Controls.Add(new Label { Text = T("store.zipTitle"), Font = Ui.F(10.6f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 14), Size = new Size(PW - 40, 22), UseMnemonic = false });
        card.Controls.Add(new Label { Text = T("store.zipHint"), Font = Ui.F(9f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 38), Size = new Size(PW - 40, 20), UseMnemonic = false });
        var imp = Btn(T("store.zipImport"), UiKind.Secondary, 34, "upload");
        imp.Location = new Point(20, 64);
        imp.Click += async (_, _) => await DoZipAsync("import-version-zip", null);
        card.Controls.Add(imp);
        var exp = Btn(T("store.zipExport"), UiKind.Secondary, 34, "download");
        exp.Location = new Point(imp.Right + 10, 64);
        exp.Click += async (_, _) => await DoZipAsync("export-version-zip", null);
        card.Controls.Add(exp);
        _y += 112 + 14;
    }

    // ------------------------------------------------------------------ 本地整合包导入（.mrpack / PCL 导入包 zip）

    private void BuildModpackImportCard()
    {
        var card = Card(PX, _y, PW, 106);
        card.Controls.Add(new Label { Text = T("store.modpackImportTitle"), Font = Ui.F(10.6f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 14), Size = new Size(PW - 40, 22), UseMnemonic = false });
        card.Controls.Add(new Label { Text = T("store.modpackImportHint"), Font = Ui.F(9f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 38), Size = new Size(PW - 40, 20), UseMnemonic = false });
        var pick = Btn(_modpackImporting ? T("store.modpackImporting") : T("store.modpackPick"), UiKind.Primary, 34, "upload");
        pick.Location = new Point(20, 62);
        pick.Enabled = !_modpackImporting;
        pick.Click += async (_, _) => await DoImportModpackFileAsync();
        card.Controls.Add(pick);
        _y += 106 + 12;
    }

    private async Task DoImportModpackFileAsync()
    {
        if (_modpackImporting) return;
        _modpackImporting = true;
        try
        {
            Rebuild();
            var resp = await Host.Bridge.RequestAsync("import-modpack-file", new { }, new[] { "modpack-done" }, 40 * 60 * 1000);
            if (resp.Bool("cancelled"))
            {
                Toast(T("store.modpackImportCancelled"), "info");
                return;
            }

            if (resp.Bool("ok"))
            {
                Toast(T("store.modpackImportDone", ("name", resp.Str("name", "")), ("version", resp.Str("versionId", ""))), "success");
            }
            else
            {
                Toast(T("store.modpackImportFailed") + "：" + resp.Str("error", resp.Str("message", "")), "error");
            }
        }
        catch (Exception ex)
        {
            Toast(T("store.modpackImportFailed") + "：" + ex.Message, "error");
        }
        finally
        {
            _modpackImporting = false;
            if (!IsDisposed)
            {
                try { BeginInvoke(new Action(() => { if (Visible) Rebuild(); })); } catch { }
            }
        }
    }

    private void BuildLocalMods()
    {
        _y += 4;
        var title = Lbl(T("store.localTitle") + "（" + _localFiles.Count + "）", 11f, true, TextC, PX, _y, 320, 28);
        var pick = Btn(T("store.localPick"), UiKind.Secondary, 34, "upload");
        pick.Location = new Point(PX + PW - pick.Width, _y - 2);
        pick.Click += (_, _) => PickLocalMod();
        Controls.Add(pick);
        _y += 30;
        var hint = Lbl(T("store.localHint"), 8.8f, false, Muted, PX, _y, PW, 20);
        _y += 24;
        if (!_localLoaded) { _ = LoadLocalAsync(); }
        _localView = new LocalView(this) { Location = new Point(PX, _y), Width = PW };
        _localView.SetFiles(_localFiles);
        Controls.Add(_localView);
        _y += _localView.Height + 12;
    }

    // ------------------------------------------------------------------ nested views

    private sealed class ResultsView : Control
    {
        private const int CardH = 104, Gap = 12;
        private readonly StorePage _p;
        private List<Hit> _hits = new();
        private readonly List<(Rectangle Rect, string Act, int Index)> _acts = new();
        private string _hoverAct = "";
        private int _hoverIndex = -1;

        public ResultsView(StorePage p)
        {
            _p = p;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            DoubleBuffered = true;
        }

        public void SetHits(List<Hit> hits)
        {
            _hits = hits;
            int rows = (_hits.Count + 1) / 2;
            Height = Math.Max(1, rows * (CardH + Gap) - Gap);
            Invalidate();
        }

        private int CardW => Math.Max(260, (Width - Gap) / 2);

        protected override void OnMouseMove(MouseEventArgs e)
        {
            string act = ""; int idx = -1;
            for (int i = _acts.Count - 1; i >= 0; i--)
            {
                if (_acts[i].Rect.Contains(e.Location)) { act = _acts[i].Act; idx = _acts[i].Index; break; }
            }
            if (act != _hoverAct || idx != _hoverIndex) { _hoverAct = act; _hoverIndex = idx; Cursor = act.Length > 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hoverAct = ""; _hoverIndex = -1; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                for (int i = _acts.Count - 1; i >= 0; i--)
                {
                    if (!_acts[i].Rect.Contains(e.Location)) continue;
                    var h = _hits[_acts[i].Index];
                    if (_acts[i].Act == "star") _p.ToggleFav(h);
                    else if (_acts[i].Act == "install") _p.InstallClicked(h);
                    break;
                }
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = ThemeManager.Pal;
            _acts.Clear();
            int cw = CardW;
            using var fTitle = Ui.F(10.4f, true);
            using var fSmall = Ui.F(8.4f);
            using var fDesc = Ui.F(8.8f);
            using var fMeta = Ui.F(8.2f);
            using var fBtn = Ui.F(9f, true);
            using var fIc = Ui.IconF(10f);
            using var fLetter = Ui.F(15f, true);
            using var fStar = Ui.IconF(12f);
            for (int i = 0; i < _hits.Count; i++)
            {
                var h = _hits[i];
                int col = i % 2, row = i / 2;
                int cx = col * (cw + Gap), cy = row * (CardH + Gap);
                var cardR = new RectangleF(cx + 0.5f, cy + 0.5f, cw - 1, CardH - 1);
                FillRound(g, cardR, p.Card, 14);
                StrokeRound(g, cardR, p.Border, 14, 1f);

                // 图标
                var icon = WebImages.Get(h.IconUrl);
                var ir = new RectangleF(cx + 16, cy + 16, 48, 48);
                if (icon is not null && icon.Width > 0)
                {
                    using var clip = Ui.Round(ir, 12);
                    var state = g.Save();
                    g.SetClip(clip);
                    AvatarPainter.DrawImageCover(g, icon, ir);
                    g.Restore(state);
                }
                else
                {
                    FillRound(g, ir, ThemeManager.Alpha(p.Accent, 40), 12);
                    var letter = h.Title.Length > 0 ? h.Title.Substring(0, 1).ToUpperInvariant() : "?";
                    Text(g, letter, fLetter, p.Accent, ir, StringAlignment.Center, StringAlignment.Center);
                }

                int tx = cx + 76;
                int tw = cw - 76 - 92;
                Text(g, h.Title, fTitle, p.Text, new RectangleF(tx, cy + 10, tw, 22), StringAlignment.Near, StringAlignment.Center);
                Text(g, h.Author.Length > 0 ? h.Author : "—", fSmall, p.Muted, new RectangleF(tx, cy + 32, tw, 18), StringAlignment.Near, StringAlignment.Center);
                Text(g, h.Description.Length > 0 ? h.Description : T("store.noDesc"), fDesc, p.Muted, new RectangleF(tx, cy + 52, tw, 20), StringAlignment.Near, StringAlignment.Center);
                var meta = "↓ " + FmtCount(h.Downloads);
                if (h.Categories.Count > 0) meta += "  ·  " + string.Join(" · ", h.Categories.Take(3));
                Text(g, meta, fMeta, p.Faint, new RectangleF(tx, cy + 76, tw, 18), StringAlignment.Near, StringAlignment.Center);

                // 星标
                var favKey = FavKeyFor(h);
                bool fav = App.IsFavorite(favKey);
                var starR = new Rectangle(cx + cw - 42, cy + 12, 28, 28);
                if (fav) FillRound(g, new RectangleF(starR.X, starR.Y, starR.Width, starR.Height), ThemeManager.Alpha(p.Accent, 22), 8);
                Text(g, fav ? Glyph("starFill") : Glyph("star"), fStar, fav ? p.Accent : p.Muted, new RectangleF(starR.X, starR.Y, starR.Width, starR.Height), StringAlignment.Center, StringAlignment.Center);
                _acts.Add((starR, "star", i));

                // 安装按钮
                bool busyThis = _p._busyId == h.ProjectId;
                bool blocked = (_p._busyId.Length > 0 && !busyThis) || App.InstallBusy || App.LoaderBusy || App.ModpackBusy;
                var btnR = new Rectangle(cx + cw - 92, cy + CardH - 40, 76, 28);
                bool hover = _hoverAct == "install" && _hoverIndex == i;
                Color bg = busyThis ? ThemeManager.Alpha(p.Accent, 40) : blocked ? p.CardAlt : hover ? p.Accent : ThemeManager.Alpha(p.Accent, 30);
                FillRound(g, new RectangleF(btnR.X, btnR.Y, btnR.Width, btnR.Height), bg, 8);
                var btnText = busyThis ? T("store.installing") : T("store.install");
                Text(g, btnText, fBtn, busyThis ? p.Accent : blocked ? p.Faint : (hover ? Color.White : p.Accent), new RectangleF(btnR.X, btnR.Y, btnR.Width, btnR.Height), StringAlignment.Center, StringAlignment.Center);
                _acts.Add((btnR, "install", i));
            }
        }
    }

    private void InstallClicked(Hit h)
    {
        if (_kind == "modpack") { _ = InstallModpackAsync(h); return; }
        string dirKind = _kind == "shader" ? "shaderpacks" : (_tab == "datapack" ? "datapacks" : "mods");
        _ = InstallFileAsync(h, dirKind);
    }

    private static string FmtCount(long n)
    {
        if (n >= 100_000_000) return (n / 100_000_000.0).ToString("0.#") + "亿";
        if (n >= 10_000) return (n / 10_000.0).ToString("0.#") + "万";
        return n.ToString();
    }

    private sealed class LocalView : Control
    {
        private const int RowH = 42;
        private readonly StorePage _p;
        private List<LocalFile> _files = new();
        private readonly List<(Rectangle Rect, int Index)> _stars = new();
        private int _hover = -1;

        public LocalView(StorePage p)
        {
            _p = p;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            DoubleBuffered = true;
        }

        public void SetFiles(List<LocalFile> files)
        {
            _files = files;
            Height = Math.Max(64, _files.Count * RowH + 12);
            Invalidate();
        }

        private int HitStar(Point pt)
        {
            foreach (var s in _stars) if (s.Rect.Contains(pt)) return s.Index;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var i = HitStar(e.Location);
            if (i != _hover) { _hover = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                var i = HitStar(e.Location);
                if (i >= 0 && i < _files.Count) _p.ToggleLocalFav(_files[i]);
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = ThemeManager.Pal;
            _stars.Clear();
            using var fTitle = Ui.F(9.6f, true);
            using var fSmall = Ui.F(8.4f);
            using var fStar = Ui.IconF(11.5f);
            using var fEmpty = Ui.F(9.2f);
            if (_files.Count == 0)
            {
                Text(g, T("store.localEmpty"), fEmpty, p.Muted, new RectangleF(0, 18, Width, 24), StringAlignment.Center, StringAlignment.Center);
                return;
            }
            for (int i = 0; i < _files.Count; i++)
            {
                var f = _files[i];
                int y = i * RowH + 2;
                var r = new RectangleF(1, y, Width - 2, RowH - 4);
                FillRound(g, r, p.Card, 10);
                StrokeRound(g, r, p.Border, 10, 1f);
                Text(g, f.Name, fTitle, p.Text, new RectangleF(16, y + 4, Width - 80, 20), StringAlignment.Near, StringAlignment.Center);
                var meta = (f.VersionId.Length > 0 ? f.VersionId : "全局") + "  ·  " + (f.Size >= 1024 * 1024 ? (f.Size / 1048576.0).ToString("0.0") + " MB" : Math.Max(1, f.Size / 1024) + " KB");
                Text(g, meta, fSmall, p.Muted, new RectangleF(16, y + 22, Width - 80, 16), StringAlignment.Near, StringAlignment.Center);
                var fav = App.IsFavorite(App.ItemKey(new FavItem { Type = "localmod", Path = f.Path }));
                var starR = new Rectangle(Width - 44, y + 5, 30, 30);
                if (_hover == i || fav) FillRound(g, new RectangleF(starR.X, starR.Y, starR.Width, starR.Height), ThemeManager.Alpha(p.Accent, 22), 8);
                Text(g, fav ? Glyph("starFill") : Glyph("star"), fStar, fav ? p.Accent : p.Muted, new RectangleF(starR.X, starR.Y, starR.Width, starR.Height), StringAlignment.Center, StringAlignment.Center);
                _stars.Add((starR, i));
            }
        }
    }

    private sealed class NoticeBar : Control
    {
        public NoticeBar(string msg)
        {
            Msg = msg;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            DoubleBuffered = true;
        }

        public string Msg { get; set; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = ThemeManager.Pal;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            FillRound(g, r, ThemeManager.Alpha(p.Accent, 18), 10);
            StrokeRound(g, r, ThemeManager.Alpha(p.Accent, 60), 10, 1f);
            using var fi = Ui.IconF(9.5f);
            using var fb = new SolidBrush(p.Accent);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(Glyph("info"), fi, fb, new RectangleF(12, 0, 22, Height), sf);
            using var f = Ui.F(9f);
            TextRenderer.DrawText(g, Msg, f, new Rectangle(40, 2, Width - 54, Height - 4), p.Accent, TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

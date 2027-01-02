using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static MChub.App.Ui;

namespace MChub.App.Pages;

/// <summary>原版游戏（原生）：版本清单、按主版本分组展开、分类 / 搜索、安装与进度。</summary>
public sealed class VanillaPage : PageBase
{
    private sealed class VEntry
    {
        public string Id = "";
        public string Type = "release";
        public string ReleaseTime = "";
        public string Cls = "release";
    }

    private sealed class GroupVm
    {
        public string Key = "";
        public string Title = "";
        public List<VEntry> Items = new();
        public int Total;
        public int Hidden;
        public bool Expanded;
        public bool HasInstalled;
    }

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly string[] Sources =
    {
        "https://launchermeta.mojang.com/mc/game/version_manifest.json",
        "https://bmclapi2.bangbang93.com/mc/game/version_manifest.json",
    };
    private static readonly HashSet<string> AprilVersions = new(StringComparer.OrdinalIgnoreCase)
    {
        "15w14a", "1.RV-Pre1", "20w14infinite", "3D Shareware v1.34", "22w13oneblockatatime", "23w13a_or_b", "24w14potato", "25w14craftmine",
    };
    private const int MaxRows = 300;

    private List<VEntry> _all = new();
    private bool _loading, _loaded;
    private string _error = "";
    private string _source = "";
    private string _filter = "all";
    private string _query = "";
    private string _selectedId = "";
    private readonly Dictionary<string, bool> _expanded = new();
    private readonly HashSet<string> _installed = new(StringComparer.OrdinalIgnoreCase);
    private List<GroupVm> _groups = new();
    private int _shown;
    private int _leftW = 620;
    private int _colTop;
    private VersionList? _list;
    private DetailView? _detail;
    private Label? _footLbl;

    public VanillaPage(IPageHost host) : base(host)
    {
        App.InstallChanged += OnInstallChanged;
        App.VersionsChanged += OnVersionsChanged;
        App.FavoritesChanged += OnFavChanged;
        App.SettingsChanged += OnLangChanged;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            App.InstallChanged -= OnInstallChanged;
            App.VersionsChanged -= OnVersionsChanged;
            App.FavoritesChanged -= OnFavChanged;
            App.SettingsChanged -= OnLangChanged;
        }
        base.Dispose(disposing);
    }

    private bool _alive => !IsDisposed && Visible;

    private void OnInstallChanged() { if (!IsDisposed && Visible) { _detail?.Invalidate(); } }
    private void OnFavChanged() { if (!IsDisposed && Visible) { _detail?.Invalidate(); } }
    private void OnLangChanged() { if (!IsDisposed && Visible) Rebuild(); }
    private void OnVersionsChanged()
    {
        if (IsDisposed) return;
        SyncInstalled();
        if (Visible) { _list?.Invalidate(); _detail?.Invalidate(); }
    }

    private void SyncInstalled()
    {
        _installed.Clear();
        foreach (var v in App.InstalledVersions) _installed.Add(v);
    }

    public override void OnShow(object? arg)
    {
        SyncInstalled();
        if (_selectedId.Length == 0 && App.Store.SelectedVersion.Length > 0) _selectedId = App.Store.SelectedVersion;
        Rebuild();
        if (!_loaded && !_loading) _ = LoadAsync(false);
        else if (_loaded) RefreshState();
    }

    // ------------------------------------------------------------------ data
    private static string Classify(string id, string type)
    {
        if (AprilVersions.Contains(id) || type == "april") return "april";
        if (type is "old_beta" or "old_alpha" or "old") return "old";
        if (type == "snapshot") return "snapshot";
        if (type == "release") return "release";
        return "other";
    }

    private static string TypeKey(string cls) => cls switch
    {
        "release" => "vanilla.typeRelease",
        "snapshot" => "vanilla.typeSnapshot",
        "april" => "vanilla.typeApril",
        "old" => "vanilla.typeOld",
        _ => "vanilla.typeOther",
    };

    private static (string Key, string Title) GroupInfo(VEntry v)
    {
        if (v.Cls == "april") return ("april", T("vanilla.groupApril"));
        if (v.Cls == "old") return ("old", T("vanilla.groupOld"));
        var m = Regex.Match(v.Id, @"^(\d+)\.(\d+)");
        if (m.Success) return ("r:" + m.Groups[1].Value + "." + m.Groups[2].Value, m.Groups[1].Value + "." + m.Groups[2].Value);
        var w = Regex.Match(v.Id, @"^(\d{2})w");
        if (w.Success) return ("s:" + w.Groups[1].Value + "w", "20" + w.Groups[1].Value + " " + T("vanilla.groupSnapshots"));
        if (v.Cls == "snapshot") return ("s:other", T("vanilla.groupSnapshots"));
        return ("other", T("vanilla.groupOther"));
    }

    private List<VEntry> FilteredList()
    {
        var q = _query.Trim().ToLowerInvariant();
        var res = new List<VEntry>();
        foreach (var v in _all)
        {
            if (_filter == "release" && v.Cls != "release") continue;
            if (_filter == "snapshot" && v.Cls != "snapshot") continue;
            if (_filter == "april" && v.Cls != "april") continue;
            if (_filter == "old" && v.Cls != "old") continue;
            if (q.Length > 0 && !v.Id.ToLowerInvariant().Contains(q)) continue;
            res.Add(v);
        }
        return res;
    }

    private bool IsExpanded(GroupVm g)
    {
        if (_query.Trim().Length > 0) return true;
        if (_expanded.TryGetValue(g.Key, out var b)) return b;
        return g.HasInstalled || g.Items.Any(x => x.Id == _selectedId);
    }

    private List<GroupVm> BuildGroups(out int shown)
    {
        var map = new Dictionary<string, GroupVm>();
        var order = new List<GroupVm>();
        foreach (var v in FilteredList())
        {
            var (key, title) = GroupInfo(v);
            if (!map.TryGetValue(key, out var g))
            {
                g = new GroupVm { Key = key, Title = title };
                map[key] = g;
                order.Add(g);
            }
            g.Items.Add(v);
            g.Total = g.Items.Count;
            if (_installed.Contains(v.Id)) g.HasInstalled = true;
        }
        int budget = MaxRows;
        shown = 0;
        foreach (var g in order)
        {
            g.Expanded = IsExpanded(g);
            if (!g.Expanded) { g.Hidden = 0; continue; }
            var take = Math.Min(g.Items.Count, Math.Max(0, budget));
            g.Hidden = g.Items.Count - take;
            g.Items = g.Items.Take(take).ToList();
            budget -= take;
            shown += take;
        }
        return order;
    }

    private async Task LoadAsync(bool force)
    {
        if (_loading) return;
        _loading = true;
        _error = "";
        if (force || !_loaded) { _loaded = false; if (_alive) Rebuild(); }
        var (ok, list, source, error) = await FetchAsync();
        _loading = false;
        if (IsDisposed) return;
        if (ok && list.Count > 0)
        {
            _all = list;
            _source = source;
            _loaded = true;
            _error = "";
            PickDefault();
        }
        else
        {
            _loaded = false;
            _error = T("vanilla.manifestFailed") + (error.Length > 0 ? "（" + error + "）" : "");
        }
        if (_alive) Rebuild();
    }

    private void PickDefault()
    {
        if (_selectedId.Length > 0 && _all.Any(v => v.Id == _selectedId)) return;
        var installed = _installed.Count > 0 ? _installed : new HashSet<string>(App.InstalledVersions, StringComparer.OrdinalIgnoreCase);
        var pick = _all.FirstOrDefault(v => installed.Contains(v.Id)) ?? _all.FirstOrDefault(v => v.Cls == "release") ?? _all.FirstOrDefault();
        _selectedId = pick?.Id ?? "";
    }

    private static async Task<(bool ok, List<VEntry> list, string source, string error)> FetchAsync()
    {
        var last = "";
        foreach (var url in Sources)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(13));
                using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                if (!resp.IsSuccessStatusCode) { last = "HTTP " + (int)resp.StatusCode; continue; }
                await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token);
                var root = doc.RootElement;
                var list = new List<VEntry>();
                if (root.TryGetProperty("versions", out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in arr.EnumerateArray())
                    {
                        if (el.ValueKind != JsonValueKind.Object) continue;
                        var id = el.TryGetProperty("id", out var idEl) ? (idEl.GetString() ?? "") : "";
                        if (id.Length == 0) continue;
                        var type = el.TryGetProperty("type", out var tEl) ? (tEl.GetString() ?? "release") : "release";
                        var time = el.TryGetProperty("releaseTime", out var rEl) ? (rEl.GetString() ?? "") : "";
                        list.Add(new VEntry { Id = id, Type = type, ReleaseTime = time, Cls = Classify(id, type) });
                    }
                }
                if (list.Count == 0) { last = "bad manifest"; continue; }
                return (true, list, url, "");
            }
            catch (Exception ex) { last = ex.Message; }
        }
        return (false, new List<VEntry>(), "", last);
    }

    // ------------------------------------------------------------------ interactions
    private void ToggleGroup(string key)
    {
        var g = _groups.FirstOrDefault(x => x.Key == key);
        if (g is null) return;
        _expanded[key] = !g.Expanded;
        RefreshState();
    }

    private void SelectVersion(string id)
    {
        _selectedId = id;
        var v = _all.FirstOrDefault(x => x.Id == id);
        if (v is not null) _expanded[GroupInfo(v).Key] = true;
        App.Store.SelectedVersion = id;
        App.SaveLocal();
        RefreshState();
        _detail?.Invalidate();
    }

    private async void InstallOrCancel()
    {
        var id = _selectedId;
        if (id.Length == 0) return;
        if (App.InstallBusy)
        {
            if (App.InstallVersion == id)
            {
                if (!Host.Confirm(T("vanilla.cancelTitle"), T("vanilla.cancelSub", ("version", id)), T("vanilla.cancelInstall"), true)) return;
                try { await Host.Bridge.RequestAsync("cancel-install", new { }, null, 8000); } catch { }
            }
            else Toast(T("vanilla.busyToast"), "warn");
            return;
        }
        try
        {
            await Host.Bridge.RequestAsync("install", new { versionId = id, speedLimitKb = App.Store.Settings.DownloadSpeedLimitKb }, null, 600000);
        }
        catch (Exception ex)
        {
            Toast(T("vanilla.installFailed") + "：" + ex.Message, "error");
        }
    }

    private void ToggleFav(string id)
    {
        var v = _all.FirstOrDefault(x => x.Id == id);
        var added = App.ToggleFavorite(new FavItem { Type = "version", Id = id, Title = id, Subtitle = v is not null ? TypeLabel(v.Cls) : "" });
        Toast(added ? T("store.favAdded") : T("store.favRemoved"), "success");
        _detail?.Invalidate();
    }

    private static string TypeLabel(string cls) => T(TypeKey(cls));

    // ------------------------------------------------------------------ layout
    protected override void Build()
    {
        SyncInstalled();
        var w = PW;
        _y = Head(T("nav.vanillaEyebrow"), T("nav.vanilla"), T("vanilla.sub")) + 2;

        var manage = Btn(T("vanilla.manage"), UiKind.Secondary, 34, "folder");
        manage.Location = new Point(PX, _y);
        manage.Click += (_, _) => Host.Navigate("download/versions");
        Controls.Add(manage);
        var refresh = Btn(T("common.refresh"), UiKind.Ghost, 34, "refresh");
        refresh.Location = new Point(manage.Right + 8, _y);
        refresh.Click += (_, _) => { if (!_loading) _ = LoadAsync(true); };
        Controls.Add(refresh);
        var quick = Btn("快速安装", UiKind.Primary, 34, "bolt");
        quick.Location = new Point(refresh.Right + 8, _y);
        quick.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = "https://www.mcmod.cn/class/", UseShellExecute = true });
                Toast("已打开 MC 百科模组页（mcmod.cn）；选好模组后可到「MOD / 数据包」一键安装。", "success");
            }
            catch (Exception ex) { Toast("打开失败：" + ex.Message, "error"); }
        };
        Controls.Add(quick);
        _y += 34 + 12;

        int rightW = 320, gap = 16;
        int leftW = Math.Max(380, w - rightW - gap);
        _leftW = leftW;

        // category tabs
        var cats = new (string Id, string Key)[] { ("all", "vanilla.catAll"), ("release", "vanilla.catRelease"), ("snapshot", "vanilla.catSnapshot"), ("april", "vanilla.catApril"), ("old", "vanilla.catOld") };
        int cx = PX;
        foreach (var (id, key) in cats)
        {
            var b = Btn(T(key), _filter == id ? UiKind.Primary : UiKind.Ghost, 32);
            b.Location = new Point(cx, _y);
            var cid = id;
            b.Click += (_, _) => { if (_filter == cid) return; _filter = cid; Rebuild(); };
            Controls.Add(b);
            cx += b.Width + 6;
        }
        _y += 32 + 10;

        // search box
        var search = new UiInput(T("vanilla.searchPlaceholder"), 36, false, leftW) { Location = new Point(PX, _y), Size = new Size(leftW, 36), Value = _query };
        search.ValueChanged += (_, _) => { var q = search.Value ?? ""; if (q == _query) return; _query = q; RefreshState(); };
        Controls.Add(search);
        _y += 36 + 12;

        _colTop = _y;

        if (!_loaded)
        {
            var c = Card(PX, _colTop, leftW, 180);
            c.Paint += (_, e) =>
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                var p = ThemeManager.Pal;
                if (_loading)
                {
                    Text(g, T("vanilla.loading"), F(12f, true), p.Text, new RectangleF(0, 56, c.Width, 28), StringAlignment.Center);
                    Text(g, T("vanilla.loadingSub"), F(9.4f), p.Muted, new RectangleF(0, 88, c.Width, 24), StringAlignment.Center);
                }
                else
                {
                    Text(g, T("vanilla.loadFailed"), F(12f, true), p.Text, new RectangleF(0, 52, c.Width, 28), StringAlignment.Center);
                    Text(g, _error, F(9.4f), p.Muted, new RectangleF(20, 86, c.Width - 40, 44), StringAlignment.Center, StringAlignment.Center, wrap: true, ellipsis: false);
                }
            };
            var retry = Btn(T("vanilla.reload"), UiKind.Primary, 36, "refresh", 120);
            retry.Location = new Point(PX + leftW / 2 - retry.Width / 2, _colTop + 128);
            retry.Click += (_, _) => { if (!_loading) _ = LoadAsync(true); };
            Controls.Add(retry);
            _y = _colTop + 180 + 20;
            SetContentHeight(_y);
            return;
        }

        _list = new VersionList(this) { Location = new Point(PX, _colTop), Width = leftW, Height = 100 };
        Controls.Add(_list);
        _detail = new DetailView(this) { Location = new Point(PX + leftW + gap, _colTop), Width = rightW, Height = 420 };
        Controls.Add(_detail);
        _footLbl = new Label { Font = F(8.8f), ForeColor = Muted, BackColor = Color.Transparent, AutoSize = false, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
        Controls.Add(_footLbl);

        RefreshState();
    }

    /// <summary>只重算分组 / 尺寸 / 页脚，不重建整页（保留滚动与焦点）。</summary>
    private void RefreshState()
    {
        if (!_loaded) return;
        SyncInstalled();
        _groups = BuildGroups(out _shown);
        int totalH = 8;
        foreach (var g in _groups)
        {
            totalH += 50;
            if (g.Expanded)
            {
                totalH += g.Items.Count * 52;
                if (g.Hidden > 0) totalH += 30;
            }
            totalH += 6;
        }
        totalH += 6;
        if (_list is not null)
        {
            _list.Height = totalH;
            _list.Invalidate();
        }
        if (_footLbl is not null)
        {
            var visible = FilteredList();
            string text = T("vanilla.footCount", ("count", _shown.ToString()), ("total", _all.Count.ToString()));
            if (visible.Count > MaxRows) text += " · " + T("vanilla.footLimit", ("n", MaxRows.ToString()));
            if (_source.Length > 0) text += " · " + (_source.Contains("bmclapi") ? T("vanilla.sourceMirror") : T("vanilla.sourceOfficial"));
            _footLbl.Text = text;
            _footLbl.Location = new Point(PX, _colTop + totalH + 8);
            _footLbl.Size = new Size(_leftW - 130, 24);
        }
        var bottom = Math.Max(_colTop + totalH + 44, _colTop + 420 + 16);
        SetContentHeight(bottom + 20);
    }

    // ------------------------------------------------------------------ list control
    private sealed class VersionList : Control
    {
        private readonly VanillaPage _p;
        private readonly List<(Rectangle Rect, string Kind, string Key)> _hits = new();
        private string _hoverKind = "", _hoverKey = "";

        public VersionList(VanillaPage p)
        {
            _p = p;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Default;
            DoubleBuffered = true;
        }

        private string HitAt(Point pt)
        {
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                if (_hits[i].Rect.Contains(pt)) return _hits[i].Kind + "|" + _hits[i].Key;
            }
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var id = HitAt(e.Location);
            var kind = id.Length > 0 ? id.Substring(0, id.IndexOf('|')) : "";
            var key = id.Length > 0 ? id.Substring(id.IndexOf('|') + 1) : "";
            if (kind != _hoverKind || key != _hoverKey)
            {
                _hoverKind = kind; _hoverKey = key;
                Cursor = kind.Length > 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverKind.Length > 0 || _hoverKey.Length > 0) { _hoverKind = ""; _hoverKey = ""; Invalidate(); }
            Cursor = Cursors.Default;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                for (int i = _hits.Count - 1; i >= 0; i--)
                {
                    if (!_hits[i].Rect.Contains(e.Location)) continue;
                    if (_hits[i].Kind == "group") _p.ToggleGroup(_hits[i].Key);
                    else if (_hits[i].Kind == "item") _p.SelectVersion(_hits[i].Key);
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
            var pg = _p;
            _hits.Clear();
            if (pg._groups.Count == 0)
            {
                using var f0 = F(10f, true);
                using var f1 = F(9.2f);
                Text(g, T("vanilla.noMatch"), f0, p.Text, new RectangleF(0, 40, Width, 24), StringAlignment.Center);
                Text(g, T("vanilla.noMatchSub"), f1, p.Muted, new RectangleF(0, 68, Width, 22), StringAlignment.Center);
                return;
            }

            using var fTitle = F(10.4f, true);
            using var fSmall = F(8.4f);
            using var fChip = F(8.1f, true);
            using var fIc = Ui.IconF(8.5f);
            int y = 4;
            foreach (var grp in pg._groups)
            {
                var hr = new Rectangle(0, y, Width, 46);
                bool hov = _hoverKind == "group" && _hoverKey == grp.Key;
                FillRound(g, new RectangleF(hr.X + 1, hr.Y + 2, hr.Width - 2, hr.Height - 4), hov ? p.CardAlt : p.Card, 12);
                StrokeRound(g, new RectangleF(hr.X + 1.5f, hr.Y + 2.5f, hr.Width - 3, hr.Height - 5), p.Border, 12, 1f);
                Text(g, Glyph(grp.Expanded ? "down" : "right"), fIc, p.Muted, new RectangleF(14, y, 18, 46), StringAlignment.Center, StringAlignment.Center);
                Text(g, grp.Title, fTitle, p.Text, new RectangleF(40, y, Width - 160, 46), StringAlignment.Near, StringAlignment.Center);
                var tw = TextRenderer.MeasureText(grp.Title, fTitle).Width;
                var cw = TextRenderer.MeasureText(grp.Total.ToString(), fChip).Width + 16;
                var cr = new RectangleF(40 + tw + 10, y + 13, cw, 20);
                FillRound(g, cr, p.CardAlt, 10);
                Text(g, grp.Total.ToString(), fChip, p.Muted, cr, StringAlignment.Center, StringAlignment.Center);
                if (grp.HasInstalled)
                {
                    var lbl = T("vanilla.installed");
                    var iw = TextRenderer.MeasureText(lbl, fChip).Width + 16;
                    var ir = new RectangleF(Width - iw - 16, y + 13, iw, 20);
                    FillRound(g, ir, ThemeManager.Alpha(p.Success, 26), 10);
                    Text(g, lbl, fChip, p.Success, ir, StringAlignment.Center, StringAlignment.Center);
                }
                _hits.Add((hr, "group", grp.Key));
                y += 46;

                if (grp.Expanded)
                {
                    foreach (var it in grp.Items)
                    {
                        var ir = new Rectangle(8, y, Width - 16, 50);
                        bool sel = it.Id == pg._selectedId;
                        bool ih = _hoverKind == "item" && _hoverKey == it.Id;
                        if (sel)
                        {
                            FillRound(g, new RectangleF(ir.X, ir.Y + 1, ir.Width, ir.Height - 2), ThemeManager.Alpha(p.Accent, 22), 10);
                            StrokeRound(g, new RectangleF(ir.X + 0.5f, ir.Y + 1.5f, ir.Width - 1, ir.Height - 3), p.Accent, 10, 1.2f);
                        }
                        else if (ih) FillRound(g, new RectangleF(ir.X, ir.Y + 1, ir.Width, ir.Height - 2), p.CardAlt, 10);

                        Text(g, it.Id, fTitle, p.Text, new RectangleF(24, y + 3, Width - 150, 24), StringAlignment.Near, StringAlignment.Center);
                        var date = it.ReleaseTime.Length >= 10 ? it.ReleaseTime.Substring(0, 10) : it.ReleaseTime;
                        Text(g, date, fSmall, p.Muted, new RectangleF(24, y + 25, Width - 150, 18), StringAlignment.Near, StringAlignment.Center);
                        var label = TypeLabel(it.Cls);
                        var chw = TextRenderer.MeasureText(label, fChip).Width + 18;
                        var chr = new RectangleF(Width - chw - 18, y + 14, chw, 21);
                        FillRound(g, chr, sel ? p.Accent : p.CardAlt, 11);
                        Text(g, label, fChip, sel ? Color.White : p.Muted, chr, StringAlignment.Center, StringAlignment.Center);
                        if (pg._installed.Contains(it.Id))
                        {
                            var d = new RectangleF(chr.X - 14, chr.Y + 7, 7, 7);
                            FillRound(g, d, p.Success, 4);
                        }
                        _hits.Add((ir, "item", it.Id));
                        y += 52;
                    }
                    if (grp.Hidden > 0)
                    {
                        Text(g, T("vanilla.groupMore", ("more", grp.Hidden.ToString())), fSmall, p.Accent, new RectangleF(24, y + 2, Width - 40, 24), StringAlignment.Near, StringAlignment.Center);
                        y += 30;
                    }
                }
                y += 6;
            }
        }
    }

    // ------------------------------------------------------------------ detail / progress
    private sealed class DetailView : Control
    {
        private readonly VanillaPage _p;
        private Rectangle _favRect, _installRect;

        public DetailView(VanillaPage p)
        {
            _p = p;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            DoubleBuffered = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool over = _favRect.Contains(e.Location) || _installRect.Contains(e.Location);
            Cursor = over ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { Cursor = Cursors.Default; base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (_favRect.Contains(e.Location)) _p.ToggleFav(_p._selectedId);
                else if (_installRect.Contains(e.Location)) _p.InstallOrCancel();
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = ThemeManager.Pal;
            var pg = _p;
            int W = Width, H = Height;
            FillRound(g, new RectangleF(0, 0, W - 1, H - 1), p.Card, 14);
            StrokeRound(g, new RectangleF(0.5f, 0.5f, W - 2, H - 2), p.Border, 14, 1f);

            var v = pg._all.FirstOrDefault(x => x.Id == pg._selectedId);
            using var fEyebrow = F(8.4f, true);
            using var fId = F(17f, true);
            using var fRow = F(9.2f);
            using var fSmall = F(8.6f);
            using var fChip = F(8.1f, true);
            using var fBtn = F(9.8f, true);
            using var fIc = Ui.IconF(9f);

            if (v is null)
            {
                Text(g, T("vanilla.selectFirst"), fRow, p.Muted, new RectangleF(20, 40, W - 40, 24), StringAlignment.Center);
                _favRect = Rectangle.Empty; _installRect = Rectangle.Empty;
                return;
            }

            int x = 20, cw = W - 40;
            Text(g, T("vanilla.selected"), fEyebrow, p.Accent, new RectangleF(x, 16, cw, 18), StringAlignment.Near, StringAlignment.Center);
            Text(g, v.Id, fId, p.Text, new RectangleF(x, 36, cw, 34), StringAlignment.Near, StringAlignment.Center);

            // chips
            int cx = x, cy = 76;
            var clsLabel = TypeLabel(v.Cls);
            var c1w = TextRenderer.MeasureText(clsLabel, fChip).Width + 18;
            var c1 = new RectangleF(cx, cy, c1w, 22);
            FillRound(g, c1, p.CardAlt, 11);
            Text(g, clsLabel, fChip, p.Muted, c1, StringAlignment.Center, StringAlignment.Center);
            var inst = pg._installed.Contains(v.Id);
            var instLabel = inst ? T("vanilla.installed") : T("vanilla.notInstalled");
            var c2w = TextRenderer.MeasureText(instLabel, fChip).Width + 18;
            var c2 = new RectangleF(cx + c1w + 8, cy, c2w, 22);
            FillRound(g, c2, inst ? ThemeManager.Alpha(p.Success, 26) : p.CardAlt, 11);
            Text(g, instLabel, fChip, inst ? p.Success : p.Muted, c2, StringAlignment.Center, StringAlignment.Center);

            // info rows
            int ry = 112;
            void Row(string label, string value)
            {
                Text(g, label, fSmall, p.Muted, new RectangleF(x, ry, cw / 2, 24), StringAlignment.Near, StringAlignment.Center);
                Text(g, value, fRow, p.Text, new RectangleF(x + cw / 2, ry, cw / 2, 24), StringAlignment.Far, StringAlignment.Center);
                var ly = ry + 27;
                using var pen = new Pen(p.Border, 1f);
                g.DrawLine(pen, x, ly, x + cw, ly);
                ry += 30;
            }
            Row(T("vanilla.idLabel"), v.Id);
            Row(T("vanilla.releaseDate"), v.ReleaseTime.Length >= 10 ? v.ReleaseTime.Substring(0, 10) : v.ReleaseTime);
            Row(T("vanilla.versionType"), clsLabel);

            // favorite pill
            var favKey = "version:" + v.Id;
            bool fav = App.IsFavorite(favKey);
            _favRect = new Rectangle(x, ry + 6, cw, 34);
            var fr = new RectangleF(_favRect.X, _favRect.Y, _favRect.Width, _favRect.Height);
            FillRound(g, fr, fav ? ThemeManager.Alpha(p.Accent, 22) : p.CardAlt, 10);
            using (var fIcon = Ui.IconF(9.5f))
                Text(g, Glyph(fav ? "starFill" : "star"), fIcon, fav ? p.Accent : p.Muted, new RectangleF(fr.X + 16, fr.Y, 20, fr.Height), StringAlignment.Center, StringAlignment.Center);
            Text(g, fav ? T("store.favRemove") : T("store.fav"), fRow, fav ? p.Accent : p.Text, new RectangleF(fr.X + 42, fr.Y, fr.Width - 52, fr.Height), StringAlignment.Near, StringAlignment.Center);

            // install / cancel button
            bool busy = App.InstallBusy;
            bool mine = busy && App.InstallVersion == v.Id;
            string btnText;
            bool enabled;
            if (mine) { btnText = T("vanilla.cancelInstall"); enabled = true; }
            else if (busy) { btnText = T("vanilla.installingOther", ("version", App.InstallVersion)); enabled = false; }
            else if (inst) { btnText = T("vanilla.installed"); enabled = false; }
            else { btnText = T("vanilla.installLocal"); enabled = true; }
            var by = ry + 48;
            _installRect = new Rectangle(x, by, cw, 42);
            var br = new RectangleF(_installRect.X, _installRect.Y, _installRect.Width, _installRect.Height);
            if (mine) FillRound(g, br, ThemeManager.Alpha(p.Danger, 26), 11);
            else if (enabled) FillRoundGrad(g, br, p.Accent, p.Accent2, 11);
            else FillRound(g, br, p.CardAlt, 11);
            using (var fBi = Ui.IconF(10.5f))
            {
                var c = enabled || mine ? Color.White : p.Faint;
                if (mine) c = p.Danger;
                if (enabled || mine) Text(g, Glyph(mine ? "stop" : "download"), fBi, c, new RectangleF(br.X + 26, br.Y, 20, br.Height), StringAlignment.Center, StringAlignment.Center);
                Text(g, btnText, fBtn, c, br, StringAlignment.Center, StringAlignment.Center);
            }

            // progress / hint
            int py = by + 42 + 12;
            using var fProg = F(8.6f);
            if (busy && (mine || App.InstallVersion.Length == 0))
            {
                var frac = Math.Clamp(App.InstallFraction, 0, 1);
                var bar = new RectangleF(x, py, cw, 8);
                FillRound(g, bar, p.CardAlt, 4);
                if (frac > 0.005f) FillRoundGrad(g, new RectangleF(x, py, Math.Max(8, (float)(cw * frac)), 8), p.Accent, p.Accent2, 4);
                var t = App.InstallMessage.Length > 0 ? App.InstallMessage : (App.InstallPhase.Length > 0 ? App.InstallPhase : T("vanilla.preparing"));
                Text(g, t, fProg, p.Muted, new RectangleF(x, py + 14, cw - 44, 20), StringAlignment.Near, StringAlignment.Center);
                Text(g, ((int)Math.Round(frac * 100)) + "%", fProg, p.Accent, new RectangleF(x + cw - 44, py + 14, 44, 20), StringAlignment.Far, StringAlignment.Center);
                py += 42;
            }
            else if (App.InstallError.Length > 0 && App.InstallDone && !busy && mine)
            {
                Text(g, T("vanilla.installFailed") + "：" + App.InstallError, fProg, p.Danger, new RectangleF(x, py, cw, 36), StringAlignment.Near, StringAlignment.Center, wrap: true, ellipsis: false);
                py += 44;
            }
            else
            {
                Text(g, T("vanilla.idleHint"), fProg, p.Muted, new RectangleF(x, py, cw, 20), StringAlignment.Near, StringAlignment.Center);
                py += 24;
                Text(g, "· " + T("vanilla.idlePoint1"), fProg, p.Muted, new RectangleF(x, py, cw, 20), StringAlignment.Near, StringAlignment.Center);
                py += 22;
                Text(g, "· " + T("vanilla.idlePoint2"), fProg, p.Muted, new RectangleF(x, py, cw, 20), StringAlignment.Near, StringAlignment.Center);
                py += 22;
                Text(g, "· " + T("vanilla.idlePoint3"), fProg, p.Muted, new RectangleF(x, py, cw, 20), StringAlignment.Near, StringAlignment.Center);
                py += 22;
            }
        }
    }
}

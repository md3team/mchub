using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text.Json;
using static MChub.App.Ui;

namespace MChub.App.Pages;

/// <summary>版本管理（原生）：已安装版本、注入器安装（Fabric / Forge / NeoForge）、启动版本、ZIP 导入导出。</summary>
public sealed class VersionsPage : PageBase
{
    private sealed class VerInfo
    {
        public string Id = "";
        public string Type = "";
        public string Loader = "";
        public string RawType = "";
        public DateTime LastWrite;
    }

    private readonly List<VerInfo> _list = new();
    private bool _loading, _loaded;
    private string _error = "";
    private string _selectedId = "";
    private string _inherits = "";
    private string _busyVersion = "";
    private bool _zipBusy;

    public VersionsPage(IPageHost host) : base(host)
    {
        App.InstallChanged += OnInstallChanged;
        App.VersionsChanged += OnVersionsChanged;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            App.InstallChanged -= OnInstallChanged;
            App.VersionsChanged -= OnVersionsChanged;
        }
        base.Dispose(disposing);
    }

    private void OnInstallChanged() { if (!IsDisposed && Visible) { _detail?.Invalidate(); } }
    private void OnVersionsChanged() { if (!IsDisposed && Visible) { _ = LoadAsync(false); } }

    private Detail? _detail;

    public override void OnShow(object? arg)
    {
        if (App.Store.SelectedVersion.Length > 0) _selectedId = App.Store.SelectedVersion;
        Rebuild();
        _ = LoadAsync(true);
    }

    private sealed class ListReply
    {
        public List<VerInfo> Versions = new();
    }

    private async Task<ListReply> FetchAsync()
    {
        var res = new ListReply();
        try
        {
            var resp = await Host.Bridge.RequestAsync("list-versions", null, null, 15000);
            var arr = resp.Arr("versions");
            foreach (var v in arr)
            {
                string id, type = "", loader = "", rawType = "";
                if (v.ValueKind == JsonValueKind.String) { id = v.GetString() ?? ""; }
                else
                {
                    id = v.Str("id");
                    type = v.Str("type");
                    loader = v.Str("loader");
                    rawType = v.Str("rawType");
                }
                if (id.Length == 0) continue;
                res.Versions.Add(new VerInfo { Id = id, Type = type, Loader = loader, RawType = rawType });
            }
            // 最近修改时间排序可省略：保持桥返回顺序
        }
        catch { }
        return res;
    }

    private async Task LoadAsync(bool rebuild)
    {
        if (_loading) return;
        _loading = true;
        if (rebuild) Rebuild();
        var reply = await FetchAsync();
        _loading = false;
        if (IsDisposed) return;
        _list.Clear();
        _list.AddRange(reply.Versions);
        _loaded = true;
        _error = "";
        if (_selectedId.Length == 0 || !_list.Any(v => v.Id == _selectedId))
        {
            _selectedId = _list.FirstOrDefault(v => v.Id == App.Store.SelectedVersion)?.Id ?? _list.FirstOrDefault()?.Id ?? "";
        }
        LoadInherits();
        if (Visible) Rebuild();
    }

    private void LoadInherits()
    {
        _inherits = "";
        if (_selectedId.Length == 0) return;
        try
        {
            var dir = Path.Combine(App.Config.ResolveMinecraftDir(), "versions", _selectedId);
            var json = Path.Combine(dir, _selectedId + ".json");
            if (File.Exists(json))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(json));
                if (doc.RootElement.TryGetProperty("inheritsFrom", out var inh) && inh.ValueKind == JsonValueKind.String) _inherits = inh.GetString() ?? "";
            }
        }
        catch { }
    }

    private void Select(string id)
    {
        if (_selectedId == id) return;
        _selectedId = id;
        LoadInherits();
        RefreshControls();
    }

    private UiCard? _card;
    private Label? _launchLbl;

    private void RefreshControls()
    {
        if (!_loaded || IsDisposed) return;
        _detail?.Invalidate();
        if (_launchLbl is not null) _launchLbl.Text = _selectedId.Length > 0 && App.Store.SelectedVersion == _selectedId ? T("versions.isLaunchVersion") : "";
    }

    protected override void Build()
    {
        var w = PW;
        _y = Head(T("nav.versionsEyebrow"), T("nav.versions"), T("versions.sub")) + 2;

        var refresh = Btn(T("versions.refreshList"), UiKind.Secondary, 34, "refresh");
        refresh.Location = new Point(PX, _y);
        refresh.Click += (_, _) => { if (!_loading) _ = LoadAsync(false); };
        Controls.Add(refresh);
        var import = Btn(T("store.zipImport"), UiKind.Secondary, 34, "upload");
        import.Location = new Point(refresh.Right + 8, _y);
        import.Click += async (_, _) => { await DoZipAsync("import-version-zip", null); };
        Controls.Add(import);
        var export = Btn(T("store.zipExport"), UiKind.Secondary, 34, "download");
        export.Location = new Point(import.Right + 8, _y);
        export.Click += async (_, _) =>
        {
            if (_selectedId.Length == 0) { Toast(T("store.zipExportPick"), "warn"); return; }
            await DoZipAsync("export-version-zip", _selectedId);
        };
        Controls.Add(export);
        _y += 34 + 14;

        if (!_loaded || _list.Count == 0)
        {
            var h = 190;
            var c = Card(PX, _y, w, h);
            c.Paint += (_, e) =>
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                var p = ThemeManager.Pal;
                if (!_loaded)
                {
                    Text(g, T("versions.loading"), F(11f, true), p.Text, new RectangleF(0, 52, c.Width, 26), StringAlignment.Center);
                }
                else
                {
                    Text(g, T("versions.emptyTitle"), F(13f, true), p.Text, new RectangleF(0, 46, c.Width, 30), StringAlignment.Center);
                    Text(g, T("versions.emptySub"), F(9.4f), p.Muted, new RectangleF(0, 80, c.Width, 24), StringAlignment.Center);
                }
            };
            if (_loaded)
            {
                var go = Btn(T("versions.getVanilla"), UiKind.Primary, 38, "download", 160);
                go.Location = new Point(PX + w / 2 - go.Width / 2, _y + 130);
                go.Click += (_, _) => Host.Navigate("download/vanilla");
                Controls.Add(go);
            }
            _y += h + 18;
            _detail = null;
            SetContentHeight(_y);
            return;
        }

        int rightW = 360, gap = 16;
        int leftW = Math.Max(360, w - rightW - gap);
        var list = new VerList(this) { Location = new Point(PX, _y), Width = leftW, Height = Math.Max(120, _list.Count * 58 + 12) };
        Controls.Add(list);

        _detail = new Detail(this) { Location = new Point(PX + leftW + gap, _y), Width = rightW, Height = 470 };
        Controls.Add(_detail);

        int bottom = _y + Math.Max(list.Height, 470) + 16;
        SetContentHeight(bottom);
    }

    private async Task DoZipAsync(string cmd, string? versionId)
    {
        if (_zipBusy) return;
        _zipBusy = true;
        try
        {
            if (cmd == "import-version-zip") Toast(T("store.zipImporting"), "info");
            else Toast(T("store.zipExporting"), "info");
            if (cmd == "export-version-zip") await Host.Bridge.RequestAsync(cmd, new { versionId = versionId ?? _selectedId }, null, 600000);
            else await Host.Bridge.RequestAsync(cmd, new { }, null, 600000);
        }
        catch (Exception ex) { Toast(T("store.zipFailed") + "：" + ex.Message, "error"); }
        finally { _zipBusy = false; }
    }

    private async void InstallLoader(string loader)
    {
        if (_selectedId.Length == 0) return;
        if (App.LoaderBusy) { Toast(T("versions.loaderBusy"), "warn"); return; }
        if (App.InstallBusy) { Toast(T("store.busy"), "warn"); return; }
        try { await Host.Bridge.RequestAsync("install-loader", new { versionId = _selectedId, loader }, null, 900000); }
        catch (Exception ex) { Toast(T("versions.loaderFailed") + "：" + ex.Message, "error"); }
    }

    private void SetLaunch(string id)
    {
        App.Store.SelectedVersion = id;
        App.SaveLocal();
        App.RaiseSettings();
        Toast(T("versions.launchSelected", ("version", id)), "success");
    }

    // ------------------------------------------------------------------ list
    private sealed class VerList : Control
    {
        private readonly VersionsPage _p;
        private readonly List<(Rectangle Rect, string Id)> _hits = new();
        private string _hoverId = "";

        public VerList(VersionsPage p)
        {
            _p = p;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            DoubleBuffered = true;
            Cursor = Cursors.Default;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            string id = "";
            foreach (var h in _hits) if (h.Rect.Contains(e.Location)) { id = h.Id; break; }
            if (id != _hoverId) { _hoverId = id; Cursor = id.Length > 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hoverId = ""; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                foreach (var h in _hits) if (h.Rect.Contains(e.Location)) { _p.Select(h.Id); break; }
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
            using var fTitle = F(10.6f, true);
            using var fSmall = F(8.6f);
            using var fChip = F(8.1f, true);
            int y = 4;
            foreach (var v in pg._list)
            {
                var r = new Rectangle(0, y, Width, 54);
                bool sel = v.Id == pg._selectedId;
                bool hov = v.Id == _hoverId;
                if (sel)
                {
                    FillRound(g, new RectangleF(r.X + 1, r.Y + 2, r.Width - 2, r.Height - 4), ThemeManager.Alpha(p.Accent, 22), 12);
                    StrokeRound(g, new RectangleF(r.X + 1.5f, r.Y + 2.5f, r.Width - 3, r.Height - 5), p.Accent, 12, 1.2f);
                }
                else FillRound(g, new RectangleF(r.X + 1, r.Y + 2, r.Width - 2, r.Height - 4), hov ? p.CardAlt : p.Card, 12);
                if (!sel) StrokeRound(g, new RectangleF(r.X + 1.5f, r.Y + 2.5f, r.Width - 3, r.Height - 5), p.Border, 12, 1f);

                Text(g, v.Id, fTitle, p.Text, new RectangleF(20, y + 6, Width - 170, 24), StringAlignment.Near, StringAlignment.Center);
                var sub = v.Loader.Length > 0 ? v.Loader.ToUpperInvariant() : T("versions.noLoader");
                if (App.Store.SelectedVersion == v.Id) sub += " · " + T("versions.current");
                Text(g, sub, fSmall, App.Store.SelectedVersion == v.Id ? p.Accent : p.Muted, new RectangleF(20, y + 28, Width - 170, 20), StringAlignment.Near, StringAlignment.Center);
                if (v.Loader.Length > 0)
                {
                    var lbl = v.Loader.ToUpperInvariant();
                    var cw = TextRenderer.MeasureText(lbl, fChip).Width + 18;
                    var cr = new RectangleF(Width - cw - 18, y + 16, cw, 22);
                    FillRound(g, cr, ThemeManager.Alpha(p.Accent, 22), 11);
                    Text(g, lbl, fChip, p.Accent, cr, StringAlignment.Center, StringAlignment.Center);
                }
                _hits.Add((r, v.Id));
                y += 58;
            }
        }
    }

    // ------------------------------------------------------------------ detail
    private sealed class Detail : Control
    {
        private readonly VersionsPage _p;
        private readonly List<(Rectangle Rect, string Act, string Arg)> _hits = new();
        private string _hoverAct = "";

        public Detail(VersionsPage p)
        {
            _p = p;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            DoubleBuffered = true;
        }

        private string HitAt(Point pt)
        {
            foreach (var h in _hits) if (h.Rect.Contains(pt)) return h.Act + "|" + h.Arg;
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var id = HitAt(e.Location);
            if (id != _hoverAct) { _hoverAct = id; Cursor = id.Length > 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hoverAct = ""; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { base.OnMouseClick(e); return; }
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                if (!_hits[i].Rect.Contains(e.Location)) continue;
                switch (_hits[i].Act)
                {
                    case "launch": _p.SetLaunch(_p._selectedId); break;
                    case "dir": _ = _p.Host.Bridge.RequestAsync("open-dir", new { kind = "version", versionId = _p._selectedId }, null, 5000); break;
                    case "loader": _p.InstallLoader(_hits[i].Arg); break;
                }
                break;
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
            _hits.Clear();
            FillRound(g, new RectangleF(0, 0, W - 1, H - 1), p.Card, 14);
            StrokeRound(g, new RectangleF(0.5f, 0.5f, W - 2, H - 2), p.Border, 14, 1f);

            var v = pg._list.FirstOrDefault(x => x.Id == pg._selectedId);
            int x = 20, cw = W - 40;
            using var fEyebrow = F(8.4f, true);
            using var fId = F(16f, true);
            using var fRow = F(9.2f);
            using var fSmall = F(8.6f);
            using var fChip = F(8.1f, true);
            using var fBtn = F(9.6f, true);
            using var fIc = Ui.IconF(9f);

            if (v is null)
            {
                Text(g, T("versions.selectFirst"), fRow, p.Muted, new RectangleF(20, 40, cw, 24), StringAlignment.Center);
                return;
            }

            int y = 16;
            Text(g, T("versions.detailTitle"), fEyebrow, p.Accent, new RectangleF(x, y, cw, 18), StringAlignment.Near, StringAlignment.Center); y += 22;
            Text(g, v.Id, fId, p.Text, new RectangleF(x, y, cw, 32), StringAlignment.Near, StringAlignment.Center); y += 38;

            // chips
            int cx = x;
            if (pg._inherits.Length > 0)
            {
                var lbl = T("versions.inheritsFrom", ("version", pg._inherits));
                var cw2 = TextRenderer.MeasureText(lbl, fChip).Width + 18;
                var r = new RectangleF(cx, y, cw2, 22);
                FillRound(g, r, p.CardAlt, 11);
                Text(g, lbl, fChip, p.Muted, r, StringAlignment.Center, StringAlignment.Center);
                cx += cw2 + 8;
            }
            if (App.Store.SelectedVersion == v.Id)
            {
                var lbl = T("versions.isLaunchVersion");
                var cw2 = TextRenderer.MeasureText(lbl, fChip).Width + 18;
                var r = new RectangleF(cx, y, cw2, 22);
                FillRound(g, r, ThemeManager.Alpha(p.Success, 26), 11);
                Text(g, lbl, fChip, p.Success, r, StringAlignment.Center, StringAlignment.Center);
            }
            y += 34;

            // info rows
            void Row(string label, string value)
            {
                Text(g, label, fSmall, p.Muted, new RectangleF(x, y, cw / 2, 24), StringAlignment.Near, StringAlignment.Center);
                Text(g, value, fRow, p.Text, new RectangleF(x + cw / 2, y, cw / 2, 24), StringAlignment.Far, StringAlignment.Center);
                using var pen = new Pen(p.Border, 1f);
                g.DrawLine(pen, x, y + 27, x + cw, y + 27);
                y += 30;
            }
            Row(T("versions.idLabel"), v.Id);
            Row(T("versions.loaderLabel"), v.Loader.Length > 0 ? v.Loader.ToUpperInvariant() : T("versions.noLoader"));

            // buttons: launch + open dir
            var setRect = new Rectangle(x, y + 4, cw, 38);
            bool isLaunch = App.Store.SelectedVersion == v.Id;
            FillRound(g, new RectangleF(setRect.X, setRect.Y, setRect.Width, setRect.Height), isLaunch ? p.CardAlt : ThemeManager.Alpha(p.Accent, 22), 10);
            using (var fi = Ui.IconF(9.5f)) Text(g, Glyph("check"), fi, isLaunch ? p.Muted : p.Accent, new RectangleF(setRect.X + 16, setRect.Y, 20, setRect.Height), StringAlignment.Center, StringAlignment.Center);
            Text(g, isLaunch ? T("versions.isLaunchVersion") : T("versions.setAsLaunch"), fRow, isLaunch ? p.Muted : p.Accent, new RectangleF(setRect.X + 40, setRect.Y, setRect.Width - 50, setRect.Height), StringAlignment.Near, StringAlignment.Center);
            if (!isLaunch) _hits.Add((setRect, "launch", ""));
            y += 38 + 10;

            var dirRect = new Rectangle(x, y, cw, 34);
            FillRound(g, new RectangleF(dirRect.X, dirRect.Y, dirRect.Width, dirRect.Height), p.CardAlt, 10);
            using (var fi = Ui.IconF(9f)) Text(g, Glyph("folder"), fi, p.Muted, new RectangleF(dirRect.X + 16, dirRect.Y, 20, dirRect.Height), StringAlignment.Center, StringAlignment.Center);
            Text(g, T("versions.openDir"), fRow, p.Text, new RectangleF(dirRect.X + 40, dirRect.Y, dirRect.Width - 50, dirRect.Height), StringAlignment.Near, StringAlignment.Center);
            _hits.Add((dirRect, "dir", ""));
            y += 34 + 16;

            // loaders
            Text(g, T("versions.loadersTitle"), fEyebrow, p.Accent, new RectangleF(x, y, cw, 18), StringAlignment.Near, StringAlignment.Center); y += 22;
            Text(g, T("versions.loadersHint"), fSmall, p.Muted, new RectangleF(x, y, cw, 20), StringAlignment.Near, StringAlignment.Center); y += 26;

            var loaders = new (string Id, string Key)[] { ("fabric", "versions.loaderFabric"), ("forge", "versions.loaderForge"), ("neoforge", "versions.loaderNeoForge") };
            bool busy = App.LoaderBusy;
            foreach (var (lid, key) in loaders)
            {
                var r = new Rectangle(x, y, cw, 36);
                bool enabled = !busy && !App.InstallBusy;
                FillRound(g, new RectangleF(r.X, r.Y, r.Width, r.Height), enabled ? p.CardAlt : ThemeManager.Alpha(p.CardAlt, 140), 10);
                using (var fi = Ui.IconF(9f)) Text(g, Glyph("download"), fi, enabled ? p.Accent : p.Faint, new RectangleF(r.X + 16, r.Y, 20, r.Height), StringAlignment.Center, StringAlignment.Center);
                Text(g, T("versions.installLoader", ("loader", T(key))), fRow, enabled ? p.Text : p.Muted, new RectangleF(r.X + 40, r.Y, r.Width - 50, r.Height), StringAlignment.Near, StringAlignment.Center);
                if (enabled) _hits.Add((r, "loader", lid));
                y += 36 + 8;
            }

            if (busy)
            {
                y += 2;
                var frac = Math.Clamp(App.LoaderFraction, 0, 1);
                var bar = new RectangleF(x, y, cw, 8);
                FillRound(g, bar, p.CardAlt, 4);
                if (frac > 0.005f) FillRoundGrad(g, new RectangleF(x, y, Math.Max(8, (float)(cw * frac)), 8), p.Accent, p.Accent2, 4);
                var msg = App.LoaderMessage.Length > 0 ? App.LoaderMessage : T("versions.installingLoader", ("version", App.LoaderVersionId), ("loader", "…"));
                using var fp = F(8.4f);
                Text(g, msg, fp, p.Muted, new RectangleF(x, y + 14, cw - 40, 20), StringAlignment.Near, StringAlignment.Center);
                Text(g, ((int)Math.Round(frac * 100)) + "%", fp, p.Accent, new RectangleF(x + cw - 40, y + 14, 40, 20), StringAlignment.Far, StringAlignment.Center);
                y += 40;
            }
        }
    }
}

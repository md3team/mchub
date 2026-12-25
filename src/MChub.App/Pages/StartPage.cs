using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using MChub.App;

namespace MChub.App.Pages;

/// <summary>启动页：小组件画布 + 右下版本块 + 左下账号 + 右下启动按钮（按手绘草图布局，原生绘制）。</summary>
public sealed class StartPage : PageBase
{
    private WidgetCanvas? _canvas;
    private System.Windows.Forms.Timer? _tick;
    private AvatarView? _avatar;
    private UiButton? _accBtn;
    private Label? _accChip;
    private UiButton? _verBtn;
    private UiButton? _manageBtn;
    private UiButton? _launchBtn;
    private Label? _launchHint;
    private bool _eventsHooked;

    private static readonly Regex UserNameRe = new("^[A-Za-z0-9_]{3,16}$", RegexOptions.Compiled);

    public StartPage(IPageHost host) : base(host)
    {
        DoubleBuffered = true;
        _tick = new System.Windows.Forms.Timer { Interval = 1000 };
        _tick.Tick += (_, _) => { if (Visible) _canvas?.Invalidate(); };
        _tick.Start();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var (from, to) = ThemeManager.BackgroundColors(App.Store.Settings.BackgroundId, ThemeManager.Pal);
        using var lg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)), from, to, 35f);
        e.Graphics.FillRectangle(lg, ClientRectangle);
    }

    public override void OnShow(object? arg)
    {
        Hook();
        Rebuild();
    }

    public override void OnHide() { }

    private void Hook()
    {
        if (_eventsHooked) return;
        _eventsHooked = true;
        App.GameChanged += OnGame;
        App.VersionsChanged += OnVersions;
        App.FavoritesChanged += OnCanvasData;
        App.PackHistoryChanged += OnCanvasData;
        App.OfflineAvatarChanged += OnAvatar;
        WidgetStore.Changed += OnCanvasData;
        App.SettingsChanged += OnSettings;
    }

    private void Unhook()
    {
        if (!_eventsHooked) return;
        _eventsHooked = false;
        App.GameChanged -= OnGame;
        App.VersionsChanged -= OnVersions;
        App.FavoritesChanged -= OnCanvasData;
        App.PackHistoryChanged -= OnCanvasData;
        App.OfflineAvatarChanged -= OnAvatar;
        WidgetStore.Changed -= OnCanvasData;
        App.SettingsChanged -= OnSettings;
    }

    private void OnCanvasData()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { try { BeginInvoke(new Action(OnCanvasData)); } catch { } return; }
        _canvas?.Invalidate();
    }

    private void OnAvatar()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { try { BeginInvoke(new Action(OnAvatar)); } catch { } return; }
        _avatar?.Invalidate();
    }

    private void OnSettings()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { try { BeginInvoke(new Action(OnSettings)); } catch { } return; }
        _avatar?.Invalidate();
    }

    private void OnGame()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { try { BeginInvoke(new Action(OnGame)); } catch { } return; }
        UpdateActionBar();
        _canvas?.Invalidate();
    }

    private void OnVersions()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { try { BeginInvoke(new Action(OnVersions)); } catch { } return; }
        UpdateVersionBlock();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Unhook();
            try { _tick?.Stop(); _tick?.Dispose(); } catch { }
        }
        base.Dispose(disposing);
    }

    // ------------------------------------------------------------------ layout
    protected override void Build()
    {
        Hook();
        var w = Math.Max(820, ClientSize.Width);
        var h = Math.Max(560, ClientSize.Height);
        var px = 28;
        var cw = Math.Max(600, w - px * 2);
        var bottomH = 84;
        var ch = Math.Max(300, h - 18 - bottomH - 8);
        _y = 10;

        var dash = new DashPanel { DashColor = ThemeManager.Pal.Border };
        Add(dash, px, 10, cw, ch);
        _canvas = new WidgetCanvas(Host) { Dock = DockStyle.Fill };
        _canvas.AddWidgetRequested += ShowAddWidgetMenu;
        dash.Controls.Add(_canvas);

        // ---- bottom row ----
        var by = 10 + ch + 12;
        _avatar = new AvatarView(App.OfflineUsername, 44);
        _avatar.Click += (_, _) => ShowAccountMenu();
        _avatar.Cursor = Cursors.Hand;
        Add(_avatar, px + 2, by + 8, 44, 44);

        _accBtn = new UiButton("", "", UiKind.Ghost, 40);
        _accBtn.GlyphSize = 12;
        _accBtn.Click += (_, _) => ShowAccountMenu();
        Add(_accBtn, px + 54, by + 10, 200, 40);

        _accChip = new Label
        {
            AutoSize = true, Font = Ui.F(8.4f, true), ForeColor = Accent, BackColor = ThemeManager.Pal.CardAlt,
            Padding = new Padding(9, 4, 9, 4), UseMnemonic = false, Cursor = Cursors.Hand,
        };
        _accChip.Click += (_, _) => ShowAccountMenu();
        Controls.Add(_accChip);

        _launchHint = new Label
        {
            AutoSize = false, UseMnemonic = false, TextAlign = ContentAlignment.MiddleRight,
            Font = Ui.F(8.8f), ForeColor = Muted, BackColor = Color.Transparent,
        };
        Add(_launchHint, w - px - 196 - 12 - 440, by + 13, 440, 22);

        var stageBottom = 10 + ch;
        _verBtn = new UiButton("", "folder", UiKind.Secondary, 36);
        _verBtn.Click += (_, _) => ShowVersionMenu();
        Add(_verBtn, px + cw - 10 - 240, stageBottom - 90, 240, 36);

        _manageBtn = new UiButton(T("start.manageVersions"), "list", UiKind.Secondary, 36);
        _manageBtn.Click += (_, _) => Host.Navigate("download/versions");
        Add(_manageBtn, px + cw - 10 - 140, stageBottom - 46, 140, 34);
        // 版本块位于画布区域内，需置于画布之上（WinForms 后加的控件 z-order 更靠后）
        _verBtn.BringToFront();
        _manageBtn.BringToFront();

        _launchBtn = new UiButton("", "play", UiKind.Primary, 52);
        _launchBtn.Font = Ui.F(12f, true);
        _launchBtn.Click += async (_, _) => await LaunchClickAsync();
        Add(_launchBtn, w - px - 196, by + 8, 196, 52);

        UpdateAccountBlock();
        UpdateVersionBlock();
        UpdateActionBar();
        SetContentHeight(h - 1);
    }

    private void UpdateAccountBlock()
    {
        if (_accBtn is null || _accChip is null) return;
        var name = string.IsNullOrWhiteSpace(App.OfflineUsername) ? T("start.noUsername") : App.OfflineUsername;
        _accBtn.Text = name;
        _accBtn.Measure();
        _accBtn.Width = Math.Min(240, Math.Max(80, _accBtn.Width + 8));
        var chipX = _accBtn.Left + _accBtn.Width + 8;
        _accChip.Text = T("start.offlineTag");
        _accChip.Location = new Point(chipX, _accBtn.Top + 11);
        _accChip.BringToFront();
    }

    private void UpdateVersionBlock()
    {
        if (_verBtn is null) return;
        string text;
        if (!App.VersionsLoaded) text = "minecraft · " + T("start.loadingVersions");
        else if (App.InstalledVersions.Count == 0) text = "minecraft · " + T("start.noVersion");
        else
        {
            var sel = App.Store.SelectedVersion;
            if (string.IsNullOrEmpty(sel) || !App.InstalledVersions.Contains(sel)) sel = App.InstalledVersions[0];
            text = "minecraft " + sel;
        }
        _verBtn.Text = text;
        _verBtn.Glyph = "folder";
        _verBtn.Measure();
        _verBtn.Width = Math.Max(200, Math.Min(280, _verBtn.Width + 40));
        _verBtn.Left = ClientSize.Width - 28 - 10 - _verBtn.Width;
        _verBtn.Invalidate();
        _verBtn.Parent?.Invalidate();
    }

    private void UpdateActionBar()
    {
        if (_launchBtn is null) return;
        var hasVersion = App.VersionsLoaded && App.InstalledVersions.Count > 0;
        string text; string glyph; UiKind kind = UiKind.Primary; bool enabled = true;
        if (App.GameRunning)
        {
            text = App.GameStopping ? T("start.stopping") : T("start.stopGame");
            glyph = "stop"; kind = UiKind.Secondary; enabled = !App.GameStopping;
        }
        else if (App.GameStarting)
        {
            text = T("start.launching"); glyph = "play"; enabled = false;
        }
        else if (App.GameStopping)
        {
            text = T("start.stopping"); glyph = "stop"; enabled = false;
        }
        else if (!hasVersion && App.VersionsLoaded)
        {
            text = T("start.downloadGame"); glyph = "download";
        }
        else
        {
            text = T("start.launch"); glyph = "play";
        }
        _launchBtn.Text = text;
        _launchBtn.Glyph = Ui.Glyph(glyph);
        _launchBtn.Kind = kind;
        _launchBtn.Enabled = enabled;
        _launchBtn.Measure();
        _launchBtn.Width = Math.Max(170, _launchBtn.Width);
        _launchBtn.Left = ClientSize.Width - 28 - _launchBtn.Width;
        _launchBtn.Invalidate();

        if (_launchHint is not null)
        {
            string hint = "";
            if (App.GameStarting) hint = string.IsNullOrEmpty(App.LaunchMessage) ? T("start.launching") : App.LaunchMessage;
            else if (App.GameRunning && !string.IsNullOrWhiteSpace(App.RunningVersion)) hint = T("start.gameRunningHint", ("version", App.RunningVersion!));
            else if (App.GameStopping) hint = T("start.stopping");
            else if (!hasVersion && App.VersionsLoaded) hint = T("start.pickVersionHint");
            _launchHint.Text = hint;
            _launchHint.Left = ClientSize.Width - 28 - _launchBtn.Width - 12 - 440;
        }
    }

    // ------------------------------------------------------------------ menus
    private void ShowAccountMenu()
    {
        var cms = new ContextMenuStrip { Font = Ui.F(9.6f), ShowImageMargin = false };
        cms.Items.Add(new ToolStripMenuItem("Minecraft · " + T("start.offlineTag")) { Enabled = false });
        cms.Items.Add(new ToolStripSeparator());
        cms.Items.Add(T("start.editAccount"), null, (_, _) => EditOfflineName());
        cms.Items.Add(T("start.microsoft"), null, (_, _) => Toast(T("start.officialSoon"), "info"));
        cms.Items.Add(T("start.authlib"), null, (_, _) => Toast(T("start.authlibSoon"), "info"));
        cms.Items.Add(new ToolStripSeparator());
        if (App.User is not null)
        {
            cms.Items.Add(Ui.T("nav.profile"), null, (_, _) => Host.OpenProfile(App.User!.Username));
            cms.Items.Add(T("nav.settings"), null, (_, _) => Host.Navigate("settings", "account"));
            cms.Items.Add(Ui.T("settings.logout"), null, (_, _) => (Host as MainForm)?.DoLogout());
        }
        else
        {
            cms.Items.Add(Ui.T("nav.login"), null, (_, _) => Host.ShowLogin());
            cms.Items.Add(T("nav.settings"), null, (_, _) => Host.Navigate("settings"));
        }
        cms.Show(Cursor.Position);
    }

    private async void EditOfflineName()
    {
        var cur = App.OfflineUsername ?? "";
        var v = Host.Prompt(T("start.editAccountTitle"), T("start.usernameLabel"), cur);
        if (v is null) return;
        v = v.Trim();
        if (!UserNameRe.IsMatch(v)) { Toast(T("start.usernameInvalid"), "warn"); return; }
        App.Config.OfflineUsername = v;
        try { App.Config.Save(); } catch { }
        try { await Host.Bridge.RequestAsync("set-config", new { offlineUsername = v }, null, 8000); } catch { }
        App.SaveLocal();
        App.RaiseSettings();
        Toast(T("start.usernameSaved", ("name", v)), "success");
        _avatar?.SetName(v);
        Rebuild();
    }

    private void ShowVersionMenu()
    {
        var cms = new ContextMenuStrip { Font = Ui.F(9.6f), ShowImageMargin = false };
        if (App.InstalledVersions.Count == 0)
        {
            cms.Items.Add(new ToolStripMenuItem(T("start.noVersion")) { Enabled = false });
        }
        else
        {
            foreach (var id in App.InstalledVersions)
            {
                var cur = string.Equals(id, App.Store.SelectedVersion, StringComparison.OrdinalIgnoreCase);
                var it = new ToolStripMenuItem("minecraft " + id + (cur ? "  ✓" : "")) { Checked = cur };
                var vid = id;
                it.Click += (_, _) =>
                {
                    App.Store.SelectedVersion = vid;
                    App.SaveLocal();
                    App.RaiseVersions();
                    UpdateVersionBlock();
                };
                cms.Items.Add(it);
            }
        }
        cms.Items.Add(new ToolStripSeparator());
        cms.Items.Add(T("start.manageVersions"), null, (_, _) => Host.Navigate("download/versions"));
        cms.Items.Add(T("store.refresh"), null, (_, _) => { _ = BridgeReq("list-versions", null, 15000); });
        cms.Show(Cursor.Position);
    }

    private void ShowAddWidgetMenu()
    {
        var missing = WidgetStore.Defs.Where(d => !WidgetStore.Has(d.Type)).ToList();
        if (missing.Count == 0)
        {
            Toast(T("start.allWidgetsAdded"), "info");
            return;
        }
        var cms = new ContextMenuStrip { Font = Ui.F(9.6f), ShowImageMargin = false };
        foreach (var d in missing)
        {
            var type = d.Type;
            cms.Items.Add(T(d.NameKey), null, (_, _) =>
            {
                WidgetStore.Add(type);
                Toast(T("start.widgetAdded", ("name", T(d.NameKey))), "success");
                _canvas?.Invalidate();
            });
        }
        cms.Show(Cursor.Position);
    }

    private async Task LaunchClickAsync()
    {
        try
        {
            if (App.GameRunning)
            {
                if (App.GameStopping) return;
                App.GameStopping = true;
                App.RaiseGame();
                await BridgeReq("stop-game", new { }, 8000);
                return;
            }
            if (App.GameStarting || App.GameStopping) return;
            if (!App.VersionsLoaded || App.InstalledVersions.Count == 0)
            {
                Host.Navigate("download/vanilla");
                return;
            }
            var sel = App.Store.SelectedVersion;
            if (string.IsNullOrEmpty(sel) || !App.InstalledVersions.Contains(sel))
            {
                sel = App.InstalledVersions[0];
                App.Store.SelectedVersion = sel;
                App.SaveLocal();
                App.RaiseVersions();
            }
            var name = (App.OfflineUsername ?? "").Trim();
            if (!UserNameRe.IsMatch(name))
            {
                Toast(T("start.launchNeedUsername"), "warn");
                EditOfflineName();
                return;
            }
            var s = App.Store.Settings;
            var payload = new
            {
                versionId = sel,
                username = name,
                memoryMb = (int)Math.Round((s.MemoryGb > 0 ? s.MemoryGb : 4) * 1024),
                isolation = string.IsNullOrEmpty(s.VersionIsolation) ? "isolated" : s.VersionIsolation,
                speedLimitKb = Math.Max(0, s.DownloadSpeedLimitKb),
            };
            App.GameStarting = true;
            App.GameStopping = false;
            App.LaunchMessage = T("start.launching");
            App.RaiseGame();
            await BridgeReq("launch", payload, 15000);
        }
        catch (Exception ex)
        {
            App.GameStarting = false;
            Toast("启动失败：" + ex.Message, "error");
            App.RaiseGame();
        }
    }

    // ================================================================== WidgetCanvas
    private sealed class WidgetCanvas : Control
    {
        private readonly IPageHost _host;
        public event Action? AddWidgetRequested;

        private sealed class FavHit { public Rectangle Rect; public FavItem Item = new(); }
        private sealed class PackHit { public Rectangle Rect; public PackRecord Rec = new(); public Rectangle CopyRect; public Rectangle DelRect; }

        private readonly List<FavHit> _favHits = new();
        private readonly List<PackHit> _packHits = new();
        private Rectangle _addRect, _resetRect;
        private WidgetItem? _hover;
        private WidgetItem? _drag;
        private bool _resizing;
        private Point _startMouse;
        private Rectangle _startRect;
        private bool _moved;
        private bool _pressedAdd, _pressedReset;

        private static readonly Color[] FavColors = { ColorTranslator.FromHtml("#3b82f6"), ColorTranslator.FromHtml("#10b981"), ColorTranslator.FromHtml("#f59e0b"), ColorTranslator.FromHtml("#8b5cf6"), ColorTranslator.FromHtml("#ec4899"), ColorTranslator.FromHtml("#06b6d4") };

        public WidgetCanvas(IPageHost host)
        {
            _host = host;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Default;
            DoubleBuffered = true;
        }

        private static Rectangle RectOf(WidgetItem it) => new(it.X, it.Y, it.W, it.H);
        private static Rectangle PinRect(WidgetItem it) => new(it.X + it.W - 54, it.Y + 8, 24, 24);
        private static Rectangle CloseRect(WidgetItem it) => new(it.X + it.W - 28, it.Y + 8, 24, 24);
        private static Rectangle GripRect(WidgetItem it) => new(it.X + it.W - 18, it.Y + it.H - 18, 18, 18);

        private IEnumerable<WidgetItem> Ordered() => WidgetStore.Items.OrderBy(i => i.Z).ToList();

        private WidgetItem? HitWidget(Point pt)
        {
            foreach (var it in Ordered().Reverse())
            {
                if (RectOf(it).Contains(pt)) return it;
            }
            return null;
        }

        // ---------------------------------------------------------- paint
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            _favHits.Clear(); _packHits.Clear();

            var p = ThemeManager.Pal;
            var w = Width; var h = Height;
            _resetRect = new Rectangle(w - 16 - 54, 12, 54, 28);
            _addRect = new Rectangle(_resetRect.Left - 8 - 104, 12, 104, 28);
            DrawPill(g, _addRect, "+ " + T("widgets.add"), _hover is null);
            DrawPill(g, _resetRect, T("common.reset"), _hover is null);

            var items = Ordered().ToList();
            if (items.Count == 0)
            {
                using var f1 = Ui.F(10.5f, true);
                using var f2 = Ui.F(9f);
                Ui.Text(g, T("widgets.empty"), f1, p.Muted, new RectangleF(0, h / 2f - 20, w, 24), StringAlignment.Center, StringAlignment.Center);
                Ui.Text(g, T("widgets.hint"), f2, p.Faint, new RectangleF(0, h / 2f + 6, w, 22), StringAlignment.Center, StringAlignment.Center);
                return;
            }

            foreach (var it in items) DrawWidget(g, it);
        }

        private static void DrawPill(Graphics g, Rectangle r, string text, bool normal)
        {
            var p = ThemeManager.Pal;
            var rr = new RectangleF(r.X, r.Y, r.Width, r.Height);
            Ui.FillRound(g, rr, normal ? p.Card : p.CardAlt, 9);
            Ui.StrokeRound(g, rr, p.Border, 9);
            using var f = Ui.F(8.8f, true);
            Ui.Text(g, text, f, normal ? p.Text : p.Muted, rr, StringAlignment.Center, StringAlignment.Center);
        }

        private void DrawWidget(Graphics g, WidgetItem it)
        {
            var p = ThemeManager.Pal;
            var r = new RectangleF(it.X, it.Y, it.W, it.H);
            // shadow
            Ui.FillRound(g, new RectangleF(r.X, r.Y + 3, r.Width, r.Height), ThemeManager.Alpha(p.Text, 10), 16);
            Ui.FillRound(g, r, p.Card, 16);
            Ui.StrokeRound(g, r, p.Border, 16);

            var body = new RectangleF(it.X, it.Y, it.W, it.H);
            switch (it.Type)
            {
                case "clock": PaintClock(g, it, body); break;
                case "date": PaintDate(g, it, body); break;
                case "news": PaintNews(g, it, body); break;
                case "favorites": PaintFavorites(g, it, body); break;
                case "modpack": PaintModpack(g, it, body); break;
                default: break;
            }

            // 无标题栏：仅悬停时浮出「置顶 / 移除」小按钮
            if (ReferenceEquals(_hover, it) || ReferenceEquals(_drag, it))
            {
                var pin = PinRect(it); var close = CloseRect(it);
                Ui.FillRound(g, new RectangleF(pin.X - 2, pin.Y, 52, 24), ThemeManager.Alpha(p.CardAlt, 235), 8);
                DrawGlyph(g, "pin", new RectangleF(pin.X, pin.Y, 24, 24), ThemeManager.Pal.Muted, 11f);
                DrawGlyph(g, "close", new RectangleF(close.X, close.Y, 24, 24), ThemeManager.Pal.Muted, 10f);
            }

            // 右下缩放角标
            using (var pen = new Pen(ThemeManager.Alpha(p.Muted, 150), 1.4f))
            {
                var gx = it.X + it.W - 4; var gy = it.Y + it.H - 4;
                g.DrawLine(pen, gx - 8, gy, gx, gy - 8);
                g.DrawLine(pen, gx - 4, gy, gx, gy - 4);
            }
        }

        private static void DrawGlyph(Graphics g, string name, RectangleF rect, Color color, float size)
        {
            using var f = Ui.IconF(size);
            using var br = new SolidBrush(color);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(Ui.Glyph(name), f, br, rect, sf);
        }

        private void PaintClock(Graphics g, WidgetItem it, RectangleF r)
        {
            var p = ThemeManager.Pal;
            var txt = DateTime.Now.ToString("HH:mm:ss");
            var fsz = Math.Min(28f, Math.Max(14f, r.Height * 0.26f));
            var fb = Ui.F(fsz, true);
            while (fsz > 9f && TextRenderer.MeasureText(txt, fb).Width > r.Width - 16)
            {
                fb.Dispose();
                fsz -= 1f;
                fb = Ui.F(fsz, true);
            }
            using var fbScope = fb;
            using var fs = Ui.F(8.6f);
            Ui.Text(g, txt, fb, p.Text, new RectangleF(r.X + 8, r.Y + r.Height * 0.16f, r.Width - 16, r.Height * 0.46f), StringAlignment.Center, StringAlignment.Center);
            Ui.Text(g, T("widget.clockSub"), fs, p.Muted, new RectangleF(r.X + 8, r.Y + r.Height * 0.60f, r.Width - 16, r.Height * 0.22f), StringAlignment.Center, StringAlignment.Center);
        }

        private void PaintDate(Graphics g, WidgetItem it, RectangleF r)
        {
            var p = ThemeManager.Pal;
            var now = DateTime.Now;
            using var fd = Ui.F(Math.Min(36f, Math.Max(20f, r.Height * 0.28f)), true);
            using var fs = Ui.F(8.6f);
            var dayW = Math.Min(78f, r.Width * 0.28f);
            Ui.Text(g, now.Day.ToString("00"), fd, p.Accent, new RectangleF(r.X + 14, r.Y + r.Height * 0.14f, dayW, r.Height * 0.60f), StringAlignment.Center, StringAlignment.Center);
            string dateText;
            if (I18n.Lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                dateText = now.ToString("yyyy年M月d日 dddd", new CultureInfo("zh-CN"));
            else
            {
                try { dateText = now.ToString("ddd, MMM d, yyyy", new CultureInfo(I18n.Lang)); }
                catch { dateText = now.ToString("yyyy-MM-dd dddd"); }
            }
            var textLeft = r.X + 12 + dayW + 2;
            var avail = r.Width - (textLeft - r.X) - 8;
            var tfs = 9.8f;
            var ft = Ui.F(tfs, true);
            while (tfs > 7f && TextRenderer.MeasureText(dateText, ft).Width > avail)
            {
                ft.Dispose();
                tfs -= 0.4f;
                ft = Ui.F(tfs, true);
            }
            using var ftScope = ft;
            Ui.Text(g, dateText, ft, p.Text, new RectangleF(textLeft, r.Y + r.Height * 0.22f, avail, r.Height * 0.34f), StringAlignment.Near, StringAlignment.Center, false, true);
            Ui.Text(g, T("widget.dateSub"), fs, p.Muted, new RectangleF(textLeft, r.Y + r.Height * 0.56f, avail, r.Height * 0.22f), StringAlignment.Near, StringAlignment.Center);
        }

        private void PaintNews(Graphics g, WidgetItem it, RectangleF r)
        {
            var p = ThemeManager.Pal;
            using var fb = Ui.F(10.4f, true);
            using var fs = Ui.F(8.8f);
            var iconR = new RectangleF(r.X + r.Width / 2f - 20, r.Y + r.Height * 0.16f, 40, 40);
            Ui.FillRound(g, iconR, ThemeManager.Alpha(p.Accent, 26), 12);
            DrawGlyph(g, "globe", iconR, p.Accent, 17f);
            Ui.Text(g, T("widget.newsPlaceholder"), fb, p.Text, new RectangleF(r.X + 10, r.Y + r.Height * 0.50f, r.Width - 20, 24), StringAlignment.Center, StringAlignment.Center);
            Ui.Text(g, T("news.soonSub"), fs, p.Muted, new RectangleF(r.X + 10, r.Y + r.Height * 0.66f, r.Width - 20, 22), StringAlignment.Center, StringAlignment.Center);
        }

        private void PaintFavorites(Graphics g, WidgetItem it, RectangleF r)
        {
            var p = ThemeManager.Pal;
            using var fb = Ui.F(9.4f, true);
            using var fs = Ui.F(8.4f);
            using var ft = Ui.F(9.2f, true);
            using var fm = Ui.F(8f);

            var favs = App.Store.Favorites;
            DrawPill(g, new Rectangle((int)r.Right - 118, (int)r.Y + 10, 106, 26), "+ " + T("fav.addLocal"), true);

            if (favs.Count == 0)
            {
                var iconR = new RectangleF(r.X + r.Width / 2f - 20, r.Y + r.Height * 0.18f, 40, 40);
                Ui.FillRound(g, iconR, ThemeManager.Alpha(p.Accent, 22), 12);
                DrawGlyph(g, "star", iconR, p.Accent, 17f);
                Ui.Text(g, T("start.favEmpty"), fb, p.Text, new RectangleF(r.X + 10, r.Y + r.Height * 0.54f, r.Width - 20, 24), StringAlignment.Center, StringAlignment.Center);
                Ui.Text(g, T("start.favEmptySub"), fs, p.Muted, new RectangleF(r.X + 14, r.Y + r.Height * 0.68f, r.Width - 28, 34), StringAlignment.Center, StringAlignment.Center, true);
                return;
            }

            Ui.Text(g, T("start.favCount", ("count", favs.Count.ToString())), fb, p.Text, new RectangleF(r.X + 16, r.Y + 12, r.Width - 140, 24), StringAlignment.Near, StringAlignment.Center);

            var y = r.Y + 44f;
            var rowH = 38f;
            var maxRows = Math.Max(1, (int)((r.Bottom - 10 - y) / rowH));
            var count = 0;
            foreach (var fav in favs)
            {
                if (count >= maxRows) break;
                var row = new RectangleF(r.X + 10, y, r.Width - 20, rowH - 2);
                var idx = Math.Abs(fav.Key.GetHashCode()) % FavColors.Length;
                var col = FavColors[idx];
                Ui.FillRound(g, new RectangleF(row.X + 4, row.Y + 3, 28, 28), ThemeManager.Alpha(col, 28), 8);
                string glyph = fav.Type switch { "version" => "folder", "shader" => "star", "datapack" => "folder", "modpack" => "folder", "localmod" => "folder", _ => "star" };
                DrawGlyph(g, glyph, new RectangleF(row.X + 4, row.Y + 3, 28, 28), col, 12f);
                Ui.Text(g, string.IsNullOrEmpty(fav.Title) ? fav.Key : fav.Title, ft, p.Text, new RectangleF(row.X + 40, row.Y + 2, row.Width - 42, 17), StringAlignment.Near, StringAlignment.Center, false, true);
                var typeLabel = I18n.T("fav.type." + fav.Type);
                Ui.Text(g, typeLabel, fm, p.Muted, new RectangleF(row.X + 40, row.Y + 18, row.Width - 42, 14), StringAlignment.Near, StringAlignment.Center, false, true);
                _favHits.Add(new FavHit { Rect = Rectangle.Round(row), Item = fav });
                y += rowH; count++;
            }
            if (favs.Count > count)
            {
                Ui.Text(g, "+" + (favs.Count - count), fm, p.Muted, new RectangleF(r.X + 16, y, r.Width - 32, 16), StringAlignment.Near, StringAlignment.Center);
            }
        }

        private void PaintModpack(Graphics g, WidgetItem it, RectangleF r)
        {
            var p = ThemeManager.Pal;
            using var fb = Ui.F(9.4f, true);
            using var fs = Ui.F(8.4f);
            using var ft = Ui.F(9.2f, true);
            using var fm = Ui.F(8f);

            var openPill = new Rectangle((int)(r.Right - 112), (int)(it.Y + 10), 100, 26);
            DrawPill(g, openPill, T("fav.packOpen"), true);

            var hist = App.Store.PackHistory;
            if (hist.Count == 0)
            {
                var iconR = new RectangleF(r.X + r.Width / 2f - 20, r.Y + r.Height * 0.18f, 40, 40);
                Ui.FillRound(g, iconR, ThemeManager.Alpha(p.Accent, 22), 12);
                DrawGlyph(g, "folder", iconR, p.Accent, 17f);
                Ui.Text(g, T("start.packEmpty"), fb, p.Text, new RectangleF(r.X + 10, r.Y + r.Height * 0.54f, r.Width - 20, 24), StringAlignment.Center, StringAlignment.Center);
                Ui.Text(g, T("start.packEmptySub"), fs, p.Muted, new RectangleF(r.X + 14, r.Y + r.Height * 0.68f, r.Width - 28, 34), StringAlignment.Center, StringAlignment.Center, true);
                return;
            }

            Ui.Text(g, T("start.packCount", ("count", hist.Count.ToString())), fb, p.Text, new RectangleF(r.X + 16, r.Y + 12, r.Width - 130, 24), StringAlignment.Near, StringAlignment.Center);

            var y = r.Y + 44f;
            var rowH = 42f;
            var maxRows = Math.Max(1, (int)((r.Bottom - 8 - y) / rowH));
            var count = 0;
            foreach (var rec in hist)
            {
                if (count >= maxRows) break;
                var row = new RectangleF(r.X + 10, y, r.Width - 20, rowH - 2);
                var col = rec.Kind switch { "import" => ColorTranslator.FromHtml("#10b981"), "export" => ColorTranslator.FromHtml("#3b82f6"), _ => ColorTranslator.FromHtml("#8b5cf6") };
                Ui.FillRound(g, new RectangleF(row.X + 4, row.Y + 4, 28, 28), ThemeManager.Alpha(col, 28), 8);
                DrawGlyph(g, rec.Kind == "import" ? "down" : rec.Kind == "export" ? "up" : "folder", new RectangleF(row.X + 4, row.Y + 4, 28, 28), col, 12f);
                var title = string.IsNullOrEmpty(rec.Name) ? rec.VersionId : rec.Name;
                Ui.Text(g, title, ft, p.Text, new RectangleF(row.X + 40, row.Y + 2, row.Width - 150, 18), StringAlignment.Near, StringAlignment.Center, false, true);
                var kindLabel = rec.Kind is "import" or "export" or "modpack" ? I18n.T("fav.kind." + rec.Kind) : rec.Kind;
                var time = rec.At > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(rec.At).ToLocalTime().ToString("MM/dd HH:mm") : "";
                Ui.Text(g, kindLabel + " · " + time, fm, p.Muted, new RectangleF(row.X + 40, row.Y + 19, row.Width - 150, 15), StringAlignment.Near, StringAlignment.Center, false, true);
                var copyRect = new Rectangle((int)(row.Right - 104), (int)(row.Y + 6), 66, 24);
                var delRect = new Rectangle((int)(row.Right - 32), (int)(row.Y + 6), 30, 24);
                DrawPill(g, copyRect, T("fav.copyZip"), true);
                DrawGlyph(g, "close", new RectangleF(delRect.X + 5, delRect.Y, 24, 24), p.Muted, 9f);
                _packHits.Add(new PackHit { Rect = Rectangle.Round(row), Rec = rec, CopyRect = copyRect, DelRect = delRect });
                y += rowH; count++;
            }
        }

        // ---------------------------------------------------------- mouse
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var pt = e.Location;
            var prevHover = _hover;

            if (_drag is not null)
            {
                var dx = pt.X - _startMouse.X; var dy = pt.Y - _startMouse.Y;
                if (Math.Abs(dx) + Math.Abs(dy) > 2) _moved = true;
                if (_resizing)
                {
                    _drag.W = Math.Clamp(_startRect.Width + dx, WidgetStore.MinW, Math.Min(WidgetStore.MaxW, Math.Max(WidgetStore.MinW, Width - _drag.X)));
                    _drag.H = Math.Clamp(_startRect.Height + dy, WidgetStore.MinH, Math.Min(WidgetStore.MaxH, Math.Max(WidgetStore.MinH, Height - _drag.Y)));
                }
                else if (_moved)
                {
                    _drag.X = Math.Clamp(_startRect.X + dx, 0, Math.Max(0, Width - 60));
                    _drag.Y = Math.Clamp(_startRect.Y + dy, 0, Math.Max(0, Height - 40));
                }
                Invalidate();
                return;
            }

            if (_addRect.Contains(pt) || _resetRect.Contains(pt))
            {
                Cursor = Cursors.Hand;
                if (prevHover is not null) { _hover = null; Invalidate(); }
                return;
            }

            var hit = HitWidget(pt);
            _hover = hit;
            if (hit is not null)
            {
                if (PinRect(hit).Contains(pt) || CloseRect(hit).Contains(pt)) Cursor = Cursors.Hand;
                else if (GripRect(hit).Contains(pt)) Cursor = Cursors.SizeNWSE;
                else if (_favHits.Any(h => h.Rect.Contains(pt)) || _packHits.Any(h => h.Rect.Contains(pt) || h.CopyRect.Contains(pt) || h.DelRect.Contains(pt))) Cursor = Cursors.Hand;
                else if (hit.Type == "favorites" && new Rectangle(hit.X + hit.W - 120, hit.Y + 8, 110, 30).Contains(pt)) Cursor = Cursors.Hand;
                else Cursor = Cursors.SizeAll;
            }
            else Cursor = Cursors.Default;
            if (!ReferenceEquals(prevHover, _hover)) Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_drag is null && _hover is not null) { _hover = null; Cursor = Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            var pt = e.Location;
            if (_addRect.Contains(pt)) { _pressedAdd = true; return; }
            if (_resetRect.Contains(pt)) { _pressedReset = true; return; }

            var hit = HitWidget(pt);
            if (hit is null) return;

            if (ReferenceEquals(_hover, hit) || ReferenceEquals(hit, HitWidget(pt)))
            {
                if (PinRect(hit).Contains(pt)) { WidgetStore.BringToFront(hit); _host.Toast(T("start.widgetPinned"), "success"); Invalidate(); return; }
                if (CloseRect(hit).Contains(pt)) { WidgetStore.Remove(hit.Type); _hover = null; Invalidate(); return; }
            }
            if (PinRect(hit).Contains(pt)) { WidgetStore.BringToFront(hit); _host.Toast(T("start.widgetPinned"), "success"); Invalidate(); return; }
            if (CloseRect(hit).Contains(pt)) { WidgetStore.Remove(hit.Type); _hover = null; Invalidate(); return; }

            // favorite rows
            if (hit.Type == "favorites")
            {
                foreach (var fh in _favHits)
                {
                    if (!fh.Rect.Contains(pt)) continue;
                    OpenFavorite(fh.Item);
                    return;
                }
                if (new Rectangle(hit.X + hit.W - 120, hit.Y + 8, 110, 30).Contains(pt)) { _ = AddLocalModAsync(); return; }
            }
            if (hit.Type == "modpack")
            {
                if (new Rectangle(hit.X + hit.W - 114, hit.Y + 8, 104, 30).Contains(pt)) { _host.Navigate("download/modpacks"); return; }
                foreach (var ph in _packHits)
                {
                    if (ph.CopyRect.Contains(pt)) { _ = CopyZipAsync(ph.Rec); return; }
                    if (ph.DelRect.Contains(pt)) { App.RemovePack(ph.Rec); Invalidate(); return; }
                    if (ph.Rect.Contains(pt)) { _host.Navigate("download/modpacks"); return; }
                }
            }

            // start drag / resize
            _drag = hit;
            _hover = hit;
            _resizing = GripRect(hit).Contains(pt);
            _startMouse = pt;
            _startRect = new Rectangle(hit.X, hit.Y, hit.W, hit.H);
            _moved = false;
            WidgetStore.BringToFront(hit);
            Capture = true;
            Cursor = _resizing ? Cursors.SizeNWSE : Cursors.SizeAll;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (_pressedAdd) { _pressedAdd = false; if (_addRect.Contains(e.Location)) AddWidgetRequested?.Invoke(); return; }
            if (_pressedReset)
            {
                _pressedReset = false;
                if (!_resetRect.Contains(e.Location)) return;
                if (_host.Confirm(T("start.resetWidgetsTitle"), T("start.resetWidgetsBody"), T("start.resetWidgetsConfirm")))
                {
                    WidgetStore.Reset();
                    _host.Toast(T("start.widgetsReset"), "success");
                }
                return;
            }
            if (_drag is not null)
            {
                var moved = _moved;
                _drag = null;
                _resizing = false;
                Capture = false;
                if (moved) { WidgetStore.Save(); WidgetStore.RaiseChanged(); }
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        private void OpenFavorite(FavItem fav)
        {
            switch (fav.Type)
            {
                case "version":
                    if (!string.IsNullOrEmpty(fav.Key) && App.InstalledVersions.Contains(fav.Key))
                    {
                        App.Store.SelectedVersion = fav.Key;
                        App.SaveLocal();
                        App.RaiseVersions();
                        _host.Toast(T("fav.launchSet", ("name", fav.Key)), "success");
                    }
                    else { _host.Navigate("download/vanilla"); }
                    break;
                case "shader": _host.Navigate("download/shaders"); break;
                case "datapack": _host.Navigate("download/mods"); break;
                case "modpack": _host.Navigate("download/modpacks"); break;
                case "mod":
                case "localmod":
                default: _host.Navigate("download/mods"); break;
            }
        }

        private async Task AddLocalModAsync()
        {
            try
            {
                var res = await _host.Bridge.RequestAsync("pick-local-mod", null, new[] { "local-mod-picked" }, 120000);
                if (!res.Bool("ok"))
                {
                    if (!res.Bool("cancelled")) _host.Toast(T("fav.pickFailed"), "error");
                    return;
                }
                var name = res.Str("name", "mod.jar");
                var path = res.Str("path", "");
                var added = App.ToggleFavorite(new FavItem { Type = "localmod", Key = "localmod:" + path, Title = name, Path = path, AddedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
                if (added) _host.Toast(T("fav.localAdded", ("name", name)), "success");
                Invalidate();
            }
            catch (Exception ex) { _host.Toast(T("fav.pickFailed") + "：" + ex.Message, "error"); }
        }

        private async Task CopyZipAsync(PackRecord rec)
        {
            if (string.IsNullOrEmpty(rec.ZipPath) || !File.Exists(rec.ZipPath))
            {
                _host.Toast(T("fav.copyZipFail"), "error");
                return;
            }
            try
            {
                var res = await _host.Bridge.RequestAsync("copy-file", new { path = rec.ZipPath }, new[] { "file-copied" }, 180000);
                if (res.Bool("ok")) _host.Toast(T("fav.copyZipOk", ("path", res.Str("path", rec.ZipPath))), "success");
                else if (!res.Bool("cancelled")) _host.Toast(T("fav.copyZipFail"), "error");
            }
            catch (Exception ex) { _host.Toast(T("fav.copyZipFail") + "：" + ex.Message, "error"); }
        }
    }

    /// <summary>圆形头像：优先显示上传的离线头像图片，否则按离线用户名生成像素脸。</summary>
    private sealed class AvatarView : Control
    {
        private string _name;
        public AvatarView(string name, int size)
        {
            _name = name ?? "";
            Size = new Size(size, size);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }
        public void SetName(string name) { _name = name; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0, 0, Width, Height);
            using var path = Ui.Round(r, Width / 2f);
            var old = g.Clip; g.SetClip(path);
            g.Clear(ThemeManager.Pal.CardAlt);
            var file = App.OfflineAvatarPath(_name);
            Image? img = null;
            if (!string.IsNullOrEmpty(file) && File.Exists(file))
            {
                try { img = Image.FromFile(file); } catch { img = null; }
            }
            if (img is not null) { AvatarPainter.DrawImageCover(g, img, r); img.Dispose(); }
            else AvatarPainter.DrawOfflineFace(g, r, _name);
            g.Clip = old;
            using var pen = new Pen(ThemeManager.Pal.Border, 1.2f);
            g.DrawEllipse(pen, 1, 1, Width - 2, Height - 2);
        }
    }
}

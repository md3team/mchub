using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text.Json;
using MChub.App.Pages;

namespace MChub.App;

/// <summary>原生桌面壳主窗口：自绘顶栏 + 左侧导航 + 页面宿主 + 启动闪屏 + Toast。</summary>
public sealed class MainForm : Form, IWindowHost, IPageHost, IMessageFilter
{
    public const string AppVersion = "v9.3.0";

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int WM_HOTKEY = 0x0312;
    private const int WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204, WM_KEYDOWN = 0x0100;
    private const int HTCAPTION = 2;
    private const int HotkeyOverlay = 0x4D43;
    private const int HotkeyOverlayAlt = 0x4D44;
    private const uint MOD_SHIFT = 0x0004, MOD_CONTROL = 0x0002, MOD_ALT = 0x0001;
    private const uint VK_TAB = 0x09, VK_O = 0x4F;
    private OverlayForm? _overlay;
    private System.Windows.Forms.Timer? _worldTimer;
    private int _worldTicks;
    private int _clickCount;
    private DateTime _clickAt = DateTime.MinValue;
    private DateTime _lastActivityGame = DateTime.MinValue;

    private readonly TopBar _top;
    private readonly NavSidebar _nav;
    private readonly Panel _host;
    private readonly ToastPanel _toast;
    private readonly Panel _splash;
    private readonly System.Windows.Forms.Timer _toastTimer;
    private readonly System.Windows.Forms.Timer _splashTimer;
    private readonly System.Windows.Forms.Timer _presenceTimer;
    private readonly Dictionary<string, PageBase> _pages = new();
    private PageBase? _current;
    private string _route = "";
    private Bridge _bridge = null!;
    private BridgeService? _service;
    private bool _booted;
    private string _splashText = "";
    private DateTime _bootAt;
    private bool _firstShow = true;
    private readonly float _dpiK = 1f;

    public Bridge Bridge => _bridge;
    public Form Window => this;

    public MainForm()
    {
        var p = ThemeManager.Pal;
        Text = "MChub";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = p.Bg;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        Font = Ui.F(9.5f);
        Icon = AppIcon.WindowIcon();
        // issue #9：DPI 感知后按系统缩放比放大窗口尺寸，保持与 96 DPI 设计稿一致的逻辑大小（文字不再被位图拉伸）。
        try { _dpiK = Math.Max(1f, DeviceDpi / 96f); } catch { _dpiK = 1f; }
        MinimumSize = new Size((int)Math.Round(1020 * _dpiK), (int)Math.Round(680 * _dpiK));
        MaximizedBounds = Screen.FromPoint(Cursor.Position).WorkingArea;
        try
        {
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            var w = Math.Clamp((int)Math.Round((App.Config.WindowWidth > 0 ? App.Config.WindowWidth : 1280) * _dpiK), MinimumSize.Width, wa.Width);
            var h = Math.Clamp((int)Math.Round((App.Config.WindowHeight > 0 ? App.Config.WindowHeight : 860) * _dpiK), MinimumSize.Height, Math.Min(wa.Height - 8, (int)Math.Round(1000 * _dpiK)));
            var x = App.Config.WindowX >= 0 && App.Config.WindowX + 200 < wa.Right ? App.Config.WindowX : wa.Left + (wa.Width - w) / 2;
            var y = App.Config.WindowY >= 0 && App.Config.WindowY + 120 < wa.Bottom ? App.Config.WindowY : Math.Max(wa.Top, wa.Top + (wa.Height - h) / 2);
            if (x < wa.Left - 10) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            if (x + w > wa.Right) x = Math.Max(wa.Left, wa.Right - w);
            if (y + h > wa.Bottom) y = Math.Max(wa.Top, wa.Bottom - h);
            Bounds = new Rectangle(x, y, w, h);
            if (App.Config.WindowMaximized) WindowState = FormWindowState.Maximized;
        }
        catch { Size = new Size((int)Math.Round(1280 * _dpiK), (int)Math.Round(860 * _dpiK)); }

        _host = new Panel { Dock = DockStyle.Fill, BackColor = p.Bg };
        _nav = new NavSidebar();
        _top = new TopBar { Version = AppVersion };
        _toast = new ToastPanel();
        Controls.Add(_host);
        Controls.Add(_nav);
        Controls.Add(_top);

        _toastTimer = new System.Windows.Forms.Timer { Interval = 2800 };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); _toast.Visible = false; };
        _splashTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _splashTimer.Tick += (_, _) => { _splashTimer.Stop(); FinishSplash(); };
        _presenceTimer = new System.Windows.Forms.Timer { Interval = 35000 };
        _presenceTimer.Tick += (_, _) => { _ = App.ReportOnlineStatusAsync(); };
        _presenceTimer.Start();

        _splash = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        _splash.Paint += SplashPaint;
        Controls.Add(_splash);
        _splash.BringToFront();

        _top.MinimizeClicked += () => WindowState = FormWindowState.Minimized;
        _top.MaximizeClicked += ToggleMaximizeWindow;
        _top.CloseClicked += Close;
        _top.DragRequested += BeginWindowDrag;
        _nav.NavigateRequested += r => Navigate(r);
        _nav.AccountRequested += OnAccountNav;
        _nav.SettingsRequested += () => Navigate("settings");

        ThemeManager.Changed += OnThemeChanged;
        I18n.Changed += OnLangChanged;
        App.UserChanged += OnUserChanged;
        App.SettingsChanged += OnSettingsChanged;
        App.VersionsChanged += OnVersionsChanged;

        Deactivate += (_, _) => { if (!IsDisposed) _splash.Invalidate(); };
        Resize += (_, _) => { _top.IsMaximized = WindowState == FormWindowState.Maximized; _top.Invalidate(); if (_splash.Visible) _splash.Invalidate(); };
        FormClosing += OnFormClosing;
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F5 && _booted) { _ = RefreshVersionsAsync(); if (_current is not null) _current.Rebuild(); }
            else if (e.KeyCode == Keys.Tab && e.Modifiers == Keys.Shift && _booted) { ToggleOverlay(); e.Handled = true; e.SuppressKeyPress = true; }
        };
        try { Application.AddMessageFilter(this); } catch { }
    }

    // ------------------------------------------------------------ IWindowHost
    public IWin32Window AsWindow => this;
    public void MinimizeWindow() => WindowState = FormWindowState.Minimized;

    public void ToggleMaximizeWindow()
    {
        WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        _top.IsMaximized = WindowState == FormWindowState.Maximized;
        _top.Invalidate();
    }

    public void CloseWindow() => Close();

    public void BeginWindowDrag()
    {
        try
        {
            if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
                var pt = Cursor.Position;
                Location = new Point(pt.X - Width / 2, 30);
            }
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
        }
        catch { }
    }

    // ------------------------------------------------------------ lifecycle
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        TryRegisterHotkeys();
        _bridge = new Bridge(json =>
        {
            try { _service?.OnMessage(json); }
            catch (Exception ex) { Debug.WriteLine("bridge err: " + ex.Message); }
        });
        _bridge.OnMessage += OnBridgeMessage;
        _service = new BridgeService(json =>
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired) { try { BeginInvoke(new Action(() => _bridge.Handle(json))); } catch { } }
            else _bridge.Handle(json);
        }, App.Config, this);
        App.Bridge = _bridge;
    }

    // ------------------------------------------------------------ v9：叠加页热键 / 连点计数 / 世界计时
    private void TryRegisterHotkeys()
    {
        try
        {
            if (!RegisterHotKey(Handle, HotkeyOverlay, MOD_SHIFT, VK_TAB))
                RegisterHotKey(Handle, HotkeyOverlayAlt, MOD_CONTROL | MOD_ALT, VK_O);
        }
        catch { }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && _booted)
        {
            var id = m.WParam.ToInt32();
            if (id == HotkeyOverlay || id == HotkeyOverlayAlt) { ToggleOverlay(); return; }
        }
        base.WndProc(ref m);
    }

    /// <summary>全局热键失败时的兜底：窗口内 Shift+Tab 也可呼出叠加页。</summary>
    public bool PreFilterMessage(ref Message m)
    {
        try
        {
            if (!_booted || IsDisposed) return false;
            if (m.Msg == WM_LBUTTONDOWN || m.Msg == WM_RBUTTONDOWN || m.Msg == WM_KEYDOWN)
            {
                var now = DateTime.Now;
                if ((now - _clickAt).TotalSeconds > 3) _clickCount = 0;
                _clickAt = now;
                _clickCount++;
                if (_clickCount >= 100)
                {
                    _clickCount = 0;
                    _ = App.ReportGrowthEventAsync("click", 100);
                }
            }
        }
        catch { }
        return false;
    }

    /// <summary>呼出 / 关闭游戏内叠加页（Shift+Tab 或账号菜单）。</summary>
    public void ToggleOverlay()
    {
        if (_overlay is null || _overlay.IsDisposed) _overlay = new OverlayForm(this);
        _overlay.Toggle();
    }

    /// <summary>从叠加页返回主界面。</summary>
    public void ShowFromOverlay()
    {
        try
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Show(); Activate(); BringToFront();
        }
        catch { }
    }

    private void StartWorldTimer()
    {
        StopWorldTimer();
        _worldTicks = 0;
        _lastActivityGame = DateTime.Now;
        _worldTimer = new System.Windows.Forms.Timer { Interval = 60000 };
        _worldTimer.Tick += async (_, _) =>
        {
            if (!App.GameRunning) { StopWorldTimer(); return; }
            _worldTicks++;
            try { await App.ReportWorldAsync(1); } catch { }
        };
        _worldTimer.Start();
    }

    private void StopWorldTimer()
    {
        try { _worldTimer?.Stop(); _worldTimer?.Dispose(); } catch { }
        _worldTimer = null;
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!_firstShow) return;
        _firstShow = false;
        _bootAt = DateTime.UtcNow;
        _splashText = I18n.T("start.defaultSlogan");
        _ = BootAsync();
    }

    private async Task BootAsync()
    {
        try
        {
            var sloganTask = LoadSloganAsync();
            var statusTask = SafeReq("status", 10000);
            var versionsTask = SafeReq("list-versions", 10000);
            var userTask = RestoreUserAsync();
            await Task.WhenAll(statusTask, versionsTask, userTask);
            try
            {
                var slogan = await sloganTask;
                if (!string.IsNullOrWhiteSpace(slogan)) { _splashText = slogan!; try { _splash.Invalidate(); } catch { } }
            }
            catch { }
            var elapsed = (DateTime.UtcNow - _bootAt).TotalMilliseconds;
            var wait = (int)Math.Max(0, 1300 - elapsed);
            if (wait > 0) await Task.Delay(wait);
        }
        catch (Exception ex)
        {
            Debug.WriteLine("boot err: " + ex);
        }
        FinishSplash();
    }

    private void FinishSplash()
    {
        if (_booted || IsDisposed) return;
        _booted = true;
        _splash.Visible = false;
        Navigate("start");
    }

    private async Task<JsonElement?> SafeReq(string cmd, int timeoutMs)
    {
        try { return await _bridge.RequestAsync(cmd, null, null, timeoutMs); }
        catch { return null; }
    }

    private async Task<string?> LoadSloganAsync()
    {
        try
        {
            if (!App.Store.Settings.ShowTerms) return I18n.T("start.defaultSlogan");
            var q = "api/terms/random?category=auto&includeReligion=" + (App.Store.Settings.ShowReligionTerms ? "true" : "false");
            var res = await App.Api.SendAsync(HttpMethod.Get, q, null, auth: false, timeoutMs: 5000);
            var text = res.Str("text");
            if (string.IsNullOrWhiteSpace(text)) text = (res.Get("data") is { } d ? d.Str("text") : "");
            return string.IsNullOrWhiteSpace(text) ? I18n.T("start.defaultSlogan") : text;
        }
        catch { return I18n.T("start.defaultSlogan"); }
    }

    private async Task RestoreUserAsync()
    {
        if (string.IsNullOrWhiteSpace(App.Api.Token)) return;
        try
        {
            var me = await App.Api.SendAsync(HttpMethod.Get, "api/me");
            var data = me.Get("data") ?? me;
            var u = AuthUser.From(data);
            App.ApplyUser(u);
            App.Store.Settings.ShowReligionTerms = data.Bool("showReligionTerms", data.Bool("settingsShowReligionTerms", App.Store.Settings.ShowReligionTerms));
            App.SaveLocal();
            await AfterLoginAsync();
        }
        catch (Exception ex) when (ex is ApiException ae && (ae.Status == 401 || ae.Status == 403 || ae.Status == 404))
        {
            // 旧 token 失效：保留记住的账号信息，但清除活动状态
            App.Api.Token = "";
            App.Api.RefreshToken = "";
            App.ApplyUser(null);
        }
        catch { }
    }

    public async Task AfterLoginAsync()
    {
        ApplyUserTheme();
        await SyncAfterLoginAsync();
        _ = App.ReportOnlineStatusAsync();
        _ = App.FetchGrowthAsync();
        try { _nav.Invalidate(); _top.Crumb = CrumbFor(_route); _top.Invalidate(); } catch { }
        if (_current is not null) _current.Rebuild();
        if (App.User is not null && !App.User.RulesAccepted)
            await ShowRulesDialogAsync(requireAccept: true);
    }

    /// <summary>社区规则与隐私协议：首次登录/注册后必须阅读并同意；也供账号菜单随时查看。</summary>
    public async Task ShowRulesDialogAsync(bool requireAccept = false)
    {
        try
        {
            var legal = await App.Api.SendAsync(HttpMethod.Get, "api/legal", null, auth: false, timeoutMs: 8000);
            var accepted = RulesDialog.Show(this, legal, requireAccept);
            if (requireAccept && !accepted)
            {
                Toast("需同意《MD3 MChub 社区规则》与《MD3 MChub 隐私协议》后才能继续使用，已退出登录。", "warn");
                DoLogout();
                return;
            }
            if (accepted && requireAccept)
            {
                try
                {
                    await App.Api.SendAsync(HttpMethod.Post, "api/me/rules/accept", new { });
                    await App.RefreshMeAsync();
                    Toast("已同意《MD3 MChub 社区规则》与《MD3 MChub 隐私协议》。", "success");
                    if (_current is not null) _current.Rebuild();
                }
                catch (Exception ex) { Toast("提交规则同意失败：" + ex.Message, "error"); }
            }
        }
        catch (Exception ex)
        {
            Toast("加载社区规则失败：" + ex.Message, "error");
            if (requireAccept) MessageBox.Show(this, "无法加载社区规则与隐私协议，请检查网络后重试。", "MChub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task SyncAfterLoginAsync()
    {
        try { await App.SyncFavoritesPullAsync(); } catch { }
        try { await App.SyncOfflineAvatarsAsync(); } catch { }
    }

    private void ApplyUserTheme()
    {
        ThemeManager.Set(App.Store.Settings.ThemeColor, App.Store.Settings.BackgroundId, App.Support);
    }

    private async Task RefreshVersionsAsync()
    {
        try
        {
            var res = await _bridge.RequestAsync("list-versions", null, null, 15000);
            var list = new List<string>();
            foreach (var v in res.Arr("versions"))
            {
                var id = v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.Str("id");
                if (!string.IsNullOrWhiteSpace(id)) list.Add(id);
            }
            App.InstalledVersions = list;
            App.VersionsLoaded = true;
            if (string.IsNullOrWhiteSpace(App.Store.SelectedVersion) || !list.Contains(App.Store.SelectedVersion))
            {
                App.Store.SelectedVersion = list.FirstOrDefault() ?? "";
                App.SaveLocal();
            }
            App.RaiseVersions();
        }
        catch { }
    }

    // ------------------------------------------------------------ events / chrome
    private void OnThemeChanged()
    {
        try
        {
            var p = ThemeManager.Pal;
            BackColor = p.Bg;
            _host.BackColor = p.Bg;
            _nav.BackColor = p.Card;
            _top.BackColor = p.TitleBar;
            _nav.Invalidate();
            _top.Invalidate();
            if (_current is not null && _current.Visible) _current.Rebuild();
            _toast.Invalidate();
            Invalidate();
        }
        catch { }
    }

    private void OnLangChanged()
    {
        try
        {
            _nav.Invalidate();
            _top.Crumb = CrumbFor(_route);
            _top.Invalidate();
            if (_current is not null && _current.Visible) _current.Rebuild();
        }
        catch { }
    }

    private void OnUserChanged()
    {
        try { _nav.Invalidate(); } catch { }
        if (!_booted) return;
        _ = SyncAfterLoginAsync();
    }

    private void OnSettingsChanged()
    {
        try
        {
            ApplyUserTheme();
            _nav.Invalidate();
            _top.Crumb = CrumbFor(_route);
            _top.Invalidate();
            if (_current is not null && _current.Visible) _current.Rebuild();
        }
        catch { }
    }

    private void OnVersionsChanged()
    {
        try { if (_current is PageBase && _current.Visible && _current is not StartPage) _current.Rebuild(); } catch { }
    }

    private void OnAccountNav()
    {
        if (App.User is null) { ShowLogin(); return; }
        ShowAccountMenu();
    }

    public void ShowAccountMenu()
    {
        var cms = new ContextMenuStrip { Font = Ui.F(9.6f), ShowImageMargin = false };
        var u = App.User;
        if (u is not null)
        {
            var head = new ToolStripMenuItem((string.IsNullOrWhiteSpace(u.Nickname) ? u.Username : u.Nickname) + "  #" + u.Uid + "  ·  Lv." + u.Level) { Enabled = false };
            cms.Items.Add(head);
            cms.Items.Add(new ToolStripSeparator());
            cms.Items.Add(Ui.T("nav.profile"), null, (_, _) => OpenProfile(u.Username));
            cms.Items.Add(Ui.T("nav.settings"), null, (_, _) => Navigate("settings", "account"));
            cms.Items.Add("游戏内叠加页（Shift+Tab）", null, (_, _) => ToggleOverlay());
            cms.Items.Add("社区规则与隐私协议", null, (_, _) => _ = ShowRulesDialogAsync(requireAccept: false));
            cms.Items.Add(new ToolStripSeparator());
            cms.Items.Add(Ui.T("settings.logout"), null, (_, _) => DoLogout());
        }
        else
        {
            cms.Items.Add(Ui.T("nav.login"), null, (_, _) => ShowLogin());
        }
        cms.Show(Cursor.Position);
    }

    public async void DoLogout()
    {
        try { await App.Api.SendAsync(HttpMethod.Post, "api/auth/logout", null, true, 5000); } catch { }
        var email = App.User?.Email ?? App.Store.ActiveEmail;
        var acc = App.Store.Accounts.FirstOrDefault(a => a.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
        if (acc is not null) { acc.Token = ""; acc.RefreshToken = ""; }
        App.Store.ActiveEmail = "";
        App.Api.Token = "";
        App.Api.RefreshToken = "";
        App.ApplyUser(null);
        App.SaveLocal();
        ApplyUserTheme();
        Toast(Ui.T("settings.logoutDone"));
        if (_current is not null) _current.Rebuild();
        _nav.Invalidate();
    }

    // ------------------------------------------------------------ navigation
    public string CurrentRoute => _route;

    private static string CrumbFor(string route)
    {
        return route switch
        {
            "start" => I18n.T("nav.start"),
            "download/vanilla" => I18n.T("nav.vanilla"),
            "download/versions" => I18n.T("nav.versions"),
            "download/shaders" => I18n.T("nav.shaders"),
            "download/modpacks" => I18n.T("nav.modpacks"),
            "download/mods" => I18n.T("nav.mods"),
            "rooms" => I18n.T("nav.rooms"),
            "hub" => I18n.T("nav.hub"),
            "channel/mail" => I18n.T("nav.mail"),
            "channel/forum" => I18n.T("nav.forum"),
            "channel/social" => "社交",
            "channel/friends" => "社交",
            "channel/plaza" => "社交 · 群组",
            "channel/news" => "MC 新闻",
            "settings" => I18n.T("nav.settings"),
            "profile" => I18n.T("nav.profile"),
            "about" => I18n.T("nav.about"),
            _ => "",
        };
    }

    private PageBase CreatePage(string route)
    {
        return route switch
        {
            "start" => new StartPage(this),
            "download/vanilla" => new VanillaPage(this),
            "download/versions" => new VersionsPage(this),
            "download/shaders" => new StorePage(this, "shader"),
            "download/modpacks" => new StorePage(this, "modpack"),
            "download/mods" => new StorePage(this, "mods"),
            "rooms" => new RoomsPage(this),
            "hub" => new FriendsPage(this, hub: true),
            "channel/mail" => new MailPage(this),
            "channel/forum" => new ForumPage(this),
            "channel/friends" => new FriendsPage(this),
            "channel/social" => new FriendsPage(this),
            "channel/plaza" => new FriendsPage(this),
            "channel/news" => new NewsPage(this),
            "settings" => new SettingsPage(this),
            "profile" => new ProfilePage(this),
            "about" => new AboutPage(this),
            _ => new StartPage(this),
        };
    }

    public void Navigate(string route, object? arg = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(route)) route = "start";
            if (!_pages.TryGetValue(route, out var page))
            {
                page = CreatePage(route);
                page.Visible = false;
                page.Dock = DockStyle.Fill;
                _host.Controls.Add(page);
                _pages[route] = page;
            }
            if (_current is not null && !ReferenceEquals(_current, page))
            {
                _current.OnHide();
                _current.Visible = false;
            }
            _current = page;
            _route = route;
            page.Visible = true;
            page.BringToFront();
            _nav.SetRoute(route);
            _top.Crumb = CrumbFor(route);
            _top.Invalidate();
            page.OnShow(arg);
        }
        catch (Exception ex)
        {
            Toast("页面打开失败：" + ex.Message, "error");
        }
    }

    public void OpenProfile(string? username = null)
    {
        if (string.IsNullOrWhiteSpace(username)) username = App.User?.Username ?? "";
        Navigate("profile", username);
    }

    public void ShowLogin()
    {
        using var dlg = new LoginDialog(this);
        var r = dlg.ShowDialog(this);
        if (dlg.LoggedIn)
        {
            Toast(Ui.T("login.success", ("name", App.User?.Username ?? "")));
            _ = AfterLoginAsync();
        }
    }

    public void RefreshChrome()
    {
        try
        {
            _top.Version = AppVersion;
            _top.Crumb = CrumbFor(_route);
            _top.Invalidate();
            _nav.Invalidate();
        }
        catch { }
    }

    // ------------------------------------------------------------ IPageHost
    public void Toast(string text, string kind = "info")
    {
        try
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired) { BeginInvoke(new Action(() => Toast(text, kind))); return; }
            _toast.SetToast(text ?? "", kind is "error" or "warn");
            _toast.Visible = true;
            _toast.BringToFront();
            _toastTimer.Stop();
            _toastTimer.Start();
        }
        catch { }
    }

    public bool Confirm(string title, string text, string okText = "", bool danger = false)
        => ConfirmDialog.Ask(this, title, text, okText, "", danger);

    public string? Prompt(string title, string label, string initial = "", bool password = false)
        => InputDialog.Ask(this, title, label, initial, password);

    // ------------------------------------------------------------ bridge messages
    private void OnBridgeMessage(JsonElement root)
    {
        var type = root.Str("type");
        if (string.IsNullOrEmpty(type) || type == "status" && root.Get("id") is not null) { }

        switch (type)
        {
            case "status":
            {
                var d = root.Get("data") ?? root;
                App.GameRunning = d.Bool("gameRunning");
                App.RunningVersion = d.Str("gameVersion", "");
                if (string.IsNullOrEmpty(App.RunningVersion)) App.RunningVersion = null;
                if (!App.GameRunning) { App.GameStarting = false; App.GameStopping = false; }
                App.InstallBusy = d.Bool("isInstalling");
                App.RaiseGame();
                App.RaiseInstall();
                break;
            }
            case "versions":
            {
                var list = new List<string>();
                foreach (var v in root.Arr("versions"))
                {
                    var id = v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.Str("id");
                    if (!string.IsNullOrWhiteSpace(id)) list.Add(id);
                }
                App.InstalledVersions = list;
                App.VersionsLoaded = true;
                App.RaiseVersions();
                break;
            }
            case "launch-start":
                App.GameStarting = true; App.GameStopping = false; App.LaunchMessage = "";
                App.RunningVersion = root.Str("versionId", "");
                App.GameLog.Clear();
                App.RaiseGame();
                break;
            case "launch-phase":
                App.LaunchMessage = root.Str("message", "");
                App.RaiseGame();
                break;
            case "game-started":
                App.GameRunning = true; App.GameStarting = false; App.GameStopping = false;
                App.RunningVersion = root.Str("versionId", "");
                App.LaunchMessage = "";
                App.RaiseGame();
                _ = App.ReportOnlineStatusAsync();
                StartWorldTimer();
                _ = App.ReportLaunchAsync();
                Toast(I18n.T("start.gameStarted", ("version", App.RunningVersion ?? "")));
                break;
            case "game-log":
                App.AppendGameLog(root.StrList("lines"));
                App.RaiseGame();
                break;
            case "game-stopping":
                App.GameStopping = true;
                App.RaiseGame();
                break;
            case "game-exited":
                App.GameRunning = false; App.GameStarting = false; App.GameStopping = false;
                App.RunningVersion = null;
                App.RaiseGame();
                StopWorldTimer();
                _ = App.ReportOnlineStatusAsync();
                if (!root.Bool("cancelled"))
                    Toast(I18n.T("start.gameExited", ("code", root.Str("code", "0"))));
                break;
            case "launch-error":
                App.GameStarting = false; App.GameStopping = false;
                App.LaunchMessage = root.Str("message", "");
                App.RaiseGame();
                Toast(root.Str("message", I18n.T("start.launchFailed")), "error");
                break;
            case "install-start":
                App.InstallBusy = true; App.InstallDone = false; App.InstallError = "";
                App.InstallVersion = root.Str("versionId", ""); App.InstallFraction = 0; App.InstallMessage = "";
                App.RaiseInstall();
                break;
            case "install-phase":
            case "install-progress":
                App.InstallMessage = root.Str("message", App.InstallMessage);
                App.InstallPhase = root.Str("phase", App.InstallPhase);
                App.InstallFraction = root.Dbl("fraction", App.InstallFraction);
                App.RaiseInstall();
                break;
            case "install-done":
                App.InstallBusy = false; App.InstallDone = true;
                App.InstallError = root.Str("error", "");
                if (root.Bool("success")) App.InstallFraction = 1;
                App.RaiseInstall();
                if (root.Bool("success")) { _ = RefreshVersionsAsync(); Toast(I18n.T("store.installDone", ("name", App.InstallVersion), ("version", App.InstallVersion))); }
                else if (!string.IsNullOrEmpty(App.InstallError)) Toast(App.InstallError, "error");
                break;
            case "install-cancelled":
                App.InstallBusy = false; App.InstallMessage = "";
                App.RaiseInstall();
                Toast(I18n.T("store.cancelled"));
                break;
            case "loader-start":
                App.LoaderBusy = true; App.LoaderFraction = 0; App.LoaderMessage = "";
                App.LoaderVersionId = root.Str("versionId", "");
                App.RaiseInstall();
                break;
            case "loader-progress":
                App.LoaderMessage = root.Str("message", App.LoaderMessage);
                var fr = root.Get("fraction");
                if (fr is { ValueKind: JsonValueKind.Number }) App.LoaderFraction = fr.Value.GetDouble();
                App.RaiseInstall();
                break;
            case "loader-done":
                App.LoaderBusy = false;
                App.RaiseInstall();
                if (root.Bool("ok"))
                {
                    _ = RefreshVersionsAsync();
                    Toast(I18n.T("versions.loaderDone", ("loader", root.Str("loader", "")), ("version", root.Str("versionIdResult", App.LoaderVersionId))));
                }
                else Toast(root.Str("error", root.Str("message", "")), "error");
                break;
            case "modpack-progress":
                App.ModpackBusy = true;
                App.ModpackMessage = root.Str("message", App.ModpackMessage);
                App.ModpackFraction = root.Dbl("fraction", App.ModpackFraction);
                App.RaiseInstall();
                break;
            case "modpack-done":
                App.ModpackBusy = false;
                App.RaiseInstall();
                if (root.Bool("ok"))
                {
                    App.RecordPack(new PackRecord { Kind = "modpack", VersionId = root.Str("versionId", ""), Name = root.Str("name", root.Str("versionId", "")), ZipPath = root.Str("zipPath", "") });
                    _ = RefreshVersionsAsync();
                    Toast(I18n.T("store.modpackInstalled", ("version", root.Str("versionId", ""))));
                }
                else if (!root.Bool("cancelled")) Toast(root.Str("error", root.Str("message", "")), "error");
                break;
            case "version-imported":
                if (root.Bool("ok"))
                {
                    var vid = root.Str("versionId", "");
                    var zip = root.Str("zipPath", "");
                    App.RecordPack(new PackRecord { Kind = "import", VersionId = vid, Name = vid, ZipPath = zip, VersionDir = root.Str("versionDir", "") });
                    _ = RefreshVersionsAsync();
                    Toast(I18n.T("store.importDone", ("version", vid)));
                }
                else if (!root.Bool("cancelled")) Toast(root.Str("error", root.Str("message", "")), "error");
                break;
            case "version-exported":
                if (root.Bool("ok"))
                {
                    var vid = root.Str("versionId", "");
                    App.RecordPack(new PackRecord { Kind = "export", VersionId = vid, Name = vid, ZipPath = root.Str("path", "") });
                    Toast(I18n.T("store.exportDone", ("version", vid)));
                }
                else Toast(root.Str("error", root.Str("message", "")), "error");
                break;
            case "pcl-launched":
                Toast(I18n.T("start.pclLaunched"));
                break;
            case "pcl-launch-error":
                Toast(root.Str("message", ""), "error");
                break;
            case "local-mod-picked":
            case "local-mod-installed":
            case "local-files":
            case "file-copied":
            case "file-revealed":
            case "clipboard-copied":
            case "upload-ready":
            case "upload-ack":
            case "upload-done":
                break;
            case "error":
                Toast(root.Str("message", "操作失败"), "error");
                break;
        }
        _top.Crumb = CrumbFor(_route);
        _top.Invalidate();
    }

    // ------------------------------------------------------------ painting
    private void SplashPaint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = ThemeManager.Pal;
        var (from, to, _) = Background();
        using (var lg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, _splash.Width), Math.Max(1, _splash.Height)), from, to, 30f))
            g.FillRectangle(lg, _splash.ClientRectangle);
        var w = _splash.Width; var h = _splash.Height;
        // 柔光圆
        using (var b1 = new SolidBrush(ThemeManager.Alpha(p.Accent, 16))) g.FillEllipse(b1, w - 420, -160, 520, 520);
        using (var b2 = new SolidBrush(ThemeManager.Alpha(p.Accent2, 18))) g.FillEllipse(b2, -180, h - 320, 420, 420);

        var img = AppIcon.Large;
        var cx = w / 2f; var cy = h / 2f - 70f;
        if (img is not null)
        {
            var old = g.InterpolationMode; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, cx - 48, cy - 70, 96, 96);
            g.InterpolationMode = old;
        }
        using (var f = Ui.F(28f, true)) Ui.Text(g, "MChub", f, p.Text, new RectangleF(0, cy + 34, w, 50), StringAlignment.Center, StringAlignment.Center);
        var chip = AppVersion;
        var cw = TextRenderer.MeasureText(chip, Ui.F(9f, true)).Width + 22;
        var cr = new RectangleF(cx - cw / 2f, cy + 86, cw, 24);
        Ui.FillRound(g, cr, ThemeManager.Alpha(p.Accent, 26), 12);
        using (var f = Ui.F(9f, true)) Ui.Text(g, chip, f, p.Accent, cr, StringAlignment.Center, StringAlignment.Center);
        using (var f = Ui.F(11f)) Ui.Text(g, _splashText, f, p.Muted, new RectangleF(0, cy + 128, w, 34), StringAlignment.Center, StringAlignment.Center);
        using (var f = Ui.F(9f)) Ui.Text(g, I18n.T("splash.loading"), f, p.Faint, new RectangleF(0, h - 54, w, 24), StringAlignment.Center, StringAlignment.Center);
        using (var f = Ui.F(8.5f)) Ui.Text(g, "MChub " + AppVersion + " · MD3 团队", f, p.Faint, new RectangleF(0, h - 32, w, 20), StringAlignment.Center, StringAlignment.Center);
    }

    private (Color From, Color To, Color Accent) Background()
    {
        var p = ThemeManager.Pal;
        var (from, to) = ThemeManager.BackgroundColors(App.Store.Settings.BackgroundId, p);
        return (from, to, p.Accent);
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        try
        {
            if (WindowState == FormWindowState.Normal)
            {
                App.Config.WindowX = Left; App.Config.WindowY = Top;
                App.Config.WindowWidth = (int)Math.Round(Width / _dpiK); App.Config.WindowHeight = (int)Math.Round(Height / _dpiK);
            }
            App.Config.WindowMaximized = WindowState == FormWindowState.Maximized;
            App.Config.Save();
            App.SaveLocal();
        }
        catch { }
        try { UnregisterHotKey(Handle, HotkeyOverlay); UnregisterHotKey(Handle, HotkeyOverlayAlt); } catch { }
        try { Application.RemoveMessageFilter(this); } catch { }
        try { StopWorldTimer(); } catch { }
        try { _overlay?.ForceClose(); _overlay?.Dispose(); } catch { }
        try { _service?.Dispose(); } catch { }
        try { _toastTimer.Dispose(); _splashTimer.Dispose(); _presenceTimer.Dispose(); } catch { }
    }
}

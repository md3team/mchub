using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace MChub.Desktop;

/// <summary>窗口控制接口：桥命令 window{action} 调用（最小化/最大化/关闭/拖动）。</summary>
public interface IWindowController
{
    void MinimizeWindow();

    void ToggleMaximizeWindow();

    void CloseWindow();

    void BeginWindowDrag();
}

/// <summary>
/// 桌面壳主窗体：无边框、可缩放（WM_NCHITTEST 命中边缘），顶栏由页面绘制，
/// 最小化/最大化/关闭/拖动通过桥命令 window 驱动。
/// </summary>
public sealed class MainForm : Form, IWindowController
{
    // Win32 消息与命中码
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int WM_NCLBUTTONDBLCLK = 0x00A3;
    private const int HTCLIENT = 1;
    private const int HTCAPTION = 2;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;

    /// <summary>可拖拽缩放的无边框宽度（96 DPI 物理像素，按设备 DPI 缩放）。</summary>
    private const int ResizeBorder = 6;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly ServerConfig _config = ServerConfig.Current;
    private LocalBridge? _bridge;
    private bool _webReady;

    // 拖动 / 最大化去重状态：原生标题栏拖动（HTCAPTION）本身支持双击最大化/还原，
    // 页面也会在 dblclick 时发 window{maximize}，两者只生效一次。
    private bool _dragging;
    private bool _pendingMaximizeInDrag;
    private FormWindowState _stateBeforeDrag = FormWindowState.Normal;
    private long _nativeToggleAt = long.MinValue / 2;

    public MainForm()
    {
        // 启动时确保 RootDir\{mchub,minecraft,MD3} 存在（配置里的自定义目录也会被创建）。
        _config.EnsureRootDirectories();

        Text = "MChub";
        ApplyAppIcon();
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        MinimumSize = new Size(900, 600);
        AutoScaleMode = AutoScaleMode.Dpi;
        DoubleBuffered = true;
        ApplySavedBounds();

        Controls.Add(_web);

        _web.NavigationStarting += OnWebViewNavigationStarting;
        _web.NavigationCompleted += (_, _) => { /* 页面自行展示加载失败 */ };
        _web.CoreWebView2InitializationCompleted += OnWebViewInitialized;
        Load += async (_, _) => await InitializeWebViewAsync();
        Shown += (_, _) =>
        {
            if (_config.WindowMaximized)
            {
                ApplyWindowState(FormWindowState.Maximized);
            }
        };
        FormClosing += (_, _) =>
        {
            SaveBounds();
            _bridge?.Dispose();
        };

        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F5)
            {
                e.Handled = true;
                Reload();
            }
            else if (e.KeyCode == Keys.F12)
            {
                e.Handled = true;
                OpenDevTools();
            }
        };
    }

    /// <summary>窗口/任务栏图标：嵌入的 mchub.ico（与 exe 图标同源）。</summary>
    private void ApplyAppIcon()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("MChub.Desktop.Resources.mchub.ico");
            if (stream != null)
            {
                Icon = new Icon(stream);
            }
        }
        catch
        {
            // 图标加载失败不影响启动
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F5)
        {
            Reload();
            return true;
        }

        if (keyData == Keys.F12)
        {
            OpenDevTools();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
        {
            base.WndProc(ref m);
            if ((int)m.Result == HTCLIENT)
            {
                // 屏幕坐标 -> 客户区坐标；边缘 N 像素返回缩放命中码，交给系统做缩放。
                var screenX = unchecked((short)(long)m.LParam);
                var screenY = unchecked((short)((long)m.LParam >> 16));
                var point = PointToClient(new Point(screenX, screenY));
                var border = Math.Max(3, (int)Math.Round(ResizeBorder * DeviceDpi / 96.0));
                var width = ClientSize.Width;
                var height = ClientSize.Height;

                var left = point.X >= 0 && point.X < border;
                var right = point.X > width - border && point.X <= width;
                var top = point.Y >= 0 && point.Y < border;
                var bottom = point.Y > height - border && point.Y <= height;

                if (top && left) m.Result = HTTOPLEFT;
                else if (top && right) m.Result = HTTOPRIGHT;
                else if (bottom && left) m.Result = HTBOTTOMLEFT;
                else if (bottom && right) m.Result = HTBOTTOMRIGHT;
                else if (left) m.Result = HTLEFT;
                else if (right) m.Result = HTRIGHT;
                else if (top) m.Result = HTTOP;
                else if (bottom) m.Result = HTBOTTOM;
            }

            return;
        }

        if (m.Msg == WM_NCLBUTTONDBLCLK)
        {
            // 双击事件由页面发 window{maximize}（原生拖动循环中的双击由系统处理），这里不再重复。
            m.Result = IntPtr.Zero;
            return;
        }

        base.WndProc(ref m);
    }

    // ---- IWindowController：供 LocalBridge 的 window 命令调用 ----

    public void MinimizeWindow()
    {
        if (WindowState != FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Minimized;
        }
    }

    public void ToggleMaximizeWindow()
    {
        if (_dragging)
        {
            // 页面在 mousedown 里先发 drag；双击时 maximize 可能在原生拖动循环内部到达，
            // 先记下来，等 SendMessage 返回后按「拖动前的状态取反」统一处理。
            _pendingMaximizeInDrag = true;
            return;
        }

        if (Environment.TickCount64 - _nativeToggleAt < 600)
        {
            // 原生拖动循环已经因双击切换了最大化/还原，忽略页面随后补发的 maximize。
            return;
        }

        ApplyWindowState(WindowState == FormWindowState.Maximized
            ? FormWindowState.Normal
            : FormWindowState.Maximized);
    }

    public void CloseWindow() => Close();

    public void BeginWindowDrag()
    {
        if (_dragging)
        {
            return;
        }

        _dragging = true;
        _stateBeforeDrag = WindowState;
        _pendingMaximizeInDrag = false;
        try
        {
            // 标准无边框拖动：释放鼠标捕获，把后续移动交给系统标题栏拖动循环（含贴边/双击行为）。
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        }
        finally
        {
            _dragging = false;
            if (WindowState != _stateBeforeDrag)
            {
                // 拖动过程中系统完成了最大化/还原（双击或拖离最大化状态）
                _nativeToggleAt = Environment.TickCount64;
            }

            if (_pendingMaximizeInDrag)
            {
                _pendingMaximizeInDrag = false;
                var desired = _stateBeforeDrag == FormWindowState.Maximized
                    ? FormWindowState.Normal
                    : FormWindowState.Maximized;
                if (WindowState != desired)
                {
                    ApplyWindowState(desired);
                }
            }
        }
    }

    private void ApplyWindowState(FormWindowState target)
    {
        if (target == FormWindowState.Maximized)
        {
            // 不盖住任务栏：最大化限制在当前屏幕工作区
            MaximizedBounds = Screen.FromControl(this).WorkingArea;
            WindowState = FormWindowState.Maximized;
        }
        else if (WindowState == FormWindowState.Maximized)
        {
            WindowState = FormWindowState.Normal;
        }
        else if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }
    }

    // ---- WebView2 初始化与页面导航（原菜单功能保留在代码中，无 UI 入口）----

    private async Task InitializeWebViewAsync()
    {
        try
        {
            var dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MChubDesktop", "WebView2");
            Directory.CreateDirectory(dataDir);
            var options = new CoreWebView2EnvironmentOptions();
            if (Environment.GetEnvironmentVariable("MCHUB_CDP") == "1")
            {
                // 调试/自动化用：暴露本地 CDP 端口（默认关闭）
                options.AdditionalBrowserArguments = "--remote-debugging-port=9222";
            }

            var environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: dataDir,
                options: options);
            await _web.EnsureCoreWebView2Async(environment);
        }
        catch (Exception error)
        {
            MessageBox.Show(
                "无法初始化内嵌浏览器（WebView2）。\r\n\r\n" +
                "请先安装 Microsoft Edge WebView2 Runtime，或安装最新版 Microsoft Edge 后重试。\r\n\r\n" +
                "错误详情：" + error.Message,
                "MChub", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnWebViewInitialized(object? sender, CoreWebView2InitializationCompletedEventArgs e)
    {
        if (!e.IsSuccess || _web.CoreWebView2 is null)
        {
            return;
        }

        _webReady = true;
        var core = _web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = true;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = true;
        _bridge = new LocalBridge(_web, _config, this);
        core.NewWindowRequested += OnNewWindowRequested;
        core.DocumentTitleChanged += (_, _) =>
        {
            var title = core.DocumentTitle;
            Text = string.IsNullOrWhiteSpace(title)
                ? "MChub"
                : (title.StartsWith("MChub", StringComparison.OrdinalIgnoreCase) ? title : "MChub · " + title);
        };

        NavigateTo(_config.HomeUri());
    }

    private void NavigateTo(Uri uri)
    {
        if (!_webReady) return;
        // 服务器地址锁定：只允许官方服务器；其它任何地址（配置残留、页面脚本等）一律回退到官方首页
        _web.Source = ServerConfig.IsOfficialUri(uri) ? uri : _config.HomeUri();
    }

    /// <summary>只允许加载 MChub 官方服务器（以及初始 about:blank）；其它地址一律取消导航。</summary>
    private void OnWebViewNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (IsAllowedNavigation(e.Uri)) return;
        e.Cancel = true;
    }

    private static bool IsAllowedNavigation(string? target)
    {
        if (string.IsNullOrWhiteSpace(target)) return false;
        if (string.Equals(target, "about:blank", StringComparison.OrdinalIgnoreCase)) return true;
        return Uri.TryCreate(target, UriKind.Absolute, out var uri) && ServerConfig.IsOfficialUri(uri);
    }

    /// <summary>新窗口请求：官方服务器内地址在主窗口打开；其它 http(s) 链接交给系统浏览器，绝不由 MChub 窗口加载。</summary>
    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs args)
    {
        args.Handled = true;
        if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri)) return;
        if (ServerConfig.IsOfficialUri(uri))
        {
            NavigateTo(uri);
            return;
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return;
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // 外部浏览器启动失败不影响主窗口
        }
    }

    private void NavigateHome() => NavigateTo(_config.HomeUri());

    private void Reload()
    {
        if (_webReady) _web.CoreWebView2.Reload();
    }

    private void GoBack()
    {
        if (_webReady && _web.CoreWebView2.CanGoBack) _web.CoreWebView2.GoBack();
    }

    private void GoForward()
    {
        if (_webReady && _web.CoreWebView2.CanGoForward) _web.CoreWebView2.GoForward();
    }

    private void OpenDevTools()
    {
        if (_webReady) _web.CoreWebView2.OpenDevToolsWindow();
    }

    private void ChoosePcl()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择 PCL 主程序（Plain Craft Launcher 2.exe）",
            Filter = "PCL 主程序|Plain Craft Launcher 2.exe;*.exe|所有文件|*.*",
            CheckFileExists = true,
        };

        var detected = PclLocator.Detect(_config);
        if (detected is not null)
        {
            dialog.InitialDirectory = Path.GetDirectoryName(detected);
            dialog.FileName = detected;
        }

        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        _config.PclPath = dialog.FileName;
        _config.Save();
        _bridge?.PushStatus();
    }

    private void OpenPclDirectory()
    {
        var pcl = PclLocator.Detect(_config);
        if (pcl is null)
        {
            MessageBox.Show(this, "没有找到 PCL 主程序。", "MChub",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Path.GetDirectoryName(pcl)}\"")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception error)
        {
            MessageBox.Show(this, "打开目录失败：" + error.Message, "MChub",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // ---- 窗口位置/大小/最大化状态保存 ----

    private void ApplySavedBounds()
    {
        if (_config.WindowWidth >= MinimumSize.Width && _config.WindowHeight >= MinimumSize.Height)
        {
            Width = _config.WindowWidth;
            Height = _config.WindowHeight;
        }

        var screen = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 860);
        if (_config.WindowX >= 0 && _config.WindowY >= 0 &&
            _config.WindowX < screen.Right - 200 && _config.WindowY < screen.Bottom - 200)
        {
            StartPosition = FormStartPosition.Manual;
            Location = new Point(_config.WindowX, _config.WindowY);
        }
    }

    private void SaveBounds()
    {
        _config.WindowMaximized = WindowState == FormWindowState.Maximized;

        if (WindowState == FormWindowState.Normal)
        {
            _config.WindowWidth = Width;
            _config.WindowHeight = Height;
            _config.WindowX = Left;
            _config.WindowY = Top;
        }
        else
        {
            // 最大化/最小化时保存还原后的正常尺寸与位置
            var restore = RestoreBounds;
            if (restore.Width >= MinimumSize.Width && restore.Height >= MinimumSize.Height)
            {
                _config.WindowWidth = restore.Width;
                _config.WindowHeight = restore.Height;
                _config.WindowX = restore.Left;
                _config.WindowY = restore.Top;
            }
        }

        _config.Save();
    }
}

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MChub.Core.Accounts;
using MChub.Services;

namespace MChub.Pages;

public sealed partial class SettingsPage : Page
{
    private readonly AppServices _services = AppServices.Current;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        DataRootBox.Text = _services.Config.DataRoot;
        MemoryBox.Value = _services.Config.MemoryMb;
        ConnectionsBox.Value = _services.Config.MaxConnections;
        ChunkBox.Value = _services.Config.ChunkSizeKb;
        ClientIdBox.Text = _services.Config.MicrosoftClientId ?? string.Empty;
        ServerUrlBox.Text = _services.Config.ServerBaseUrl;
        MirrorToggle.IsOn = _services.Config.MirrorFallbackEnabled;
        PclPathBox.Text = _services.Config.PclExecutablePath ?? string.Empty;
    }

    private async void OnBrowseDataRootClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FolderPicker();
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.Instance.MainWindow);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
            picker.FileTypeFilter.Add("*");

            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null)
            {
                DataRootBox.Text = folder.Path;
            }
        }
        catch (Exception ex)
        {
            Show("选择目录失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void OnBrowsePclClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker();
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.Instance.MainWindow);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
            picker.FileTypeFilter.Add(".exe");

            var file = await picker.PickSingleFileAsync();
            if (file is not null)
            {
                PclPathBox.Text = file.Path;
            }
        }
        catch (Exception ex)
        {
            Show("选择 PCL 可执行文件失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private void OnLaunchPclClick(object sender, RoutedEventArgs e)
    {
        var path = PclPathBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            Show("PCL 路径不存在，请先指定 Plain Craft Launcher 2.exe。", InfoBarSeverity.Warning);
            return;
        }

        Show(PclBridge.Launch(path) ? "已拉起 PCL 窗口。" : "拉起 PCL 失败。", InfoBarSeverity.Informational);
    }

    private async void OnOfflineAccountClick(object sender, RoutedEventArgs e)
    {
        var box = new TextBox
        {
            Header = "离线玩家名（1–16 位字母/数字/下划线）",
            Text = _services.Config.OfflineUsername
        };

        var dialog = new ContentDialog
        {
            Title = "离线账号",
            Content = box,
            PrimaryButtonText = "保存",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            _services.Config.AccountMode = "offline";
            _services.Config.OfflineUsername = OfflineAccount.NormalizeUsername(box.Text);
            _services.SaveConfig();
            if (App.Instance.MainWindow is MainWindow main) main.RefreshStatusBar();
            Show("离线账号已更新为 " + _services.Config.OfflineUsername + "。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("玩家名不合法：" + ex.Message, InfoBarSeverity.Warning);
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        var config = _services.Config;
        var dataRoot = DataRootBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(dataRoot))
        {
            Show("数据目录不能为空。", InfoBarSeverity.Warning);
            return;
        }

        try
        {
            Directory.CreateDirectory(dataRoot);
        }
        catch (Exception ex)
        {
            Show("数据目录无法创建：" + ex.Message, InfoBarSeverity.Error);
            return;
        }

        var dataRootChanged = !string.Equals(config.DataRoot, dataRoot, StringComparison.OrdinalIgnoreCase);

        config.DataRoot = dataRoot;
        config.MemoryMb = (int)Math.Clamp(double.IsNaN(MemoryBox.Value) ? config.MemoryMb : MemoryBox.Value, 1024, 32768);
        config.MaxConnections = (int)Math.Clamp(double.IsNaN(ConnectionsBox.Value) ? config.MaxConnections : ConnectionsBox.Value, 1, 32);
        config.ChunkSizeKb = (int)Math.Clamp(double.IsNaN(ChunkBox.Value) ? config.ChunkSizeKb : ChunkBox.Value, 116, 8192);
        config.MicrosoftClientId = string.IsNullOrWhiteSpace(ClientIdBox.Text) ? null : ClientIdBox.Text.Trim();
        config.MirrorFallbackEnabled = MirrorToggle.IsOn;

        var serverUrl = ServerUrlBox.Text?.Trim();
        if (!string.IsNullOrWhiteSpace(serverUrl))
        {
            config.ServerBaseUrl = serverUrl;
            _services.Server.BaseUrl = serverUrl;
        }

        var pclPath = PclPathBox.Text?.Trim();
        config.PclExecutablePath = string.IsNullOrWhiteSpace(pclPath) ? null : pclPath;

        try
        {
            _services.Store.Save(config);
        }
        catch (Exception ex)
        {
            Show("保存失败：" + ex.Message, InfoBarSeverity.Error);
            return;
        }

        var hint = dataRootChanged ? "已保存；数据目录变更需要重启 MChub 生效。" : "设置已保存。";
        Show(hint, InfoBarSeverity.Success);
    }

    private void Show(string message, InfoBarSeverity severity)
    {
        MessageBar.Severity = severity;
        MessageBar.Message = message;
        MessageBar.IsOpen = true;
    }
}

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MChub.Core.Accounts;
using MChub.Core.Download;
using MChub.Core.Instances;
using MChub.Core.Java;
using MChub.Core.Minecraft;
using MChub.Core.Models;
using MChub.Services;

namespace MChub.Pages;

public sealed partial class LaunchPage : Page
{
    private readonly AppServices _services = AppServices.Current;
    private readonly ObservableCollection<string> _rows = new();
    private List<InstanceInfo> _instances = new();
    private InstanceInfo? _selected;
    private LaunchedGame? _game;

    public LaunchPage()
    {
        InitializeComponent();
        InstanceList.ItemsSource = _rows;
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        SubtitleText.Text = "官方源优先、镜像兜底 · 数据目录 " + _services.Paths.Root;
        DataRootText.Text = _services.Paths.Root;
        RefreshAccount();
        RefreshInstances();
        DetectJava();

        if (App.StartupError is not null)
        {
            Show("配置或目录初始化失败：" + App.StartupError, InfoBarSeverity.Error);
        }
    }

    private void RefreshAccount()
    {
        var summary = _services.AccountSummary();
        AccountBadgeText.Text = summary;
        AccountText.Text = summary;
    }

    private void RefreshInstances()
    {
        _instances = _services.Instances.List().ToList();
        _rows.Clear();
        foreach (var instance in _instances)
        {
            var version = string.IsNullOrWhiteSpace(instance.Version) ? "未绑定版本" : instance.Version;
            var state = instance.IsReady ? "可启动" : "缺少版本文件";
            _rows.Add($"{instance.Name}     ·     {version}     ·     {state}");
        }

        if (_rows.Count == 0)
        {
            _rows.Add("还没有实例，点击「新建实例」创建第一个。");
        }

        InstanceCountText.Text = _instances.Count + " 个实例";
        _selected = null;
        UpdateLaunchPanel();
    }

    private void OnInstanceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var index = InstanceList.SelectedIndex;
        _selected = index >= 0 && index < _instances.Count ? _instances[index] : null;
        UpdateLaunchPanel();
    }

    private void UpdateLaunchPanel()
    {
        if (_selected is null)
        {
            LaunchSummaryText.Text = "未选择实例";
            LaunchHintText.Text = "选择上方实例后即可启动。";
            LaunchButton.IsEnabled = false;
            return;
        }

        LaunchSummaryText.Text = _selected.Name + "  ·  " + (_selected.Version ?? "未绑定版本");
        LaunchButton.IsEnabled = _selected.IsReady;
        LaunchHintText.Text = _selected.IsReady
            ? "将使用 MChub 自研启动器直接启动；Java 缺失时会自动下载。"
            : "该实例缺少版本文件，请先在「版本库」安装对应版本。";
    }

    private void DetectJava()
    {
        var best = JavaLocator.Scan(_services.Paths).OrderByDescending(r => r.MajorVersion).FirstOrDefault();
        RefreshJava(best);
    }

    private void RefreshJava(JavaRuntime? runtime)
    {
        JavaText.Text = runtime is null
            ? "未检测到"
            : $"Java {runtime.MajorVersion} · {runtime.Vendor}";
    }

    private async void OnJavaCheckClick(object sender, RoutedEventArgs e)
    {
        var best = await Task.Run(() => JavaLocator.Scan(_services.Paths).OrderByDescending(r => r.MajorVersion).FirstOrDefault());
        RefreshJava(best);
        Show(best is null ? "没有找到 Java，启动游戏时会自动补全。" : "已找到 Java " + best.MajorVersion + "：" + best.Path + "，启动游戏时会自动补全。",
            InfoBarSeverity.Informational);
    }

    private void OnEditAccountClick(object sender, RoutedEventArgs e) => _ = EditAccountAsync();

    private async Task EditAccountAsync()
    {
        var box = new TextBox
        {
            Header = "离线玩家名（1–16 位字母/数字/下划线）",
            Text = _services.Config.OfflineUsername,
            PlaceholderText = "Player"
        };

        var dialog = new ContentDialog
        {
            Title = "切换离线账号",
            Content = box,
            PrimaryButtonText = "保存",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            var name = OfflineAccount.NormalizeUsername(box.Text);
            _services.Config.AccountMode = "offline";
            _services.Config.OfflineUsername = name;
            _services.SaveConfig();
            RefreshAccount();
            if (App.Instance.MainWindow is MainWindow main) main.RefreshStatusBar();
            Show("离线账号已更新为 " + name + "。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("玩家名不合法：" + ex.Message, InfoBarSeverity.Warning);
        }
    }

    private async void OnNewInstanceClick(object sender, RoutedEventArgs e)
    {
        var versions = InstalledVersions();
        var nameBox = new TextBox { Header = "实例名称", PlaceholderText = "例如：生存服" };
        var versionBox = new ComboBox
        {
            Header = "启动版本（可留空，稍后在版本库安装）",
            ItemsSource = versions,
            SelectedIndex = versions.Count > 0 ? 0 : -1,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var panel = new StackPanel { Spacing = 10, MinWidth = 360 };
        panel.Children.Add(nameBox);
        panel.Children.Add(versionBox);

        var dialog = new ContentDialog
        {
            Title = "新建实例",
            Content = panel,
            PrimaryButtonText = "创建",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            var instance = _services.Instances.Create(nameBox.Text, versionBox.SelectedItem as string);
            RefreshInstances();
            Show("已创建实例 " + instance.Name + "，目录：" + instance.Directory, InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("创建实例失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void OnDeleteInstanceClick(object sender, RoutedEventArgs e)
    {
        if (_selected is null)
        {
            Show("请先在列表中选择要删除的实例。", InfoBarSeverity.Warning);
            return;
        }

        var confirm = new ContentDialog
        {
            Title = "删除实例",
            Content = "将删除实例「" + _selected.Name + "」及其存档、Mod 与配置。此操作不可撤销。",
            PrimaryButtonText = "删除",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        _services.Instances.Delete(_selected.Name);
        RefreshInstances();
        Show("实例已删除。", InfoBarSeverity.Success);
    }

    private void OnOpenInstanceDirClick(object sender, RoutedEventArgs e)
    {
        var dir = _selected?.Directory ?? _services.Paths.Instances;
        OpenDirectory(dir);
    }

    private void OnOpenDataRootClick(object sender, RoutedEventArgs e) => OpenDirectory(_services.Paths.Root);

    private static void OpenDirectory(string dir)
    {
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
    }

    private async void OnLaunchClick(object sender, RoutedEventArgs e)
    {
        if (_selected is null || !_selected.IsReady) return;
        if (!await UserAgreement.EnsureAcceptedAsync(XamlRoot)) return;

        var versionId = _selected.Version!;
        var json = LoadVersionJson(versionId);
        if (json is null)
        {
            Show("版本文件缺失：" + _services.Paths.VersionJsonPath(versionId), InfoBarSeverity.Error);
            return;
        }

        LaunchButton.IsEnabled = false;
        LaunchRing.IsActive = true;
        LogText.Text = string.Empty;

        try
        {
            var javaPath = ResolveJava(json, out var requiredMajor);
            if (javaPath is null)
            {
                AppendLog("未找到 Java " + requiredMajor + "，开始自动下载…");
                javaPath = await EnsureJavaAsync(requiredMajor);
            }

            var options = new LaunchOptions
            {
                Paths = _services.Paths,
                VersionId = versionId,
                Json = json,
                InstanceDir = _selected.Directory,
                Session = _services.ResolveSession(),
                MemoryMb = _services.Config.MemoryMb,
                JavaPath = javaPath
            };

            var logPath = Path.Combine(_selected.Directory, "logs", "MChub-latest.log");
            _game = GameLauncher.Start(options, logPath, AppendLog);
            AppendLog("游戏进程已启动，PID = " + _game.Process.Id);
            var exitCode = await _game.ExitTask;
            Show("游戏已退出，退出码 " + exitCode + "。", InfoBarSeverity.Informational);
        }
        catch (Exception ex)
        {
            Show("启动失败：" + ex.Message, InfoBarSeverity.Error);
            AppendLog(ex.ToString());
        }
        finally
        {
            LaunchRing.IsActive = false;
            LaunchButton.IsEnabled = true;
        }
    }

    private string? ResolveJava(VersionJson json, out int requiredMajor)
    {
        requiredMajor = json.JavaVersion?.MajorVersion ?? 21;

        if (!string.IsNullOrWhiteSpace(_services.Config.JavaPathOverride) &&
            File.Exists(_services.Config.JavaPathOverride))
        {
            return _services.Config.JavaPathOverride;
        }

        return JavaLocator.FindInstalled(requiredMajor, _services.Paths)?.Path;
    }

    private async Task<string> EnsureJavaAsync(int majorVersion)
    {
        JavaProgressPanel.Visibility = Visibility.Visible;
        JavaProgressBar.Value = 0;
        JavaProgressText.Text = "准备下载 Java " + majorVersion + "…";

        var progress = new Progress<DownloadProgress>(p =>
        {
            JavaProgressBar.Value = p.Percent;
            JavaProgressText.Text = p.CurrentFile is null
                ? $"Java 下载 {p.Percent:0.0}%"
                : $"Java 下载 {p.Percent:0.0}% · {p.CurrentFile}";
        });

        var runtime = await _services.JavaDownloader.EnsureAsync(majorVersion, _services.Paths, progress, CancellationToken.None);
        RefreshJava(runtime);
        JavaProgressText.Text = "Java 就绪：" + runtime.Path;
        return runtime.Path;
    }

    private VersionJson? LoadVersionJson(string versionId)
    {
        var path = _services.Paths.VersionJsonPath(versionId);
        if (!File.Exists(path)) return null;
        return JsonSerializer.Deserialize<VersionJson>(File.ReadAllText(path));
    }

    private List<string> InstalledVersions()
    {
        if (!Directory.Exists(_services.Paths.Versions)) return new List<string>();
        return Directory.EnumerateFiles(_services.Paths.Versions, "*.json", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileNameWithoutExtension)
            .Where(id => id is not null)
            .Select(id => id!)
            .OrderByDescending(id => id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void AppendLog(string line)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            LogText.Text += line + Environment.NewLine;
            if (LogText.Text.Length > 12000)
            {
                LogText.Text = LogText.Text[^6000..];
            }
        });
    }

    private void Show(string message, InfoBarSeverity severity)
    {
        MessageBar.Severity = severity;
        MessageBar.Message = message;
        MessageBar.IsOpen = true;
    }
}

using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MChub.Core.Download;
using MChub.Core.Java;
using MChub.Core.Minecraft;
using MChub.Core.Models;
using MChub.Services;

namespace MChub.Pages;

public sealed partial class VersionsPage : Page
{
    private readonly AppServices _services = AppServices.Current;
    private readonly ObservableCollection<string> _rows = new();
    private List<VersionSummary> _all = new();
    private List<VersionSummary> _filtered = new();
    private VersionSummary? _selected;
    private CancellationTokenSource? _cts;
    private bool _busy;
    private bool _ready;

    public VersionsPage()
    {
        InitializeComponent();
        VersionList.ItemsSource = _rows;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        _ready = true;
        SubtitleText.Text = "官方源优先、镜像兜底 · 版本目录 " + _services.Paths.Versions;
        await RefreshAsync(force: false);
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e) => await RefreshAsync(force: true);

    private async Task RefreshAsync(bool force)
    {
        if (_busy) return;
        _busy = true;
        RefreshButton.IsEnabled = false;
        SourceText.Text = "正在获取版本清单…";

        try
        {
            var manifest = await _services.EnsureManifestAsync(force);
            _all = manifest.Versions.ToList();
            SourceText.Text = "数据来源：" + _services.ManifestSource + " · 共 " + _all.Count + " 个版本";
            ApplyFilter();
        }
        catch (Exception ex)
        {
            SourceText.Text = "获取失败";
            Show("获取版本清单失败：" + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            _busy = false;
            RefreshButton.IsEnabled = true;
        }
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_ready) ApplyFilter();
    }

    private void OnChannelChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready) ApplyFilter();
    }

    private VersionChannel SelectedChannel => ChannelBox?.SelectedIndex switch
    {
        1 => VersionChannel.Release,
        2 => VersionChannel.Snapshot,
        3 => VersionChannel.AprilFools,
        4 => VersionChannel.Legacy,
        _ => VersionChannel.All,
    };

    private void ApplyFilter()
    {
        var query = SearchBox.Text?.Trim() ?? string.Empty;
        var channel = SelectedChannel;

        _filtered = _all.Where(v =>
                (string.IsNullOrEmpty(query) || v.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
                && VersionClassifier.Matches(channel, v.Id, v.Type))
            .ToList();

        _rows.Clear();
        foreach (var version in _filtered)
        {
            var installed = File.Exists(_services.Paths.VersionJarPath(version.Id)) ? "已安装" : string.Empty;
            var typeLabel = VersionClassifier.TypeLabel(version.Id, version.Type);
            _rows.Add($"{version.Id}     ·     {typeLabel}     ·     {version.ReleaseTime:yyyy-MM-dd}     {installed}");
        }

        if (_rows.Count == 0)
        {
            _rows.Add(_all.Count == 0 ? "清单尚未加载。" : "没有匹配的版本。");
        }

        if (_all.Count > 0)
        {
            SourceText.Text = "数据来源：" + _services.ManifestSource
                + " · 共 " + _all.Count + " 个版本"
                + " · 当前显示 " + _filtered.Count + " 个（" + VersionClassifier.Label(channel) + "）";
        }

        _selected = null;
        UpdateSelected();
    }

    private void OnVersionSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var index = VersionList.SelectedIndex;
        _selected = index >= 0 && index < _filtered.Count ? _filtered[index] : null;
        UpdateSelected();
    }

    private void UpdateSelected()
    {
        if (_selected is null)
        {
            SelectedVersionText.Text = "未选择版本";
            SelectedVersionHint.Text = string.Empty;
            InstallButton.IsEnabled = false;
            InstallFabricButton.IsEnabled = false;
            InstallForgeButton.IsEnabled = false;
            return;
        }

        var installed = File.Exists(_services.Paths.VersionJarPath(_selected.Id));
        SelectedVersionText.Text = _selected.Id + "  ·  " + VersionClassifier.TypeLabel(_selected.Id, _selected.Type);
        SelectedVersionHint.Text = installed
            ? "该版本已在本地版本库中，可以创建实例并启动。"
            : "将从官方源下载客户端、libraries、natives 与资产文件。";
        InstallButton.IsEnabled = !_busy;
        InstallFabricButton.IsEnabled = !_busy;
        InstallForgeButton.IsEnabled = !_busy;
    }

    private async void OnInstallClick(object sender, RoutedEventArgs e)
    {
        if (_selected is null || _busy) return;
        if (!await UserAgreement.EnsureAcceptedAsync(XamlRoot)) return;

        var summary = _selected;
        _busy = true;
        InstallButton.IsEnabled = false;
        CancelInstallButton.Visibility = Visibility.Visible;
        InstallProgressBar.Visibility = Visibility.Visible;
        InstallProgressBar.Value = 0;
        InstallStatusText.Text = "读取版本 JSON…";
        _cts = new CancellationTokenSource();

        var progress = new Progress<InstallProgress>(p =>
        {
            InstallProgressBar.Value = p.Fraction * 100;
            InstallStatusText.Text = p.Message;
        });

        try
        {
            var manifestService = new ManifestService(_services.Http);
            var json = await manifestService.GetVersionJsonAsync(summary.Url, _cts.Token);
            var result = await _services.Installer.InstallAsync(
                summary.Id, json, _services.Paths, downloadAssets: true, progress, _cts.Token);

            if (result.Success)
            {
                Show($"版本 {summary.Id} 安装完成：写入 {result.Files} 个文件，跳过 {result.Skipped} 个。", InfoBarSeverity.Success);
            }
            else
            {
                Show($"安装失败：{result.Error}\n" + string.Join("\n", result.Errors.Take(5)), InfoBarSeverity.Error);
            }
        }
        catch (OperationCanceledException)
        {
            Show("安装已取消，已下载的分片保留，下次可续传。", InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            Show("安装失败：" + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            _busy = false;
            _cts?.Dispose();
            _cts = null;
            CancelInstallButton.Visibility = Visibility.Collapsed;
            InstallProgressBar.Visibility = Visibility.Collapsed;
            InstallButton.IsEnabled = true;
            ApplyFilter();
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
    }

    private async void OnInstallFabricClick(object sender, RoutedEventArgs e)
    {
        if (_selected is null || _busy) return;
        if (!await UserAgreement.EnsureAcceptedAsync(XamlRoot)) return;

        var versionId = _selected.Id;
        BeginOperation("正在获取 Fabric 加载器信息…");
        try
        {
            var result = await _services.Fabric.InstallAsync(
                versionId, loaderVersion: null, _services.Paths, CreateInstallProgress(), _cts!.Token);

            if (result.Success)
            {
                Show($"Fabric {result.LoaderVersion} 安装完成：{result.VersionId}（{result.Files} 个文件，{FormatBytes(result.Bytes)}）。到「实例」页新建实例并选择该版本。", InfoBarSeverity.Success);
            }
            else
            {
                Show("Fabric 安装失败：" + result.Error, InfoBarSeverity.Error);
            }
        }
        catch (OperationCanceledException)
        {
            Show("Fabric 安装已取消。", InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            Show("Fabric 安装失败：" + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            EndOperation();
        }
    }

    private async void OnInstallForgeClick(object sender, RoutedEventArgs e)
    {
        if (_selected is null || _busy) return;
        if (!await UserAgreement.EnsureAcceptedAsync(XamlRoot)) return;

        var summary = _selected;
        BeginOperation("读取版本信息…");
        try
        {
            var manifestService = new ManifestService(_services.Http);
            var json = await manifestService.GetVersionJsonAsync(summary.Url, _cts!.Token);
            var major = json.JavaVersion?.MajorVersion ?? 21;

            var java = JavaLocator.FindInstalled(major, _services.Paths);
            if (java is null)
            {
                InstallStatusText.Text = $"未找到 Java {major}，正在下载 Microsoft Build of OpenJDK…";
                java = await _services.JavaDownloader.EnsureAsync(
                    major, _services.Paths, CreateDownloadProgress(), _cts.Token);
            }

            InstallStatusText.Text = "正在下载 Forge 安装器并安装（需要几分钟）…";
            var result = await _services.Forge.InstallAsync(
                summary.Id, forgeVersion: null, _services.Paths, java.Path, CreateInstallProgress(), _cts.Token);

            if (result.Success)
            {
                Show($"Forge 安装完成：{result.VersionId}（{result.Files} 个文件，{FormatBytes(result.Bytes)}）。到「实例」页新建实例并选择该版本。", InfoBarSeverity.Success);
            }
            else
            {
                Show("Forge 安装失败：" + result.Error, InfoBarSeverity.Error);
            }
        }
        catch (OperationCanceledException)
        {
            Show("Forge 安装已取消。", InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            Show("Forge 安装失败：" + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            EndOperation();
        }
    }

    private void BeginOperation(string message)
    {
        _busy = true;
        InstallButton.IsEnabled = false;
        InstallFabricButton.IsEnabled = false;
        InstallForgeButton.IsEnabled = false;
        CancelInstallButton.Visibility = Visibility.Visible;
        InstallProgressBar.Visibility = Visibility.Visible;
        InstallProgressBar.Value = 0;
        InstallStatusText.Text = message;
        _cts = new CancellationTokenSource();
    }

    private void EndOperation()
    {
        _busy = false;
        _cts?.Dispose();
        _cts = null;
        CancelInstallButton.Visibility = Visibility.Collapsed;
        InstallProgressBar.Visibility = Visibility.Collapsed;
        UpdateSelected();
        ApplyFilter();
    }

    private IProgress<InstallProgress> CreateInstallProgress()
        => new Progress<InstallProgress>(p =>
        {
            InstallProgressBar.Value = p.Fraction * 100;
            InstallStatusText.Text = p.Message;
        });

    private IProgress<DownloadProgress> CreateDownloadProgress()
        => new Progress<DownloadProgress>(p =>
        {
            InstallProgressBar.Value = p.Percent;
            InstallStatusText.Text = p.CurrentFile is null ? "下载中…" : "下载 " + p.CurrentFile;
        });

    private static string FormatBytes(long bytes)
        => bytes >= 1024L * 1024L * 1024L
            ? (bytes / 1024d / 1024d / 1024d).ToString("0.0") + " GB"
            : (bytes / 1024d / 1024d).ToString("0.0") + " MB";

    private void Show(string message, InfoBarSeverity severity)
    {
        MessageBar.Severity = severity;
        MessageBar.Message = message;
        MessageBar.IsOpen = true;
    }
}

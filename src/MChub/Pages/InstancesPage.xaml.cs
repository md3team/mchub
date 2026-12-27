using System.Collections.ObjectModel;
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MChub.Core.Models;
using MChub.Core.Mods;
using MChub.Services;

namespace MChub.Pages;

public sealed partial class InstancesPage : Page
{
    private readonly AppServices _services = AppServices.Current;
    private readonly ObservableCollection<string> _rows = new();
    private List<InstanceInfo> _instances = new();
    private List<ModEntry> _mods = new();
    private InstanceInfo? _selected;
    private ModEntry? _selectedMod;

    public InstancesPage()
    {
        InitializeComponent();
        InstanceList.ItemsSource = _rows;
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        SubtitleText.Text = "实例目录 " + _services.Paths.Instances;
        RefreshInstances();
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
            _rows.Add("还没有实例，点击「新建」创建第一个。");
        }

        _selected = null;
        ShowDetail(null);
    }

    private void OnInstanceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var index = InstanceList.SelectedIndex;
        _selected = index >= 0 && index < _instances.Count ? _instances[index] : null;
        ShowDetail(_selected);
    }

    private void ShowDetail(InstanceInfo? instance)
    {
        _selected = instance;
        if (instance is null)
        {
            DetailNameText.Text = "未选择实例";
            DetailVersionText.Text = string.Empty;
            DetailReadyText.Text = string.Empty;
            DetailPathText.Text = string.Empty;
            RefreshMods(null);
            return;
        }

        DetailNameText.Text = instance.Name;
        DetailVersionText.Text = "启动版本：" + (instance.Version ?? "未绑定（请先在版本库安装并重新创建实例）");
        DetailReadyText.Text = instance.IsReady ? "状态：可启动" : "状态：缺少版本文件";
        DetailPathText.Text = "位置：" + instance.Directory;
        RefreshMods(instance);
    }

    private void RefreshMods(InstanceInfo? instance)
    {
        _selectedMod = null;
        _mods = instance is null ? new List<ModEntry>() : _services.Mods.List(instance.Directory).ToList();
        ModList.ItemsSource = _mods
            .Select(m => $"{m.FileName}  ·  {m.DisplayName}  ·  {(m.Enabled ? "启用" : "已禁用")}")
            .ToList();
        ModHintText.Text = instance is null
            ? "选择实例后管理 Mod。"
            : _mods.Count == 0
                ? "mods 目录为空，可从 Modrinth 安装或手动放入 jar。"
                : $"共 {_mods.Count} 个 Mod，选中后可启用/禁用或删除。";
    }

    private void OnModSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var index = ModList.SelectedIndex;
        _selectedMod = index >= 0 && index < _mods.Count ? _mods[index] : null;
    }

    private void OnToggleModClick(object sender, RoutedEventArgs e)
    {
        if (_selected is null || _selectedMod is null)
        {
            Show("请先选择一个 Mod。", InfoBarSeverity.Warning);
            return;
        }

        var ok = _services.Mods.SetEnabled(_selected.Directory, _selectedMod.FileName, !_selectedMod.Enabled);
        var name = _selectedMod.FileName;
        RefreshMods(_selected);
        if (ok)
        {
            Show("已切换 " + name + " 的启用状态（游戏重启后生效）。", InfoBarSeverity.Success);
        }
        else
        {
            Show("切换失败：" + name, InfoBarSeverity.Error);
        }
    }

    private async void OnDeleteModClick(object sender, RoutedEventArgs e)
    {
        if (_selected is null || _selectedMod is null)
        {
            Show("请先选择一个 Mod。", InfoBarSeverity.Warning);
            return;
        }

        var name = _selectedMod.FileName;
        var confirm = new ContentDialog
        {
            Title = "删除 Mod",
            Content = "将从实例 mods 目录删除「" + name + "」。",
            PrimaryButtonText = "删除",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        _services.Mods.Delete(_selected.Directory, name);
        RefreshMods(_selected);
        Show("已删除 " + name + "。", InfoBarSeverity.Success);
    }

    private async void OnInstallModClick(object sender, RoutedEventArgs e)
    {
        if (_selected is null)
        {
            Show("请先选择实例。", InfoBarSeverity.Warning);
            return;
        }

        var (mcVersion, loader) = ParseInstanceVersion(_selected.Version);
        var searchBox = new TextBox
        {
            Header = "搜索关键词",
            PlaceholderText = "例如 sodium、jei、lithium"
        };
        var searchDialog = new ContentDialog
        {
            Title = "从 Modrinth 安装 Mod",
            Content = searchBox,
            PrimaryButtonText = "搜索",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };
        if (await searchDialog.ShowAsync() != ContentDialogResult.Primary) return;

        var query = (searchBox.Text ?? string.Empty).Trim();
        if (query.Length == 0)
        {
            Show("请输入搜索关键词。", InfoBarSeverity.Warning);
            return;
        }

        IReadOnlyList<ModrinthHit> hits;
        try
        {
            Show("正在检索 Modrinth…", InfoBarSeverity.Informational);
            hits = await _services.Modrinth.SearchAsync(query, mcVersion, loader, 10);
        }
        catch (Exception ex)
        {
            Show("Modrinth 搜索失败：" + ex.Message, InfoBarSeverity.Error);
            return;
        }

        if (hits.Count == 0)
        {
            Show("没有找到匹配的 Mod。", InfoBarSeverity.Warning);
            return;
        }

        var pickList = new ListView
        {
            ItemsSource = hits.Select(h => $"{h.Title}  ·  {h.Downloads:N0} 次下载  ·  {h.Description}").ToList(),
            Height = 280,
            SelectionMode = ListViewSelectionMode.Single
        };
        pickList.SelectedIndex = 0;
        var pickDialog = new ContentDialog
        {
            Title = "选择 Mod（" + (mcVersion ?? "不筛选版本") + " / " + (loader ?? "任意加载器") + "）",
            Content = pickList,
            PrimaryButtonText = "安装最新版",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };
        if (await pickDialog.ShowAsync() != ContentDialogResult.Primary) return;
        if (pickList.SelectedIndex < 0) return;

        var hit = hits[pickList.SelectedIndex];
        try
        {
            Show("正在查询 " + hit.Title + " 的适配版本…", InfoBarSeverity.Informational);
            var versions = await _services.Modrinth.GetVersionsAsync(hit.ProjectId, mcVersion, loader);
            var file = versions.SelectMany(v => v.Files).FirstOrDefault();
            if (file is null)
            {
                Show("没有找到适配该实例版本的文件。", InfoBarSeverity.Warning);
                return;
            }

            var destination = Path.Combine(_services.Mods.ModsDirectory(_selected.Directory), file.Filename);
            await _services.Modrinth.DownloadAsync(file, destination);
            RefreshMods(_selected);
            Show("已安装 " + file.Filename + "（" + FormatBytes(file.Size) + "）。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("Mod 下载失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private static (string? McVersion, string? Loader) ParseInstanceVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return (null, null);
        }

        var fabric = version.IndexOf("-fabric-", StringComparison.OrdinalIgnoreCase);
        if (fabric > 0)
        {
            return (version[..fabric], "fabric");
        }

        var neoforge = version.IndexOf("-neoforge-", StringComparison.OrdinalIgnoreCase);
        if (neoforge > 0)
        {
            return (version[..neoforge], "neoforge");
        }

        var forge = version.IndexOf("-forge-", StringComparison.OrdinalIgnoreCase);
        if (forge > 0)
        {
            return (version[..forge], "forge");
        }

        return (version, null);
    }

    private static string FormatBytes(long bytes)
        => bytes >= 1024L * 1024L
            ? (bytes / 1024d / 1024d).ToString("0.0") + " MB"
            : (bytes / 1024d).ToString("0.0") + " KB";

    private async void OnNewInstanceClick(object sender, RoutedEventArgs e)
    {
        var versions = InstalledVersions();
        var nameBox = new TextBox { Header = "实例名称", PlaceholderText = "例如：建筑存档" };
        var versionBox = new ComboBox
        {
            Header = "启动版本（可留空）",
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
            _services.Config.SelectedInstance = instance.Name;
            _services.SaveConfig();
            RefreshInstances();
            Show("已创建实例 " + instance.Name + "。", InfoBarSeverity.Success);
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
            Show("请先选择要删除的实例。", InfoBarSeverity.Warning);
            return;
        }

        var confirm = new ContentDialog
        {
            Title = "删除实例",
            Content = "将删除实例「" + _selected.Name + "」及其存档、Mod 与配置，此操作不可撤销。",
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
        OpenDirectory(_selected?.Directory ?? _services.Paths.Instances);
    }

    private void OnOpenDataRootClick(object sender, RoutedEventArgs e) => OpenDirectory(_services.Paths.Root);

    private static void OpenDirectory(string dir)
    {
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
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

    private void Show(string message, InfoBarSeverity severity)
    {
        MessageBar.Severity = severity;
        MessageBar.Message = message;
        MessageBar.IsOpen = true;
    }
}

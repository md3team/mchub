using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MChub.Pages;
using MChub.Services;

namespace MChub;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Title = "MChub";
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        TryApplyBackdrop();
        AppServices.Current.HubAccountChanged += (_, _) => RefreshStatusBar();
        RefreshStatusBar();

        Nav.SelectedItem = Nav.MenuItems[0];
        NavigateTo("launch");
    }

    private void TryApplyBackdrop()
    {
        try
        {
            SystemBackdrop = new MicaBackdrop();
            return;
        }
        catch
        {
            // Windows 10 没有 Mica，降级到 Acrylic。
        }

        try
        {
            SystemBackdrop = new DesktopAcrylicBackdrop();
        }
        catch
        {
            // 两者都不可用时保持纯色背景。
        }
    }

    public void RefreshStatusBar()
    {
        var services = AppServices.Current;
        HubAccountText.Text = services.HubAccountSummary();
        McAccountText.Text = "当前 MC 账号：" + services.AccountSummary();
        AccountText.Text = services.AccountSummary();
    }

    private void OnNavigationSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.IsSettingsSelected)
        {
            ContentFrame.Navigate(typeof(SettingsPage));
            return;
        }

        if (args.SelectedItem is NavigationViewItem item)
        {
            NavigateTo(item.Tag?.ToString() ?? "launch");
        }
    }

    private void NavigateTo(string tag)
    {
        switch (tag)
        {
            case "versions":
                ContentFrame.Navigate(typeof(VersionsPage));
                break;
            case "instances":
                ContentFrame.Navigate(typeof(InstancesPage));
                break;
            case "link":
                ContentFrame.Navigate(typeof(LinkPage));
                break;
            case "social":
                ContentFrame.Navigate(typeof(CommunityPage));
                break;
            case "info":
                ContentFrame.Navigate(typeof(PlaceholderPage), "info");
                break;
            default:
                ContentFrame.Navigate(typeof(LaunchPage));
                break;
        }
    }
}

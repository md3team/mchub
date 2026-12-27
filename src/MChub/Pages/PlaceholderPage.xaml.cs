using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using MChub.Services;

namespace MChub.Pages;

public sealed partial class PlaceholderPage : Page
{
    public PlaceholderPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        var key = e.Parameter as string ?? "Link";

        (TitleText.Text, SubtitleText.Text) = key switch
        {
            "Link" => ("联机", "MChub Link：三模式房间权限、正版验证开关、P2P 与云端中继。"),
            "Social" => ("社区", "MChub Social：类 Steam 好友、私聊、群组、语音与强制举报。"),
            "Info" => ("资讯", "MChub Info：AI 每日资讯与服务器数据查询。"),
            _ => ("模块占位", "Phase 0 占位页。")
        };

        ModuleList.ItemsSource = BackendRegistry.ForPage(key);
    }
}

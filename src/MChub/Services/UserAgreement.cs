using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MChub.Services;

/// <summary>首次使用下载/启动功能时弹出的用户协议；同意状态只写本地配置。</summary>
public static class UserAgreement
{
    public const string Version = "1.0";

    public const string Text =
        "MChub 仅提供网络下载工具能力，不托管、不分发 Minecraft 游戏本体文件，也不提供任何绕过正版验证的功能。\n\n" +
        "· 游戏的全部版权归 Mojang / Microsoft 所有，使用需遵守 Minecraft EULA。\n" +
        "· 版本清单与游戏文件优先从 Mojang 官方源获取，官方源不可用时使用第三方镜像源兜底。\n" +
        "· 本版本为内部测试版：MChub 平台账号尚未接入，好友与联机功能在后续阶段提供。\n" +
        "· 离线登录仅用于本地游玩，绝不注入 Authlib 或伪造正版认证。\n" +
        "· 微软正版登录使用 OAuth 2.0 设备代码流，令牌只保存在本机配置中。\n\n" +
        "点击「我已阅读并同意」即表示你理解并接受以上内容。";

    public static async Task<bool> EnsureAcceptedAsync(XamlRoot xamlRoot)
    {
        var services = AppServices.Current;
        if (services.Config.AgreementAccepted && services.Config.AgreementVersion == Version)
        {
            return true;
        }

        var dialog = new ContentDialog
        {
            Title = "用户协议与版权声明",
            Content = new TextBlock
            {
                Text = Text,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            },
            PrimaryButtonText = "我已阅读并同意",
            CloseButtonText = "暂不同意",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = xamlRoot
        };

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary) return false;

        services.Config.AgreementAccepted = true;
        services.Config.AgreementVersion = Version;
        try
        {
            services.Store.Save(services.Config);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

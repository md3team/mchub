namespace MChub.Services;

/// <summary>
/// Phase 0 接口桩：只声明能力清单，不发起任何网络请求、不连接 MChub 后端。
/// Phase 1 接入账号 / 信令 / 社区 API 时替换实现即可。
/// </summary>
public interface IMChubBackendModule
{
    string Name { get; }
    IReadOnlyList<string> PendingApis { get; }
}

public sealed class BackendModuleStub : IMChubBackendModule
{
    public BackendModuleStub(string name, IReadOnlyList<string> pendingApis)
    {
        Name = name;
        PendingApis = pendingApis;
    }

    public string Name { get; }
    public IReadOnlyList<string> PendingApis { get; }
}

public static class BackendRegistry
{
    private static readonly IReadOnlyList<IMChubBackendModule> LinkModules =
    [
        new BackendModuleStub("MChub Link · 房间", ["仅限好友", "大厅公开", "暗号模式", "正版验证开关"]),
        new BackendModuleStub("MChub Link · 网络", ["P2P 直连", "云端中继", "信令服务"]),
        new BackendModuleStub("好友状态检测", ["主菜单", "单人游戏", "局域网", "多人服务器"])
    ];

    private static readonly IReadOnlyList<IMChubBackendModule> SocialModules =
    [
        new BackendModuleStub("好友与私聊", ["好友列表", "私聊", "最近玩伴"]),
        new BackendModuleStub("群组与语音", ["群组消息", "WebRTC 语音"]),
        new BackendModuleStub("安全管控", ["举报按钮", "敏感词过滤", "后台审核"])
    ];

    private static readonly IReadOnlyList<IMChubBackendModule> InfoModules =
    [
        new BackendModuleStub("AI 每日资讯", ["RSS 抓取", "DeepSeek 自动总结", "AI 免责提示"]),
        new BackendModuleStub("数据查询", ["Hypixel 接口", "MD3 列车数据"])
    ];

    public static IReadOnlyList<IMChubBackendModule> ForPage(string pageKey) => pageKey switch
    {
        "Link" => LinkModules,
        "Social" => SocialModules,
        "Info" => InfoModules,
        _ => Array.Empty<IMChubBackendModule>()
    };
}

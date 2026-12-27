namespace MChub.Core.Minecraft;

/// <summary>版本库筛选分类。</summary>
public enum VersionChannel
{
    /// <summary>全部版本。</summary>
    All,

    /// <summary>正式版（release）。</summary>
    Release,

    /// <summary>测试版（快照、预发布、候选版，但不含愚人节版）。</summary>
    Snapshot,

    /// <summary>愚人节版（Mojang 愚人节玩笑快照）。</summary>
    AprilFools,

    /// <summary>远古版本（Beta / Alpha）。</summary>
    Legacy,
}

/// <summary>按 Mojang 版本清单的 type 与已知愚人节版本 ID 给版本分类。</summary>
public static class VersionClassifier
{
    /// <summary>官方清单中已知的愚人节版本 ID（type 均为 snapshot，需要单独识别）。</summary>
    private static readonly HashSet<string> AprilFoolsIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "15w14a",
        "1.RV-Pre1",
        "3D Shareware v1.34",
        "20w14infinite",
        "22w13oneBlockAtATime",
        "23w13a_or_b",
        "24w14potato",
        "25w14craftmine",
    };

    /// <summary>新版愚人节版本可能以特征词命名，用特征兜底。</summary>
    private static readonly string[] AprilFoolsMarkers =
    [
        "infinite",
        "oneblockatatime",
        "potato",
        "craftmine",
        "3d shareware",
        "rv-pre",
    ];

    public static bool IsAprilFools(string versionId)
    {
        var id = (versionId ?? string.Empty).Trim();
        if (id.Length == 0) return false;
        if (AprilFoolsIds.Contains(id)) return true;
        return AprilFoolsMarkers.Any(marker => id.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    public static VersionChannel Classify(string versionId, string type)
    {
        if (IsAprilFools(versionId)) return VersionChannel.AprilFools;

        return type?.ToLowerInvariant() switch
        {
            "release" => VersionChannel.Release,
            "snapshot" => VersionChannel.Snapshot,
            "old_beta" => VersionChannel.Legacy,
            "old_alpha" => VersionChannel.Legacy,
            _ => VersionChannel.Snapshot,
        };
    }

    public static bool Matches(VersionChannel channel, string versionId, string type)
        => channel == VersionChannel.All || Classify(versionId, type) == channel;

    public static string Label(VersionChannel channel) => channel switch
    {
        VersionChannel.Release => "正式版",
        VersionChannel.Snapshot => "测试版",
        VersionChannel.AprilFools => "愚人节版",
        VersionChannel.Legacy => "旧版",
        _ => "全部版本",
    };

    /// <summary>界面里展示的版本类型文案。</summary>
    public static string TypeLabel(string versionId, string type)
    {
        if (IsAprilFools(versionId)) return "愚人节版";
        return type?.ToLowerInvariant() switch
        {
            "release" => "正式版",
            "snapshot" => "测试版",
            "old_beta" => "旧版 Beta",
            "old_alpha" => "旧版 Alpha",
            _ => type ?? string.Empty,
        };
    }
}

using MChub.Core.Models;

namespace MChub.Core.Minecraft;

/// <summary>加载器版本（inheritsFrom）与原版版本的合并规则。</summary>
public static class VersionInheritance
{
    /// <summary>把父版本与子版本（加载器）合并成一个可直接启动的版本描述。</summary>
    public static VersionJson Merge(VersionJson parent, VersionJson child)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(child);

        return new VersionJson
        {
            Id = child.Id,
            Type = child.Type ?? parent.Type,
            MainClass = child.MainClass ?? parent.MainClass,
            MinimumLauncherVersion = child.MinimumLauncherVersion ?? parent.MinimumLauncherVersion,
            Assets = child.Assets ?? parent.Assets,
            AssetIndex = child.AssetIndex ?? parent.AssetIndex,
            Downloads = child.Downloads ?? parent.Downloads,
            Jar = child.Jar ?? parent.Id,
            JavaVersion = child.JavaVersion ?? parent.JavaVersion,
            Libraries = [.. parent.Libraries, .. child.Libraries],
            Arguments = MergeArguments(parent.Arguments, child.Arguments),
            MinecraftArguments = child.MinecraftArguments ?? parent.MinecraftArguments,
            Logging = child.Logging ?? parent.Logging,
            InheritsFrom = child.InheritsFrom,
        };
    }

    private static ArgumentsNode? MergeArguments(ArgumentsNode? parent, ArgumentsNode? child)
    {
        if (parent is null)
        {
            return child;
        }

        if (child is null)
        {
            return parent;
        }

        // Forge/NeoForge 的版本 JSON 只补充少量参数（例如 --launchTarget forge_client），
        // 必须拼在父版本参数之后；Fabric 的 game 列表为空，直接用父版本。
        return new ArgumentsNode
        {
            Game = [.. parent.Game ?? [], .. child.Game ?? []],
            Jvm = [.. child.Jvm ?? [], .. parent.Jvm ?? []],
        };
    }
}

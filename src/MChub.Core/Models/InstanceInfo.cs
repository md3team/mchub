namespace MChub.Core.Models;

/// <summary>本地实例信息（MChub 自管实例或从 PCL 扫描到的只读实例）。</summary>
/// <param name="Name">实例名（唯一，同时作为目录名）。</param>
/// <param name="Directory">实例目录绝对路径。</param>
/// <param name="Source">来源："MChub" 或 "PCL"。</param>
/// <param name="Version">绑定的版本 id，可为空（未完成安装）。</param>
/// <param name="IsReady">是否完成安装（版本 JSON 与 jar 存在）。</param>
public sealed record InstanceInfo(
    string Name,
    string Directory,
    string Source,
    string? Version,
    bool IsReady);

/// <summary>实例内各子目录的布局，用于创建与清理。</summary>
public sealed class InstanceLayout
{
    public required string Directory { get; init; }
    public string Mods => Path.Combine(Directory, "mods");
    public string Saves => Path.Combine(Directory, "saves");
    public string Config => Path.Combine(Directory, "config");
    public string ResourcePacks => Path.Combine(Directory, "resourcepacks");
    public string ShaderPacks => Path.Combine(Directory, "shaderpacks");
    public string Screenshots => Path.Combine(Directory, "screenshots");
    public string Logs => Path.Combine(Directory, "logs");
    public string OptionsFile => Path.Combine(Directory, "options.txt");
    public string InstanceJson => Path.Combine(Directory, "instance.json");

    public IEnumerable<string> DirectoriesToCreate()
    {
        yield return Directory;
        yield return Mods;
        yield return Saves;
        yield return Config;
        yield return ResourcePacks;
        yield return ShaderPacks;
        yield return Screenshots;
        yield return Logs;
    }
}

using System.Text.Json.Serialization;

namespace MChub.Core.Models;

/// <summary>资源索引（assets/indexes/{id}.json）。</summary>
public sealed class AssetIndexJson
{
    [JsonPropertyName("objects")]
    public Dictionary<string, AssetObject> Objects { get; set; } = [];
}

public sealed class AssetObject
{
    [JsonPropertyName("hash")]
    public string Hash { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }
}

using System.Text.Json;
using MChub.Core.Models;
using MChub.Core.Paths;

namespace MChub.Core.Instances;

/// <summary>实例目录里的 instance.json（MChub 自管实例的元数据）。</summary>
public sealed record InstanceManifest
{
    public required string Name { get; init; }

    public string? VersionId { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}

/// <summary>MChub 自管实例的创建、列出与删除。所有路径都限制在 instances 目录内。</summary>
public sealed class InstanceManager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly McPaths _paths;

    public InstanceManager(McPaths paths)
    {
        _paths = paths;
    }

    public IReadOnlyList<InstanceInfo> List()
    {
        if (!Directory.Exists(_paths.Instances))
        {
            return [];
        }

        var instances = new List<InstanceInfo>();
        foreach (var directory in Directory.GetDirectories(_paths.Instances))
        {
            var name = Path.GetFileName(directory);
            if (!McPaths.IsValidInstanceName(name))
            {
                continue;
            }

            var manifest = ReadManifest(name);
            var version = manifest?.VersionId;
            var ready = !string.IsNullOrEmpty(version)
                && File.Exists(_paths.VersionJsonPath(version))
                && File.Exists(_paths.VersionJarPath(version));

            instances.Add(new InstanceInfo(name, directory, "MChub", version, ready));
        }

        return instances
            .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public InstanceInfo Create(string name, string? versionId)
    {
        if (!McPaths.IsValidInstanceName(name))
        {
            throw new ArgumentException("实例名不合法：不能为空、不能含路径字符、长度不超过 64。", nameof(name));
        }

        var directory = _paths.InstanceDir(name);
        if (Directory.Exists(directory))
        {
            throw new InvalidOperationException($"实例已存在：{name}");
        }

        var layout = _paths.Instance(name);
        foreach (var child in layout.DirectoriesToCreate())
        {
            Directory.CreateDirectory(child);
        }

        var manifest = new InstanceManifest
        {
            Name = name,
            VersionId = versionId,
            CreatedAt = DateTimeOffset.Now,
        };
        File.WriteAllText(layout.InstanceJson, JsonSerializer.Serialize(manifest, JsonOptions));

        return new InstanceInfo(name, directory, "MChub", versionId, IsReady(versionId));
    }

    public bool Delete(string name)
    {
        if (!McPaths.IsValidInstanceName(name))
        {
            return false;
        }

        var directory = _paths.InstanceDir(name);
        if (!Directory.Exists(directory))
        {
            return false;
        }

        Directory.Delete(directory, recursive: true);
        return true;
    }

    public InstanceManifest? ReadManifest(string name)
    {
        if (!McPaths.IsValidInstanceName(name))
        {
            return null;
        }

        var file = Path.Combine(_paths.InstanceDir(name), "instance.json");
        if (!File.Exists(file))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<InstanceManifest>(File.ReadAllText(file), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private bool IsReady(string? versionId) =>
        !string.IsNullOrEmpty(versionId)
        && File.Exists(_paths.VersionJsonPath(versionId))
        && File.Exists(_paths.VersionJarPath(versionId));
}

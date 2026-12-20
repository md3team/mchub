using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MChub.Core.Mods;

public sealed record ModEntry(
    string FileName,
    string Name,
    string? Version,
    string? ModId,
    string? Loader,
    bool Enabled,
    long Size)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Version) ? Name : $"{Name} {Version}";
}

/// <summary>实例 mods 目录管理：列举、启用/禁用（改扩展名）、删除。</summary>
public sealed class ModManager
{
    public const string ModsFolderName = "mods";

    public string ModsDirectory(string instanceDir) => Path.Combine(instanceDir, ModsFolderName);

    public IReadOnlyList<ModEntry> List(string instanceDir)
    {
        var directory = ModsDirectory(instanceDir);
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var result = new List<ModEntry>();
        foreach (var path in Directory.EnumerateFiles(directory))
        {
            var fileName = Path.GetFileName(path);
            var enabled = fileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);
            if (!enabled && !fileName.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var metadata = ModMetadataReader.Read(path);
            result.Add(new ModEntry(
                fileName,
                metadata.Name,
                metadata.Version,
                metadata.ModId,
                metadata.Loader,
                enabled,
                new FileInfo(path).Length));
        }

        return result
            .OrderByDescending(m => m.Enabled)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public bool SetEnabled(string instanceDir, string fileName, bool enabled)
    {
        var directory = ModsDirectory(instanceDir);
        var sourceName = enabled
            ? (fileName.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase) ? fileName[..^".disabled".Length] : null)
            : (fileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) ? fileName + ".disabled" : null);

        if (sourceName is null)
        {
            return false;
        }

        var source = Path.Combine(directory, fileName);
        var target = Path.Combine(directory, sourceName);
        if (!File.Exists(source))
        {
            return false;
        }

        if (File.Exists(target))
        {
            File.Delete(target);
        }

        File.Move(source, target);
        return true;
    }

    public bool Delete(string instanceDir, string fileName)
    {
        var path = Path.Combine(ModsDirectory(instanceDir), fileName);
        if (!File.Exists(path))
        {
            return false;
        }

        File.Delete(path);
        return true;
    }

    /// <summary>把下载好的 jar 放进实例 mods 目录（已存在同名文件时覆盖）。</summary>
    public string Add(string instanceDir, string sourceJar)
    {
        var directory = ModsDirectory(instanceDir);
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, Path.GetFileName(sourceJar));
        if (!string.Equals(Path.GetFullPath(sourceJar), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(sourceJar, target, overwrite: true);
        }

        return target;
    }
}

public readonly record struct ModMetadata(string Name, string? Version, string? ModId, string? Loader);

/// <summary>读取 jar 内的 mod 元数据：Fabric / Quilt / Forge / NeoForge，失败时退回文件名。</summary>
public static class ModMetadataReader
{
    private static readonly Regex TomlKeyValue = new(
        "(?<key>[A-Za-z_]+)\\s*=\\s*\"(?<value>[^\"]*)\"",
        RegexOptions.Compiled);

    public static ModMetadata Read(string jarPath)
    {
        var fallback = new ModMetadata(Path.GetFileNameWithoutExtension(jarPath), null, null, null);
        try
        {
            using var archive = ZipFile.OpenRead(jarPath);

            var fabric = archive.GetEntry("fabric.mod.json");
            if (fabric is not null)
            {
                using var stream = fabric.Open();
                using var document = JsonDocument.Parse(stream);
                var root = document.RootElement;
                return new ModMetadata(
                    GetString(root, "name") ?? GetString(root, "id") ?? fallback.Name,
                    GetString(root, "version"),
                    GetString(root, "id"),
                    "fabric");
            }

            var quilt = archive.GetEntry("quilt.mod.json");
            if (quilt is not null)
            {
                using var stream = quilt.Open();
                using var document = JsonDocument.Parse(stream);
                var root = document.RootElement;
                var loader = root.TryGetProperty("quilt_loader", out var ql) ? ql : default;
                return new ModMetadata(
                    GetNestedString(loader, "metadata", "name") ?? GetNestedString(loader, "id") ?? fallback.Name,
                    GetNestedString(loader, "version"),
                    GetNestedString(loader, "id"),
                    "quilt");
            }

            foreach (var entryName in new[] { "META-INF/neoforge.mods.toml", "META-INF/mods.toml" })
            {
                var toml = archive.GetEntry(entryName);
                if (toml is null)
                {
                    continue;
                }

                using var stream = toml.Open();
                using var reader = new StreamReader(stream);
                var text = reader.ReadToEnd();
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (Match match in TomlKeyValue.Matches(text))
                {
                    values.TryAdd(match.Groups["key"].Value, match.Groups["value"].Value);
                }

                var loader = entryName.Contains("neoforge", StringComparison.OrdinalIgnoreCase) ? "neoforge" : "forge";
                return new ModMetadata(
                    values.GetValueOrDefault("displayName") ?? values.GetValueOrDefault("modId") ?? fallback.Name,
                    values.GetValueOrDefault("version"),
                    values.GetValueOrDefault("modId"),
                    loader);
            }
        }
        catch (Exception)
        {
            // jar 损坏或不是 zip：退回文件名。
        }

        return fallback;
    }

    private static string? GetString(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string? GetNestedString(JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var part in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(part, out current))
            {
                return null;
            }
        }

        return current.ValueKind == JsonValueKind.String ? current.GetString() : null;
    }
}

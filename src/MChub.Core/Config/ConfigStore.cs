using System.Text.Json;

namespace MChub.Core.Config;

/// <summary>config.json 读写：原子写入 + 损坏时备份回退默认值。</summary>
public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public ConfigStore(string? filePath = null)
    {
        FilePath = filePath ?? DefaultPath;
    }

    public string FilePath { get; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MChub",
        "config.json");

    public MChubConfig Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new MChubConfig();
            }

            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<MChubConfig>(json, JsonOptions) ?? new MChubConfig();
        }
        catch (Exception)
        {
            TryBackupCorrupted();
            return new MChubConfig();
        }
    }

    public void Save(MChubConfig config)
    {
        var dir = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(dir);

        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, JsonOptions));
        File.Move(tmp, FilePath, overwrite: true);
    }

    private void TryBackupCorrupted()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                File.Copy(FilePath, FilePath + ".corrupt", overwrite: true);
            }
        }
        catch
        {
            // 备份失败不影响启动，配置回退默认值即可。
        }
    }
}

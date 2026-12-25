namespace MChub.Server.Services;

/// <summary>头像类 data URL 的通用校验（离线头像复用）。</summary>
public static class ImageDataHelper
{
    public static readonly Dictionary<string, string> MimeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/png"] = "png",
        ["image/jpeg"] = "jpg",
        ["image/jpg"] = "jpg",
        ["image/webp"] = "webp",
        ["image/gif"] = "gif",
    };

    public static (byte[]? Bytes, string Ext, string? Error) Decode(string? dataUrl, long maxBytes, string label)
    {
        var raw = (dataUrl ?? string.Empty).Trim();
        if (raw.Length == 0)
        {
            return (null, "", $"缺少{label}数据。");
        }

        var comma = raw.IndexOf(',');
        if (!raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || comma < 0)
        {
            return (null, "", $"{label}数据格式无效。");
        }

        var header = raw[5..comma];
        var payload = raw[(comma + 1)..];
        var semicolon = header.IndexOf(';');
        var mime = (semicolon >= 0 ? header[..semicolon] : header).Trim().ToLowerInvariant();
        var isBase64 = semicolon >= 0 && header[(semicolon + 1)..].Contains("base64", StringComparison.OrdinalIgnoreCase);
        if (!isBase64 || !MimeExtensions.TryGetValue(mime, out var ext))
        {
            return (null, "", $"仅支持 png、jpg、webp、gif 格式的图片。");
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(payload);
        }
        catch (FormatException)
        {
            return (null, "", $"{label}数据格式无效。");
        }

        if (bytes.Length == 0)
        {
            return (null, "", $"{label}内容为空。");
        }

        if (bytes.Length > maxBytes)
        {
            return (null, "", $"{label}大小不能超过 {Math.Max(1, maxBytes / 1024 / 1024)}MB。");
        }

        if (!LooksLikeImage(bytes, ext))
        {
            return (null, "", $"{label}内容与图片格式不符。");
        }

        return (bytes, ext, null);
    }

    public static bool LooksLikeImage(byte[] bytes, string ext)
    {
        return ext switch
        {
            "png" => bytes.Length >= 8
                && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
                && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A,
            "jpg" => bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
            "gif" => bytes.Length >= 6
                && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38
                && (bytes[4] == 0x37 || bytes[4] == 0x39) && bytes[5] == 0x61,
            "webp" => bytes.Length >= 12
                && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
                && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50,
            _ => false,
        };
    }
}

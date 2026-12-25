using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MChub.Server.Auth;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

/// <summary>个人中心：头像、密码、邮箱、设置（GET/PUT /api/me/settings）。</summary>
public static class MeEndpoints
{
    private const long AvatarMaxBytes = 2 * 1024 * 1024;
    private const int SignatureMaxLength = 100;

    private static readonly JsonSerializerOptions SettingsJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly Regex ThemeColorRegex = new("^(?:[A-Za-z][A-Za-z0-9_-]{0,31}|#[0-9A-Fa-f]{3,8})$", RegexOptions.Compiled);
    private static readonly Regex BackgroundIdRegex = new("^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$", RegexOptions.Compiled);
    private static readonly Regex EmailRegex = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    private static readonly string[] AllowedLanguages = { "zh-CN", "en-GB", "en-US", "ru", "fr" };
    private static readonly string[] AllowedVersionIsolation = { "isolated", "shared" };
    private static readonly string[] FreeThemes = { "bluewhite", "cyan", "cyan-purple", "blue-purple" };
    private const string DefaultTheme = "bluewhite";

    private static readonly Dictionary<string, string> AvatarMimeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/png"] = "png",
        ["image/jpeg"] = "jpg",
        ["image/jpg"] = "jpg",
        ["image/webp"] = "webp",
        ["image/gif"] = "gif",
    };

    public static void MapMeEndpoints(this WebApplication app)
    {
        var support = SupportConfig.Read(app.Configuration);

        // POST /api/me/avatar
        app.MapPost("/api/me/avatar", async (
            AvatarUploadRequest request,
            HttpContext context,
            AppDbContext db,
            IWebHostEnvironment env) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == me);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            var dataUrl = (request.DataUrl ?? string.Empty).Trim();
            if (dataUrl.Length == 0)
            {
                return Results.BadRequest(new { message = "缺少头像数据。" });
            }

            var comma = dataUrl.IndexOf(',');
            if (!dataUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || comma < 0)
            {
                return Results.BadRequest(new { message = "头像数据格式无效。" });
            }

            var header = dataUrl[5..comma]; // e.g. "image/png;base64"
            var payload = dataUrl[(comma + 1)..];
            var semicolon = header.IndexOf(';');
            var mime = (semicolon >= 0 ? header[..semicolon] : header).Trim().ToLowerInvariant();
            var isBase64 = semicolon >= 0 && header[(semicolon + 1)..].Contains("base64", StringComparison.OrdinalIgnoreCase);
            if (!isBase64 || !AvatarMimeExtensions.TryGetValue(mime, out var ext))
            {
                return Results.BadRequest(new { message = "仅支持 png、jpg、webp、gif 格式的图片。" });
            }

            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(payload);
            }
            catch (FormatException)
            {
                return Results.BadRequest(new { message = "头像数据格式无效。" });
            }

            if (bytes.Length == 0)
            {
                return Results.BadRequest(new { message = "头像内容为空。" });
            }

            if (bytes.Length > AvatarMaxBytes)
            {
                return Results.BadRequest(new { message = "头像大小不能超过 2MB。" });
            }

            if (!LooksLikeImage(bytes, ext))
            {
                return Results.BadRequest(new { message = "头像内容与图片格式不符。" });
            }

            var webRoot = string.IsNullOrEmpty(env.WebRootPath)
                ? Path.Combine(env.ContentRootPath, "wwwroot")
                : env.WebRootPath;
            var avatarDir = Path.Combine(webRoot, "avatars");
            Directory.CreateDirectory(avatarDir);
            var fileName = $"{user.Id:N}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.{ext}";
            await File.WriteAllBytesAsync(Path.Combine(avatarDir, fileName), bytes);

            // 清理旧头像文件（仅限 /avatars/ 下）
            if (!string.IsNullOrEmpty(user.AvatarUrl)
                && user.AvatarUrl.StartsWith("/avatars/", StringComparison.Ordinal)
                && !user.AvatarUrl.EndsWith("/" + fileName, StringComparison.Ordinal))
            {
                var oldName = Path.GetFileName(user.AvatarUrl);
                if (!string.IsNullOrEmpty(oldName) && oldName != fileName)
                {
                    try
                    {
                        var oldPath = Path.Combine(avatarDir, oldName);
                        if (File.Exists(oldPath))
                        {
                            File.Delete(oldPath);
                        }
                    }
                    catch
                    {
                        // 旧文件清理失败不影响上传结果
                    }
                }
            }

            user.AvatarUrl = $"/avatars/{fileName}";
            await db.SaveChangesAsync();
            return Results.Ok(new { avatarUrl = user.AvatarUrl });
        });

        // POST /api/me/password
        app.MapPost("/api/me/password", async (
            PasswordChangeRequest request,
            HttpContext context,
            AppDbContext db,
            PasswordHasher hasher) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == me);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            var current = request.CurrentPassword ?? string.Empty;
            var next = request.NewPassword ?? string.Empty;
            if (current.Length == 0 || next.Length == 0)
            {
                return Results.BadRequest(new { message = "请填写当前密码与新密码。" });
            }

            if (next.Length < 8)
            {
                return Results.BadRequest(new { message = "新密码长度至少为 8 位。" });
            }

            if (!hasher.Verify(current, user.PasswordHash, user.PasswordSalt))
            {
                return Results.BadRequest(new { message = "当前密码不正确。" });
            }

            var (hash, salt) = hasher.Hash(next);
            user.PasswordHash = hash;
            user.PasswordSalt = salt;
            await db.SaveChangesAsync();
            return Results.Ok(new { status = "ok" });
        });

        // POST /api/me/email
        app.MapPost("/api/me/email", async (
            EmailChangeRequest request,
            HttpContext context,
            AppDbContext db,
            PasswordHasher hasher) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == me);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            var email = (request.NewEmail ?? string.Empty).Trim().ToLowerInvariant();
            var password = request.Password ?? string.Empty;
            if (!EmailRegex.IsMatch(email) || email.Length > 254)
            {
                return Results.BadRequest(new { message = "邮箱格式不正确。" });
            }

            if (password.Length == 0 || !hasher.Verify(password, user.PasswordHash, user.PasswordSalt))
            {
                return Results.BadRequest(new { message = "密码不正确。" });
            }

            if (await db.Users.AnyAsync(u => u.Email == email && u.Id != me))
            {
                return Results.Conflict(new { message = "该邮箱已被其他账号使用。" });
            }

            user.Email = email;
            await db.SaveChangesAsync();
            return Results.Ok(new { email = user.Email });
        });

        // GET /api/me/settings
        app.MapGet("/api/me/settings", async (HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == me);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            if (SupportConfig.EnsureSupport(user, support.Usernames))
            {
                await db.SaveChangesAsync();
            }

            return Results.Ok(Effective(ParseSettings(user.SettingsJson), user.IsSupport));
        });

        // PUT /api/me/settings（任意子集）
        app.MapPut("/api/me/settings", async (SettingsUpdate request, HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == me);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            if (SupportConfig.EnsureSupport(user, support.Usernames))
            {
                await db.SaveChangesAsync();
            }

            // Support 专属校验先于其他校验，命中直接 403。
            if (!user.IsSupport)
            {
                var wantsTheme = request.ThemeColor is not null && !IsFreeTheme(request.ThemeColor.Trim());
                var wantsSignature = request.Signature is not null && request.Signature.Trim().Length > 0;
                if (wantsTheme || wantsSignature)
                {
                    return Results.Json(new { message = "该设置仅 Support 可用。" }, statusCode: StatusCodes.Status403Forbidden);
                }
            }

            var current = ParseSettings(user.SettingsJson);
            var language = current.Language;
            var themeColor = current.ThemeColor;
            var backgroundId = current.BackgroundId;
            var showTerms = current.ShowTerms;
            var newsEmail = current.NewsEmail;
            var versionIsolation = current.VersionIsolation;
            var downloadSpeedLimitKb = current.DownloadSpeedLimitKb;
            var memoryGb = current.MemoryGb;
            var signature = current.Signature;
            var showReligionTerms = current.ShowReligionTerms;

            if (request.Language is not null)
            {
                var value = request.Language.Trim();
                if (!AllowedLanguages.Contains(value, StringComparer.Ordinal))
                {
                    return Results.BadRequest(new { message = "语言可选 zh-CN、en-GB、en-US、ru、fr。" });
                }

                language = value;
            }

            if (request.ThemeColor is not null)
            {
                var value = request.ThemeColor.Trim();
                if (!ThemeColorRegex.IsMatch(value))
                {
                    return Results.BadRequest(new { message = "主题色格式无效。" });
                }

                themeColor = value;
            }

            if (request.BackgroundId is not null)
            {
                var value = request.BackgroundId.Trim();
                if (!BackgroundIdRegex.IsMatch(value))
                {
                    return Results.BadRequest(new { message = "背景 ID 格式无效。" });
                }

                backgroundId = value;
            }

            if (request.ShowTerms is not null)
            {
                showTerms = request.ShowTerms.Value;
            }

            if (request.NewsEmail is not null)
            {
                newsEmail = request.NewsEmail.Value;
            }

            if (request.VersionIsolation is not null)
            {
                var value = request.VersionIsolation.Trim();
                if (!AllowedVersionIsolation.Contains(value, StringComparer.Ordinal))
                {
                    return Results.BadRequest(new { message = "版本隔离只能是 isolated 或 shared。" });
                }

                versionIsolation = value;
            }

            if (request.DownloadSpeedLimitKb is not null)
            {
                if (request.DownloadSpeedLimitKb.Value is < 0 or > 1000000)
                {
                    return Results.BadRequest(new { message = "下载限速需在 0~1000000 KB/s 之间。" });
                }

                downloadSpeedLimitKb = request.DownloadSpeedLimitKb.Value;
            }

            if (request.MemoryGb is not null)
            {
                var value = request.MemoryGb.Value;
                if (double.IsNaN(value) || value < 0.1 || value > 100)
                {
                    return Results.BadRequest(new { message = "很抱歉无法做到这样的优化，但 MD3 团队会努力的。" });
                }

                memoryGb = Math.Round(value, 2);
            }

            if (request.Signature is not null)
            {
                signature = request.Signature.Trim();
                if (new StringInfo(signature).LengthInTextElements > SignatureMaxLength)
                {
                    return Results.BadRequest(new { message = "签名最多 100 个字。" });
                }
            }

            if (request.ShowReligionTerms is not null)
            {
                showReligionTerms = request.ShowReligionTerms.Value;
            }

            // 非 Support 只允许免费配色集合与空签名
            if (!user.IsSupport)
            {
                themeColor = IsFreeTheme(themeColor) ? themeColor : DefaultTheme;
                signature = string.Empty;
            }

            var updated = new SettingsDto(
                language,
                themeColor,
                backgroundId,
                showTerms,
                newsEmail,
                versionIsolation,
                downloadSpeedLimitKb,
                memoryGb,
                signature,
                showReligionTerms);
            user.SettingsJson = JsonSerializer.Serialize(updated, SettingsJsonOptions);
            await db.SaveChangesAsync();
            return Results.Ok(Effective(updated, user.IsSupport));
        });
    }

    private static SettingsDto ParseSettings(string? json)
    {
        var fallback = DefaultSettings();
        if (string.IsNullOrWhiteSpace(json))
        {
            return fallback;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<SettingsDto>(json, SettingsJsonOptions);
            if (parsed is null)
            {
                return fallback;
            }

            return Sanitize(parsed);
        }
        catch (JsonException)
        {
            return fallback;
        }
    }

    private static SettingsDto DefaultSettings()
        => new("zh-CN", DefaultTheme, "default", true, false, "isolated", 0, 4, string.Empty, false);

    private static SettingsDto Sanitize(SettingsDto settings)
    {
        var language = AllowedLanguages.Contains(settings.Language ?? string.Empty)
            ? settings.Language!
            : "zh-CN";
        var themeColor = ThemeColorRegex.IsMatch(settings.ThemeColor ?? string.Empty)
            ? settings.ThemeColor!
            : DefaultTheme;
        var backgroundId = BackgroundIdRegex.IsMatch(settings.BackgroundId ?? string.Empty)
            ? settings.BackgroundId!
            : "default";
        var versionIsolation = AllowedVersionIsolation.Contains(settings.VersionIsolation ?? string.Empty)
            ? settings.VersionIsolation!
            : "isolated";
        var limit = Math.Clamp(settings.DownloadSpeedLimitKb, 0, 1000000);
        var memory = double.IsNaN(settings.MemoryGb)
            ? 4
            : Math.Clamp(settings.MemoryGb, 0.1, 100);
        var signature = settings.Signature ?? string.Empty;
        if (signature.Length > SignatureMaxLength)
        {
            signature = signature[..SignatureMaxLength];
        }

        return new SettingsDto(
            language,
            themeColor,
            backgroundId,
            settings.ShowTerms,
            settings.NewsEmail,
            versionIsolation,
            limit,
            memory,
            signature,
            settings.ShowReligionTerms);
    }

    private static SettingsDto Effective(SettingsDto settings, bool isSupport)
    {
        if (isSupport)
        {
            return settings;
        }

        var clean = Sanitize(settings);
        return clean with
        {
            ThemeColor = IsFreeTheme(clean.ThemeColor) ? clean.ThemeColor : DefaultTheme,
            Signature = string.Empty,
        };
    }

    private static bool IsFreeTheme(string id) => FreeThemes.Contains(id, StringComparer.Ordinal);

    private static bool LooksLikeImage(byte[] bytes, string ext)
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

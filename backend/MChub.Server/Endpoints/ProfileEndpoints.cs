using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

/// <summary>v7.0：离线账号头像（按平台账号 + 离线用户名保存）与公开个人主页。</summary>
public static class ProfileEndpoints
{
    private const long AvatarMaxBytes = 2 * 1024 * 1024;
    private static readonly Regex OfflineNameRegex = new("^[A-Za-z0-9_]{1,32}$", RegexOptions.Compiled);

    public static void MapProfileEndpoints(this WebApplication app)
    {
        app.MapGet("/api/me/offline-avatars", async (HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var rows = await db.OfflineAvatars.Where(a => a.UserId == me).ToListAsync();
            return Results.Ok(rows
                .OrderBy(a => a.OfflineName, StringComparer.OrdinalIgnoreCase)
                .Select(a => new OfflineAvatarDto(a.OfflineName, a.Url))
                .ToList());
        });

        app.MapPost("/api/me/offline-avatars/{name}", async (
            string name,
            OfflineAvatarRequest request,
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

            var offlineName = (name ?? string.Empty).Trim();
            if (!OfflineNameRegex.IsMatch(offlineName))
            {
                return Results.BadRequest(new { message = "离线用户名只能包含 1~32 位字母、数字或下划线。" });
            }

            var (bytes, ext, error) = ImageDataHelper.Decode(request.DataUrl, AvatarMaxBytes, "头像");
            if (error is not null || bytes is null)
            {
                return Results.BadRequest(new { message = error ?? "头像数据无效。" });
            }

            var webRoot = WebRootOf(env);
            var dir = Path.Combine(webRoot, "offline-avatars", me.ToString("N"));
            Directory.CreateDirectory(dir);
            var fileName = $"{offlineName.ToLowerInvariant()}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.{ext}";
            await File.WriteAllBytesAsync(Path.Combine(dir, fileName), bytes);
            var url = $"/offline-avatars/{me:N}/{fileName}";

            var row = await db.OfflineAvatars.FirstOrDefaultAsync(a => a.UserId == me && a.OfflineName == offlineName);
            var oldUrl = row?.Url;
            if (row is null)
            {
                row = new OfflineAvatar { UserId = me, OfflineName = offlineName, Url = url };
                db.OfflineAvatars.Add(row);
            }
            else
            {
                row.Url = url;
                row.UpdatedAt = DateTimeOffset.UtcNow;
            }

            await db.SaveChangesAsync();
            TryDeleteOld(webRoot, oldUrl, url);
            return Results.Ok(new OfflineAvatarDto(offlineName, url));
        });

        app.MapDelete("/api/me/offline-avatars/{name}", async (
            string name,
            HttpContext context,
            AppDbContext db,
            IWebHostEnvironment env) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var row = await db.OfflineAvatars.FirstOrDefaultAsync(a => a.UserId == me && a.OfflineName == name);
            if (row is null)
            {
                return Results.Ok(new { status = "ok" });
            }

            db.OfflineAvatars.Remove(row);
            await db.SaveChangesAsync();
            TryDeleteOld(WebRootOf(env), row.Url, null);
            return Results.Ok(new { status = "ok" });
        });

        // 公开个人主页（所有人可见）
        app.MapGet("/api/users/{username}", async (string username, AppDbContext db) =>
        {
            var name = (username ?? string.Empty).Trim();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Username == name);
            if (user is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            var avatars = await db.OfflineAvatars.Where(a => a.UserId == user.Id).ToListAsync();
            return Results.Ok(new PublicProfileDto(
                user.Id,
                user.Username,
                user.Level,
                user.Experience,
                MChub.Server.Services.AccountState.IsSupportActive(user, DateTimeOffset.UtcNow),
                string.IsNullOrEmpty(user.AvatarUrl) ? null : user.AvatarUrl,
                ExtractSignature(user.SettingsJson),
                user.CreatedAt,
                avatars
                    .OrderBy(a => a.OfflineName, StringComparer.OrdinalIgnoreCase)
                    .Select(a => new OfflineAvatarDto(a.OfflineName, a.Url))
                    .ToList()));
        });
    }

    private static string WebRootOf(IWebHostEnvironment env)
        => string.IsNullOrEmpty(env.WebRootPath) ? Path.Combine(env.ContentRootPath, "wwwroot") : env.WebRootPath;

    private static string ExtractSignature(string? settingsJson)
    {
        if (string.IsNullOrWhiteSpace(settingsJson))
        {
            return string.Empty;
        }

        try
        {
            using var doc = JsonDocument.Parse(settingsJson);
            if (doc.RootElement.TryGetProperty("signature", out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString() ?? string.Empty;
            }
        }
        catch
        {
            // 脏数据忽略
        }

        return string.Empty;
    }

    private static void TryDeleteOld(string webRoot, string? oldUrl, string? keepUrl)
    {
        if (string.IsNullOrEmpty(oldUrl)
            || !oldUrl.StartsWith("/offline-avatars/", StringComparison.Ordinal)
            || string.Equals(oldUrl, keepUrl, StringComparison.Ordinal))
        {
            return;
        }

        try
        {
            var rel = oldUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            var full = Path.GetFullPath(Path.Combine(webRoot, rel));
            var root = Path.GetFullPath(Path.Combine(webRoot, "offline-avatars"));
            if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(full))
            {
                File.Delete(full);
            }
        }
        catch
        {
            // 旧文件清理失败不影响结果
        }
    }
}

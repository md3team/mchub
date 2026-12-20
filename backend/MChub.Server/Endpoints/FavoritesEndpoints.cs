using System.Text.Json;
using MChub.Server.Auth;
using MChub.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace MChub.Server.Endpoints;

/// <summary>
/// 收藏夹账号同步：整份 JSON 的 Last-Write-Wins（GET / PUT /api/me/favorites）。
/// 数据由前端定义（items / folders / updatedAt 等），后端只做大小限制与存取。
/// </summary>
public static class FavoritesEndpoints
{
    private const int MaxJsonLength = 2 * 1024 * 1024;

    public static void MapFavoritesEndpoints(this WebApplication app)
    {
        app.MapGet("/api/me/favorites", async (HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var row = await db.UserFavorites.AsNoTracking().FirstOrDefaultAsync(f => f.UserId == me);
            if (row is null)
            {
                return Results.Ok(new { data = (JsonElement?)null, updatedAt = (DateTimeOffset?)null });
            }

            JsonElement? data = null;
            try
            {
                using var doc = JsonDocument.Parse(row.DataJson);
                data = doc.RootElement.Clone();
            }
            catch
            {
                data = null;
            }

            return Results.Ok(new { data, updatedAt = row.UpdatedAt });
        });

        app.MapPut("/api/me/favorites", async (HttpContext context, AppDbContext db, FavoritesPutRequest request) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            if (request.Data is not { } data || data.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
            {
                return Results.BadRequest(new { error = "收藏数据格式不正确。" });
            }

            var json = data.GetRawText();
            if (json.Length > MaxJsonLength)
            {
                return Results.BadRequest(new { error = "收藏数据过大（上限 2MB）。" });
            }

            var now = DateTimeOffset.UtcNow;
            var row = await db.UserFavorites.FirstOrDefaultAsync(f => f.UserId == me);
            if (row is null)
            {
                db.UserFavorites.Add(new UserFavorite { UserId = me, DataJson = json, UpdatedAt = now });
            }
            else
            {
                row.DataJson = json;
                row.UpdatedAt = now;
            }

            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true, updatedAt = now });
        });
    }

    public sealed record FavoritesPutRequest(JsonElement? Data);
}

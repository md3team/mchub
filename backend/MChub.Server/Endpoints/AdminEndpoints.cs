using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

/// <summary>v7.0：标语公开列表、宗教/民俗标签过滤、管理员标语增删改（仅 3 位管理员）。</summary>
public static class AdminEndpoints
{
    private const int MaxTextElements = 20;
    private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);
    private static readonly string[] Tags = { "", "religion", "folk" };

    public static void MapAdminEndpoints(this WebApplication app)
    {
        // GET /api/terms?includeReligion=true|false —— 启用中的标语；默认隐藏宗教类
        app.MapGet("/api/terms", async (string? includeReligion, AppDbContext db) =>
        {
            var withReligion = IsTrue(includeReligion);
            var terms = await db.Terms.Where(t => t.Active).ToListAsync();
            if (!withReligion)
            {
                terms = terms.Where(t => !string.Equals(t.Tag, "religion", StringComparison.OrdinalIgnoreCase)).ToList();
            }

            return Results.Ok(terms
                .OrderBy(t => t.Category == "festival" ? 0 : 1)
                .ThenBy(t => t.Weight)
                .Select(ToDto)
                .ToList());
        });

        // GET /api/admin/terms —— 全部标语（含停用），仅管理员
        app.MapGet("/api/admin/terms", async (HttpContext context, AppDbContext db) =>
        {
            var gate = await RequireAdminAsync(context, db);
            if (gate is not null)
            {
                return gate;
            }

            var terms = await db.Terms.ToListAsync();
            return Results.Ok(terms
                .OrderBy(t => t.Category == "festival" ? 0 : 1)
                .ThenBy(t => t.FestivalName ?? "")
                .ThenBy(t => t.Weight)
                .Select(ToDto)
                .ToList());
        });

        // POST /api/admin/terms —— 新增标语
        app.MapPost("/api/admin/terms", async (AdminTermRequest request, HttpContext context, AppDbContext db) =>
        {
            var gate = await RequireAdminAsync(context, db);
            if (gate is not null)
            {
                return gate;
            }

            var (text, error) = NormalizeText(request.Text);
            if (error is not null)
            {
                return Results.BadRequest(new { message = error });
            }

            var category = string.Equals(request.Category, "festival", StringComparison.OrdinalIgnoreCase) ? "festival" : "daily";
            var tag = NormalizeTag(request.Tag);
            var term = new Term
            {
                Text = text!,
                Category = category,
                FestivalName = category == "festival" ? Clean(request.FestivalName, 32) : null,
                Tag = tag,
                Weight = Math.Clamp(request.Weight ?? 1, 1, 100),
                Active = request.Active ?? true,
                Official = true,
                CreatedAt = DateTimeOffset.UtcNow,
            };
            db.Terms.Add(term);
            await db.SaveChangesAsync();
            return Results.Created($"/api/admin/terms/{term.Id}", ToDto(term));
        });

        // PUT /api/admin/terms/{id} —— 修改标语（文本/分类/节日名/标签/权重/启用）
        app.MapPut("/api/admin/terms/{id:guid}", async (Guid id, AdminTermRequest request, HttpContext context, AppDbContext db) =>
        {
            var gate = await RequireAdminAsync(context, db);
            if (gate is not null)
            {
                return gate;
            }

            var term = await db.Terms.FirstOrDefaultAsync(t => t.Id == id);
            if (term is null)
            {
                return Results.NotFound(new { message = "标语不存在。" });
            }

            if (request.Text is not null)
            {
                var (text, error) = NormalizeText(request.Text);
                if (error is not null)
                {
                    return Results.BadRequest(new { message = error });
                }

                term.Text = text!;
            }

            if (request.Category is not null)
            {
                term.Category = string.Equals(request.Category, "festival", StringComparison.OrdinalIgnoreCase) ? "festival" : "daily";
                if (term.Category != "festival")
                {
                    term.FestivalName = null;
                }
            }

            if (request.FestivalName is not null)
            {
                term.FestivalName = term.Category == "festival" ? Clean(request.FestivalName, 32) : null;
            }

            if (request.Tag is not null)
            {
                term.Tag = NormalizeTag(request.Tag);
            }

            if (request.Weight is not null)
            {
                term.Weight = Math.Clamp(request.Weight.Value, 1, 100);
            }

            if (request.Active is not null)
            {
                term.Active = request.Active.Value;
            }

            await db.SaveChangesAsync();
            return Results.Ok(ToDto(term));
        });

        // DELETE /api/admin/terms/{id} —— 删除标语
        app.MapDelete("/api/admin/terms/{id:guid}", async (Guid id, HttpContext context, AppDbContext db) =>
        {
            var gate = await RequireAdminAsync(context, db);
            if (gate is not null)
            {
                return gate;
            }

            var term = await db.Terms.FirstOrDefaultAsync(t => t.Id == id);
            if (term is null)
            {
                return Results.NotFound(new { message = "标语不存在。" });
            }

            db.Terms.Remove(term);
            await db.SaveChangesAsync();
            return Results.Ok(new { status = "ok" });
        });
    }

    private static TermDto ToDto(Term t)
        => new(t.Id, t.Text, t.Category, t.Category == "festival" ? t.FestivalName : null, t.Tag, t.Weight, t.Active);

    private static bool IsTrue(string? value)
        => value is not null && (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1");

    private static string NormalizeTag(string? tag)
    {
        var value = (tag ?? string.Empty).Trim().ToLowerInvariant();
        return Tags.Contains(value, StringComparer.Ordinal) ? value : string.Empty;
    }

    private static string? Clean(string? value, int max)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return null;
        }

        return text.Length <= max ? text : text[..max];
    }

    private static (string? Text, string? Error) NormalizeText(string? raw)
    {
        var input = raw ?? string.Empty;
        if (input.Length > 2000)
        {
            return (null, "标语长度需在 1~20 字之间（纯空白无效）。");
        }

        var text = WhitespaceRegex.Replace(input, " ").Trim();
        var count = new StringInfo(text).LengthInTextElements;
        if (count < 1 || count > MaxTextElements)
        {
            return (null, "标语长度需在 1~20 字之间（纯空白无效）。");
        }

        return (text, null);
    }

    private static async Task<IResult?> RequireAdminAsync(HttpContext context, AppDbContext db)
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

        if (!AdminConfig.IsAdmin(user))
        {
            return Results.Json(new { message = "仅管理员可访问该功能。" }, statusCode: StatusCodes.Status403Forbidden);
        }

        return null;
    }
}

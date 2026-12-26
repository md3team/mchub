using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using MChub.Server.Auth;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        // Support 配置：兑换码 + 自动标记用户名（写死默认值，配置里没写也能跑）
        var support = SupportConfig.Read(app.Configuration);

        app.MapPost("/api/auth/register", async (
            RegisterRequest request,
            AppDbContext db,
            PasswordHasher hasher,
            JwtService jwt,
            HttpContext context) =>
        {
            var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
            var username = (request.Username ?? string.Empty).Trim();
            var error = Validate(email, username, request.Password);
            if (error is not null)
            {
                return Results.BadRequest(new { error });
            }

            if (await db.Users.AnyAsync(u => u.Email == email))
            {
                return Results.Conflict(new { error = "该邮箱已注册。" });
            }

            if (await db.Users.AnyAsync(u => u.Username == username))
            {
                return Results.Conflict(new { error = "该用户名已被占用。" });
            }

            var (hash, salt) = hasher.Hash(request.Password);
            var user = new User
            {
                Email = email,
                Username = username,
                PasswordHash = hash,
                PasswordSalt = salt,
                // 注册时记录来源 IP（隐藏分按 IP 注册账号数扣减上限用）与 Support 自动标记
                RegisterIp = context.GetClientIp(),
                IsSupport = SupportConfig.IsSupportUsername(username, support.Usernames),
            };
            db.Users.Add(user);
            await db.SaveChangesAsync();

            return Results.Created("/api/me", await IssueAsync(user, db, jwt));
        });

        app.MapPost("/api/auth/login", async (
            LoginRequest request,
            AppDbContext db,
            PasswordHasher hasher,
            JwtService jwt) =>
        {
            var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
            if (user is null || !hasher.Verify(request.Password ?? string.Empty, user.PasswordHash, user.PasswordSalt))
            {
                return Results.Unauthorized();
            }

            var now = DateTimeOffset.UtcNow;
            if (AccountState.IsDeleted(user))
            {
                return Results.Json(new { error = "该账号已注销，无法登录。" }, statusCode: 403);
            }

            if (AccountState.IsBannedActive(user, now))
            {
                var remaining = AccountState.FormatRemaining(user.BannedUntil, now);
                var reason = string.IsNullOrWhiteSpace(user.BanReason) ? "违反社区规范" : user.BanReason;
                return Results.Json(
                    new { error = $"该账号已被封禁：{reason}（剩余 {remaining}），封禁期间无法登录。" },
                    statusCode: 403);
            }

            SupportLifecycle.Normalize(user, now);
            user.LastSeenAt = now;
            DailyExp.Grant(db, user);
            await db.SaveChangesAsync();
            return Results.Ok(await IssueAsync(user, db, jwt));
        });

        app.MapPost("/api/auth/refresh", async (RefreshRequest request, AppDbContext db, JwtService jwt) =>
        {
            var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.Token == request.RefreshToken);
            if (token is null || token.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                return Results.Unauthorized();
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == token.UserId);
            if (user is null || AccountState.IsDeleted(user) || AccountState.IsBannedActive(user, DateTimeOffset.UtcNow))
            {
                return Results.Unauthorized();
            }

            db.RefreshTokens.Remove(token);
            SupportLifecycle.Normalize(user, DateTimeOffset.UtcNow);
            DailyExp.Grant(db, user);
            return Results.Ok(await IssueAsync(user, db, jwt));
        });

        app.MapGet("/api/me", async (HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } userId)
            {
                return Results.Unauthorized();
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user is null || AccountState.IsDeleted(user) || AccountState.IsBannedActive(user, DateTimeOffset.UtcNow))
            {
                return Results.Unauthorized();
            }

            var changed = SupportLifecycle.Normalize(user, DateTimeOffset.UtcNow);
            if (DailyExp.Grant(db, user))
            {
                changed = true;
            }

            if (changed)
            {
                await db.SaveChangesAsync();
            }

            return Results.Ok(UserDto.From(user));
        });
    }

    private static async Task<AuthResponse> IssueAsync(User user, AppDbContext db, JwtService jwt)
    {
        var refresh = new RefreshToken
        {
            UserId = user.Id,
            Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
        };
        db.RefreshTokens.Add(refresh);
        await db.SaveChangesAsync();

        return new AuthResponse(jwt.CreateAccessToken(user), refresh.Token, UserDto.From(user));
    }

    private static string? Validate(string email, string username, string password)
    {
        if (!email.Contains('@') || email.Length < 5)
        {
            return "邮箱格式不正确。";
        }

        if (username.Length is < 2 or > 16 || !username.All(c => char.IsLetterOrDigit(c) || c == '_'))
        {
            return "用户名需为 2-16 位字母、数字或下划线。";
        }

        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
        {
            return "密码至少 8 位。";
        }

        return null;
    }

    public static Guid? GetUserId(this HttpContext context)
        => context.Items["uid"] is Guid id ? id : null;
}

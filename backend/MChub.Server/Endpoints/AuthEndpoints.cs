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

            // v9.2：邀请制注册——只有持有效邀请码的用户才能注册，邀请码使用一次即失效
            var inviteCode = (request.InviteCode ?? string.Empty).Trim().ToUpperInvariant();
            if (inviteCode.Length == 0)
            {
                return Results.BadRequest(new { error = "注册需要邀请码，请填写管理员提供的邀请码。" });
            }

            if (inviteCode.Length > 64)
            {
                return Results.BadRequest(new { error = "邀请码无效，请检查后重试。" });
            }

            var now = DateTimeOffset.UtcNow;
            var invite = await db.InviteCodes.AsNoTracking().FirstOrDefaultAsync(c => c.Code == inviteCode);
            if (invite is null)
            {
                return Results.BadRequest(new { error = "邀请码无效，请检查后重试。" });
            }

            if (invite.RevokedAt is not null)
            {
                return Results.BadRequest(new { error = "该邀请码已作废。" });
            }

            if (invite.UsedAt is not null)
            {
                return Results.BadRequest(new { error = "该邀请码已被使用。" });
            }

            if (invite.ExpiresAt is { } inviteExp && inviteExp <= now)
            {
                return Results.BadRequest(new { error = "该邀请码已过期。" });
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
            var nextUid = (await db.Users.MaxAsync(u => (int?)u.Uid) ?? 0) + 1;
            var ip = context.GetClientIp();
            var user = new User
            {
                Email = email,
                Username = username,
                // v8.0：注册分配递增 UID；昵称默认=系统用户名（可在个人主页修改）
                Uid = nextUid,
                Nickname = username,
                NicknameChangedAt = null,
                PasswordHash = hash,
                PasswordSalt = salt,
                // 注册时记录来源 IP（隐藏分按 IP 注册账号数扣减上限用）与 Support 自动标记
                RegisterIp = ip,
                LastIp = ip,
                IsSupport = SupportConfig.IsSupportUsername(username, support.Usernames),
            };

            // 原子占用邀请码（一次性）+ 创建账号放在同一事务里；失败回滚，邀请码不失效
            await using var inviteTx = await db.Database.BeginTransactionAsync();
            var claimed = await db.InviteCodes
                .Where(c => c.Id == invite.Id && c.UsedAt == null && c.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAt, now));
            if (claimed == 0)
            {
                await inviteTx.RollbackAsync();
                return Results.BadRequest(new { error = "该邀请码已被使用或已失效。" });
            }

            var claimedRow = await db.InviteCodes.AsNoTracking().FirstAsync(c => c.Id == invite.Id);
            if (claimedRow.ExpiresAt is { } claimedExp && claimedExp <= now)
            {
                await inviteTx.RollbackAsync();
                return Results.BadRequest(new { error = "该邀请码已过期。" });
            }

            db.Users.Add(user);
            await db.SaveChangesAsync();
            await db.InviteCodes.Where(c => c.Id == invite.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedByUserId, user.Id));

            // v8.0：新用户默认加入交友广场大群（默认免打扰）
            await JoinPlazaAsync(db, user, now);

            await inviteTx.CommitAsync();

            return Results.Created("/api/me", await IssueAsync(user, db, jwt));
        });

        app.MapPost("/api/auth/login", async (
            LoginRequest request,
            AppDbContext db,
            PasswordHasher hasher,
            JwtService jwt,
            HttpContext context) =>
        {
            var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
            if (user is null || !hasher.Verify(request.Password ?? string.Empty, user.PasswordHash, user.PasswordSalt))
            {
                // 说明：登录失败必须带明确错误体——空 401 会被客户端归类为「登录状态已失效」，误导用户（issue #8）。
                return Results.Json(new { error = "邮箱或密码不正确。请检查邮箱拼写与密码（管理员邮箱为 用户名@mchub.local）。" }, statusCode: StatusCodes.Status401Unauthorized);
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
            user.LastIp = context.GetClientIp();
            await GrowthService.ActiveAsync(db, user, now);
            await db.SaveChangesAsync();

            // v8.0：登录时也做境外 IP 三振判定（Bearer 中间件此时还没看到令牌）
            await Compliance.HandleOverseasAsync(db, user, user.LastIp ?? "", now);
            if (AccountState.IsBannedActive(user, now))
            {
                var reason = string.IsNullOrWhiteSpace(user.BanReason) ? "违反社区规范" : user.BanReason;
                return Results.Json(
                    new { error = $"该账号已被封禁：{reason}（剩余 {AccountState.FormatRemaining(user.BannedUntil, now)}），封禁期间无法登录。" },
                    statusCode: 403);
            }

            await GrowthService.EvaluateAsync(db, user, now);
            await db.SaveChangesAsync();
            return Results.Ok(await IssueAsync(user, db, jwt));
        });

        app.MapPost("/api/auth/refresh", async (RefreshRequest request, AppDbContext db, JwtService jwt) =>
        {
            var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.Token == request.RefreshToken);
            if (token is null || token.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                return Results.Json(new { error = "登录已过期，请重新登录。" }, statusCode: StatusCodes.Status401Unauthorized);
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == token.UserId);
            if (user is null || AccountState.IsDeleted(user) || AccountState.IsBannedActive(user, DateTimeOffset.UtcNow))
            {
                return Results.Json(new { error = "登录状态已失效，请重新登录。" }, statusCode: StatusCodes.Status401Unauthorized);
            }

            db.RefreshTokens.Remove(token);
            var nowRefresh = DateTimeOffset.UtcNow;
            SupportLifecycle.Normalize(user, nowRefresh);
            await GrowthService.ActiveAsync(db, user, nowRefresh);
            await GrowthService.EvaluateAsync(db, user, nowRefresh);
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

            var nowMe = DateTimeOffset.UtcNow;
            var changed = SupportLifecycle.Normalize(user, nowMe);
            await GrowthService.ActiveAsync(db, user, nowMe);
            await GrowthService.EvaluateAsync(db, user, nowMe);
            changed = true;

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

    /// <summary>v8.0：把用户加入交友广场大群（默认免打扰），幂等。</summary>
    internal static async Task JoinPlazaAsync(AppDbContext db, User user, DateTimeOffset now)
    {
        if (user.IsSystem)
        {
            return;
        }

        var plaza = await db.ChatGroups.FirstOrDefaultAsync(g => g.IsPlaza);
        if (plaza is null)
        {
            return;
        }

        if (!await db.GroupMembers.AnyAsync(m => m.GroupId == plaza.Id && m.UserId == user.Id))
        {
            db.GroupMembers.Add(new GroupMember
            {
                GroupId = plaza.Id,
                UserId = user.Id,
                Role = "member",
                DoNotDisturb = true,
                JoinedAt = now,
                LastReadAt = now,
            });
            await db.SaveChangesAsync();
        }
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

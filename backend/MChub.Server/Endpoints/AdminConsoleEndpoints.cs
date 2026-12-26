using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MChub.Server.Auth;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

/// <summary>
/// v7.2 管理员管理站：登录、用户管理、举报处理、标语投稿审核、联机房间、操作日志。
/// 所有 /api/admin/* 端点都要求管理员身份（AdminGuard）。
/// </summary>
public static class AdminConsoleEndpoints
{
    private const int MaxTextElements = 20;
    private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);
    private static readonly string[] Tags = { "", "religion", "folk" };
    private static readonly string[] ReportCategories = { "spam", "abuse", "cheat", "inappropriate", "impersonation", "other" };

    public static void MapAdminConsoleEndpoints(this WebApplication app)
    {
        MapAuth(app);
        MapUsers(app);
        MapReports(app);
        MapSubmissions(app);
        MapRooms(app);
        MapAudit(app);
    }

    // ---------------------------------------------------------------- 认证

    private static void MapAuth(WebApplication app)
    {
        // POST /api/admin/login —— 管理站登录（仅管理员账号；同 IP 连续 10 次失败锁 15 分钟）
        app.MapPost("/api/admin/login", async (
            AdminLoginRequest request,
            HttpContext context,
            AppDbContext db,
            PasswordHasher hasher,
            JwtService jwt) =>
        {
            var ip = context.GetClientIp();
            if (AdminLoginLimiter.IsLocked(ip, out var retry))
            {
                return Results.Json(
                    new { message = $"登录失败次数过多，请 {Math.Max(1, (retry + 59) / 60)} 分钟后再试。", retryAfterSeconds = retry },
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

            var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
            var ok = user is not null && hasher.Verify(request.Password ?? string.Empty, user.PasswordHash, user.PasswordSalt);
            if (!ok)
            {
                AdminLoginLimiter.RecordFailure(ip);
                return Results.Json(new { error = "邮箱或密码不正确。" }, statusCode: StatusCodes.Status401Unauthorized);
            }

            var now = DateTimeOffset.UtcNow;
            if (AccountState.IsDeleted(user!))
            {
                AdminLoginLimiter.RecordFailure(ip);
                return Results.Json(new { error = "该账号已注销，无法登录。" }, statusCode: StatusCodes.Status403Forbidden);
            }

            if (AccountState.IsBannedActive(user!, now))
            {
                AdminLoginLimiter.RecordFailure(ip);
                var remaining = AccountState.FormatRemaining(user!.BannedUntil, now);
                return Results.Json(new { error = $"该账号已被封禁（剩余 {remaining}）。" }, statusCode: StatusCodes.Status403Forbidden);
            }

            if (!AdminConfig.IsAdmin(user))
            {
                AdminLoginLimiter.RecordFailure(ip);
                return Results.Json(new { error = "该账号没有管理员权限。" }, statusCode: StatusCodes.Status403Forbidden);
            }

            AdminLoginLimiter.RecordSuccess(ip);
            SupportLifecycle.Normalize(user, now);
            user!.LastSeenAt = now;
            await db.SaveChangesAsync();

            var refresh = new RefreshToken
            {
                UserId = user.Id,
                Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),
                ExpiresAt = now.AddDays(30),
            };
            db.RefreshTokens.Add(refresh);
            await db.SaveChangesAsync();
            return Results.Ok(new AuthResponse(jwt.CreateAccessToken(user), refresh.Token, UserDto.From(user)));
        });

        // GET /api/admin/me
        app.MapGet("/api/admin/me", async (HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            return Results.Ok(new { id = admin!.Id, email = admin.Email, username = admin.Username, isAdmin = true });
        });
    }

    // ---------------------------------------------------------------- 用户管理

    private static void MapUsers(WebApplication app)
    {
        // GET /api/admin/users?q=&filter=&page=&pageSize=
        app.MapGet("/api/admin/users", async (
            string? q,
            string? filter,
            int? page,
            int? pageSize,
            HttpContext context,
            AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var now = DateTimeOffset.UtcNow;
            var all = await db.Users.AsNoTracking().ToListAsync();
            var friendCounts = await db.FriendSettings.AsNoTracking()
                .GroupBy(f => f.UserId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count);
            var reportCounts = await db.Reports.AsNoTracking()
                .Where(r => r.TargetUserId != null)
                .GroupBy(r => r.TargetUserId!.Value)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count);

            IEnumerable<User> query = all;
            var keyword = (q ?? string.Empty).Trim();
            if (keyword.Length > 0)
            {
                query = query.Where(u => u.Username.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                                         || u.Email.Contains(keyword, StringComparison.OrdinalIgnoreCase));
            }

            var mode = (filter ?? "all").Trim().ToLowerInvariant();
            query = mode switch
            {
                "support" => query.Where(u => AccountState.IsSupportActive(u, now)),
                "banned" => query.Where(u => AccountState.IsBannedActive(u, now)),
                "muted" => query.Where(u => AccountState.IsMutedActive(u, now)),
                "deleted" => query.Where(u => AccountState.IsDeleted(u)),
                "admin" => query.Where(u => AdminConfig.IsAdmin(u)),
                "normal" => query.Where(u => !AdminConfig.IsAdmin(u) && !AccountState.IsDeleted(u)),
                _ => query,
            };

            var ordered = query.OrderByDescending(u => u.CreatedAt).ToList();
            var total = ordered.Count;
            var ps = Math.Clamp(pageSize ?? 20, 1, 100);
            var pg = Math.Max(1, page ?? 1);
            var items = ordered.Skip((pg - 1) * ps).Take(ps)
                .Select(u => ToUserDto(u, friendCounts.GetValueOrDefault(u.Id), reportCounts.GetValueOrDefault(u.Id), now))
                .ToList();
            return Results.Ok(new AdminUserListResponse(total, pg, ps, items));
        });

        // GET /api/admin/users/{id} —— 详情（含好友列表、操作日志、隐藏分调整记录）
        app.MapGet("/api/admin/users/{id:guid}", async (Guid id, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var now = DateTimeOffset.UtcNow;
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
            if (user is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            var friendCount = await db.FriendSettings.CountAsync(f => f.UserId == id);
            var reportCount = await db.Reports.CountAsync(r => r.TargetUserId == id);
            var dto = ToUserDto(user, friendCount, reportCount, now);

            var friendRows = await db.FriendSettings.AsNoTracking().Where(f => f.UserId == id).ToListAsync();
            var friendIds = friendRows.Select(f => f.FriendUserId).ToList();
            var friendUsers = await db.Users.AsNoTracking().Where(u => friendIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id);
            var friends = friendRows
                .Where(f => friendUsers.ContainsKey(f.FriendUserId))
                .Select(f =>
                {
                    var fu = friendUsers[f.FriendUserId];
                    return new AdminFriendDto(fu.Id, fu.Username, fu.Level, fu.LastSeenAt > now.AddMinutes(-5), f.Remark ?? string.Empty, f.Tag);
                })
                .ToList();

            // SQLite 不支持对 DateTimeOffset 做 ORDER BY：取回内存后再排序。
            var audit = (await db.AdminAuditLogs.AsNoTracking()
                    .Where(a => a.TargetId == id.ToString())
                    .ToListAsync())
                .OrderByDescending(a => a.CreatedAt)
                .Take(30)
                .Select(a => new AdminAuditDto(a.Id, a.AdminName, a.Action, a.TargetType, a.TargetId, a.TargetName, a.Reason, a.Detail, a.CreatedAt))
                .ToList();

            var adjustments = (await db.HiddenScoreAdjustments.AsNoTracking()
                    .Where(a => a.UserId == id)
                    .ToListAsync())
                .OrderByDescending(a => a.CreatedAt)
                .Select(a => new AdminScoreAdjustmentDto(a.Id, a.AdminName, a.Mode, a.OldScore, a.NewScore, a.Delta, a.Reason, a.CreatedAt))
                .ToList();

            return Results.Ok(new AdminUserDetailResponse(dto, friends, audit, adjustments));
        });

        // POST /api/admin/users/{id}/ban
        app.MapPost("/api/admin/users/{id:guid}/ban", async (Guid id, AdminDurationActionRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var reason = CleanReason(request.Reason);
            if (reason is null)
            {
                return Results.BadRequest(new { message = "请填写封禁原因。" });
            }

            var target = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (target is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            if (AdminGuard.IsProtectedAdmin(target))
            {
                return Results.BadRequest(new { message = "管理员账号受保护，不能封禁。" });
            }

            if (request.DurationDays is { } d && (d < 1 || d > 3650))
            {
                return Results.BadRequest(new { message = "封禁时长需在 1~3650 天之间（不填为永久）。" });
            }

            var now = DateTimeOffset.UtcNow;
            await ApplyBanAsync(db, target, request.DurationDays, reason, now);
            AdminAudit.Add(db, admin!, "user.ban", "user", target.Id.ToString(), target.Username, reason,
                request.DurationDays is null ? "永久封禁" : $"封禁 {request.DurationDays} 天");
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true, user = ToUserDto(target, 0, 0, now) });
        });

        // POST /api/admin/users/{id}/unban
        app.MapPost("/api/admin/users/{id:guid}/unban", async (Guid id, AdminActionReasonRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var reason = CleanReason(request.Reason);
            if (reason is null)
            {
                return Results.BadRequest(new { message = "请填写原因。" });
            }

            var target = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (target is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            if (AdminGuard.IsProtectedAdmin(target))
            {
                return Results.BadRequest(new { message = "管理员账号受保护，不能执行该操作。" });
            }

            var now = DateTimeOffset.UtcNow;
            target.IsBanned = false;
            target.BannedUntil = null;
            target.BanReason = null;
            AdminAudit.Add(db, admin!, "user.unban", "user", target.Id.ToString(), target.Username, reason);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true, user = ToUserDto(target, 0, 0, now) });
        });

        // POST /api/admin/users/{id}/mute
        app.MapPost("/api/admin/users/{id:guid}/mute", async (Guid id, AdminDurationActionRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var reason = CleanReason(request.Reason);
            if (reason is null)
            {
                return Results.BadRequest(new { message = "请填写禁言原因。" });
            }

            var target = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (target is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            if (AdminGuard.IsProtectedAdmin(target))
            {
                return Results.BadRequest(new { message = "管理员账号受保护，不能禁言。" });
            }

            if (request.DurationDays is { } d && (d < 1 || d > 3650))
            {
                return Results.BadRequest(new { message = "禁言时长需在 1~3650 天之间（不填为永久）。" });
            }

            var now = DateTimeOffset.UtcNow;
            await ApplyMuteAsync(db, target, request.DurationDays, reason, now);
            AdminAudit.Add(db, admin!, "user.mute", "user", target.Id.ToString(), target.Username, reason,
                request.DurationDays is null ? "永久禁言" : $"禁言 {request.DurationDays} 天");
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true, user = ToUserDto(target, 0, 0, now) });
        });

        // POST /api/admin/users/{id}/unmute
        app.MapPost("/api/admin/users/{id:guid}/unmute", async (Guid id, AdminActionReasonRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var reason = CleanReason(request.Reason);
            if (reason is null)
            {
                return Results.BadRequest(new { message = "请填写原因。" });
            }

            var target = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (target is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            if (AdminGuard.IsProtectedAdmin(target))
            {
                return Results.BadRequest(new { message = "管理员账号受保护，不能执行该操作。" });
            }

            target.IsMuted = false;
            target.MutedUntil = null;
            target.MuteReason = null;
            AdminAudit.Add(db, admin!, "user.unmute", "user", target.Id.ToString(), target.Username, reason);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });

        // POST /api/admin/users/{id}/reset-password —— 生成随机 12 位新密码（仅返回一次），并使旧会话全部失效
        app.MapPost("/api/admin/users/{id:guid}/reset-password", async (Guid id, AdminActionReasonRequest request, HttpContext context, AppDbContext db, PasswordHasher hasher) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var reason = CleanReason(request.Reason);
            if (reason is null)
            {
                return Results.BadRequest(new { message = "请填写原因。" });
            }

            var target = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (target is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            if (AdminGuard.IsProtectedAdmin(target))
            {
                return Results.BadRequest(new { message = "管理员账号受保护，不能重置密码。" });
            }

            var password = GeneratePassword(12);
            var (hash, salt) = hasher.Hash(password);
            target.PasswordHash = hash;
            target.PasswordSalt = salt;
            target.TokenVersion++;
            var tokens = await db.RefreshTokens.Where(t => t.UserId == target.Id).ToListAsync();
            db.RefreshTokens.RemoveRange(tokens);
            AdminAudit.Add(db, admin!, "user.reset-password", "user", target.Id.ToString(), target.Username, reason);
            await db.SaveChangesAsync();
            return Results.Ok(new AdminResetPasswordResponse(password));
        });

        // POST /api/admin/users/{id}/support —— 手动开通 / 取消 Support（可用时限）
        app.MapPost("/api/admin/users/{id:guid}/support", async (Guid id, AdminSupportRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var reason = CleanReason(request.Reason);
            if (reason is null)
            {
                return Results.BadRequest(new { message = "请填写原因。" });
            }

            var target = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (target is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            if (AdminGuard.IsProtectedAdmin(target))
            {
                return Results.BadRequest(new { message = "管理员账号受保护，不能修改 Support。" });
            }

            var now = DateTimeOffset.UtcNow;
            var enabled = request.Enabled ?? true;
            if (enabled)
            {
                if (request.Days is { } days && (days < 1 || days > 3650))
                {
                    return Results.BadRequest(new { message = "Support 时长需在 1~3650 天之间（不填为永久）。" });
                }

                target.SupportExpiresAt = SupportLifecycle.ComputeExpiry(target, request.Days, now);
                target.IsSupport = true;
            }
            else
            {
                target.IsSupport = false;
                target.SupportExpiresAt = null;
            }

            AdminAudit.Add(db, admin!, "user.support", "user", target.Id.ToString(), target.Username, reason,
                enabled ? (request.Days is null ? "开通永久 Support" : $"开通 {request.Days} 天 Support") : "取消 Support");
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true, user = ToUserDto(target, 0, 0, now) });
        });

        // POST /api/admin/users/{id}/level —— 修改等级 / 经验值
        app.MapPost("/api/admin/users/{id:guid}/level", async (Guid id, AdminLevelRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var reason = CleanReason(request.Reason);
            if (reason is null)
            {
                return Results.BadRequest(new { message = "请填写原因。" });
            }

            var target = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (target is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            if (AdminGuard.IsProtectedAdmin(target))
            {
                return Results.BadRequest(new { message = "管理员账号受保护，不能修改等级。" });
            }

            if (request.Level is null && request.Experience is null)
            {
                return Results.BadRequest(new { message = "请填写要修改的等级或经验值。" });
            }

            if (request.Level is { } lv && (lv < 1 || lv > 9999))
            {
                return Results.BadRequest(new { message = "等级需在 1~9999 之间。" });
            }

            if (request.Experience is { } exp && (exp < 0 || exp > 1_000_000_000))
            {
                return Results.BadRequest(new { message = "经验值需在 0~1000000000 之间。" });
            }

            var now = DateTimeOffset.UtcNow;
            var detail = $"Level {target.Level}→{request.Level ?? target.Level}，Experience {target.Experience}→{request.Experience ?? target.Experience}";
            if (request.Level is { } newLevel)
            {
                target.Level = newLevel;
            }

            if (request.Experience is { } newExp)
            {
                target.Experience = newExp;
            }

            AdminAudit.Add(db, admin!, "user.level", "user", target.Id.ToString(), target.Username, reason, detail);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true, user = ToUserDto(target, 0, 0, now) });
        });

        // POST /api/admin/users/{id}/delete —— 软删除（注销）
        app.MapPost("/api/admin/users/{id:guid}/delete", async (Guid id, AdminActionReasonRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var reason = CleanReason(request.Reason);
            if (reason is null)
            {
                return Results.BadRequest(new { message = "请填写原因。" });
            }

            var target = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (target is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            if (AdminGuard.IsProtectedAdmin(target))
            {
                return Results.BadRequest(new { message = "管理员账号受保护，不能删除。" });
            }

            if (target.DeletedAt is not null)
            {
                return Results.BadRequest(new { message = "该账号已经注销。" });
            }

            target.DeletedAt = DateTimeOffset.UtcNow;
            target.TokenVersion++;
            var tokens = await db.RefreshTokens.Where(t => t.UserId == target.Id).ToListAsync();
            db.RefreshTokens.RemoveRange(tokens);
            AdminAudit.Add(db, admin!, "user.delete", "user", target.Id.ToString(), target.Username, reason);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });

        // POST /api/admin/users/{id}/restore —— 恢复已注销账号（附带能力）
        app.MapPost("/api/admin/users/{id:guid}/restore", async (Guid id, AdminActionReasonRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var reason = CleanReason(request.Reason);
            if (reason is null)
            {
                return Results.BadRequest(new { message = "请填写原因。" });
            }

            var target = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (target is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            if (target.DeletedAt is null)
            {
                return Results.BadRequest(new { message = "该账号未注销。" });
            }

            target.DeletedAt = null;
            AdminAudit.Add(db, admin!, "user.restore", "user", target.Id.ToString(), target.Username, reason);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });
    }

    // ---------------------------------------------------------------- 举报处理

    private static void MapReports(WebApplication app)
    {
        // GET /api/admin/reports?status=all|open|handled|rejected&page=&pageSize=
        app.MapGet("/api/admin/reports", async (string? status, int? page, int? pageSize, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var names = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Username);
            IEnumerable<Report> rows = (await db.Reports.AsNoTracking().ToListAsync()).OrderByDescending(r => r.CreatedAt).ToList();
            var st = (status ?? "all").Trim().ToLowerInvariant();
            if (st is "open" or "handled" or "rejected")
            {
                rows = rows.Where(r => string.Equals(r.Status, st, StringComparison.OrdinalIgnoreCase));
            }

            var list = rows.ToList();
            var total = list.Count;
            var ps = Math.Clamp(pageSize ?? 20, 1, 100);
            var pg = Math.Max(1, page ?? 1);
            var items = list.Skip((pg - 1) * ps).Take(ps).Select(r => ToReportDto(r, names)).ToList();
            return Results.Ok(new AdminReportListResponse(total, pg, ps, items));
        });

        // POST /api/admin/reports/{id}/handle —— 标记已处理/已驳回，可同时封禁/禁言被举报人，并通知举报人
        app.MapPost("/api/admin/reports/{id:guid}/handle", async (Guid id, AdminReportHandleRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var action = (request.Action ?? string.Empty).Trim().ToLowerInvariant();
            if (action is not ("handled" or "rejected"))
            {
                return Results.BadRequest(new { message = "处理动作只能是 handled 或 rejected。" });
            }

            var note = (request.Note ?? string.Empty).Trim();
            if (note.Length == 0)
            {
                return Results.BadRequest(new { message = "请填写处理备注。" });
            }

            if (note.Length > 500)
            {
                note = note[..500];
            }

            var report = await db.Reports.FirstOrDefaultAsync(r => r.Id == id);
            if (report is null)
            {
                return Results.NotFound(new { message = "举报不存在。" });
            }

            if (!string.Equals(report.Status, "open", StringComparison.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new { message = "该举报已经处理过了。" });
            }

            var now = DateTimeOffset.UtcNow;
            var extra = new List<string>();
            User? target = null;
            if (report.TargetUserId is { } tid)
            {
                target = await db.Users.FirstOrDefaultAsync(u => u.Id == tid);
                if (target is not null && AdminGuard.IsProtectedAdmin(target))
                {
                    return Results.BadRequest(new { message = "被举报人是管理员账号，不能封禁或禁言。" });
                }
            }

            if (action == "handled" && target is not null)
            {
                if (request.BanDays is { } bd)
                {
                    if (bd < 1 || bd > 3650)
                    {
                        return Results.BadRequest(new { message = "封禁时长需在 1~3650 天之间。" });
                    }

                    await ApplyBanAsync(db, target, bd, string.IsNullOrWhiteSpace(request.BanReason) ? $"举报处理：{note}" : CleanReason(request.BanReason)!, now);
                    extra.Add($"封禁 {bd} 天");
                }

                if (request.MuteDays is { } md)
                {
                    if (md < 1 || md > 3650)
                    {
                        return Results.BadRequest(new { message = "禁言时长需在 1~3650 天之间。" });
                    }

                    await ApplyMuteAsync(db, target, md, string.IsNullOrWhiteSpace(request.MuteReason) ? $"举报处理：{note}" : CleanReason(request.MuteReason)!, now);
                    extra.Add($"禁言 {md} 天");
                }
            }

            report.Status = action;
            report.HandleNote = note;
            report.HandledByAdminId = admin!.Id;
            report.HandledAt = now;

            var handledResult = action == "handled";
            var body = handledResult
                ? $"你提交的举报已处理：{note}" + (extra.Count > 0 ? $"（已对被举报人：{string.Join("、", extra)}）" : string.Empty)
                : $"你提交的举报已被驳回：{note}";
            db.AppNotifications.Add(new AppNotification
            {
                UserId = report.ReporterId,
                Type = "report",
                Title = handledResult ? "举报处理结果：已处理" : "举报处理结果：已驳回",
                Body = body,
                RelatedId = report.Id.ToString(),
                CreatedAt = now,
            });

            AdminAudit.Add(db, admin, handledResult ? "report.handled" : "report.rejected", "report", report.Id.ToString(),
                target is null ? "举报 #" + ShortId(report.Id) : $"举报 #{ShortId(report.Id)} → {target.Username}", note,
                extra.Count > 0 ? string.Join("；", extra) : null);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true, report = ToReportDto(report, await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Username)) });
        });
    }

    // ---------------------------------------------------------------- 标语投稿审核

    private static void MapSubmissions(WebApplication app)
    {
        // GET /api/admin/term-submissions?status=pending|approved|rejected|all&page=&pageSize=
        app.MapGet("/api/admin/term-submissions", async (string? status, int? page, int? pageSize, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var names = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Username);
            IEnumerable<TermSubmission> rows = (await db.TermSubmissions.ToListAsync()).OrderByDescending(s => s.CreatedAt).ToList();
            var st = (status ?? "all").Trim().ToLowerInvariant();
            if (st is "pending" or "approved" or "rejected")
            {
                rows = rows.Where(s => string.Equals(s.Status, st, StringComparison.OrdinalIgnoreCase));
            }

            var list = rows.ToList();
            var total = list.Count;
            var ps = Math.Clamp(pageSize ?? 20, 1, 100);
            var pg = Math.Max(1, page ?? 1);
            var items = list.Skip((pg - 1) * ps).Take(ps)
                .Select(s => new AdminTermSubmissionDto(s.Id, s.UserId, names.GetValueOrDefault(s.UserId, "（未知用户）"), s.Text, s.Status, s.Category, s.CreatedAt, s.ReviewedAt, s.ReviewNote))
                .ToList();
            return Results.Ok(new AdminTermSubmissionListResponse(total, pg, ps, items));
        });

        // POST /api/admin/term-submissions/{id}/approve —— 通过（可编辑后转为正式标语）
        app.MapPost("/api/admin/term-submissions/{id:guid}/approve", async (Guid id, AdminSubmissionApproveRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var submission = await db.TermSubmissions.FirstOrDefaultAsync(s => s.Id == id);
            if (submission is null)
            {
                return Results.NotFound(new { message = "投稿不存在。" });
            }

            if (!string.Equals(submission.Status, "pending", StringComparison.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new { message = "该投稿已经审核过了。" });
            }

            var (text, textError) = NormalizeText(request.Text ?? submission.Text);
            if (textError is not null)
            {
                return Results.BadRequest(new { message = textError });
            }

            var category = string.Equals(request.Category, "festival", StringComparison.OrdinalIgnoreCase) ? "festival" : "daily";
            var tag = NormalizeTag(request.Tag);
            var festival = category == "festival" ? Clean(request.FestivalName, 32) : null;
            if (category == "festival" && string.IsNullOrWhiteSpace(festival))
            {
                return Results.BadRequest(new { message = "节日标语需要填写节日名称。" });
            }

            var now = DateTimeOffset.UtcNow;
            var term = new Term
            {
                Text = text!,
                Category = category,
                FestivalName = festival,
                Tag = tag,
                Weight = Math.Clamp(request.Weight ?? 5, 1, 100),
                Active = true,
                Official = false,
                CreatedAt = now,
            };
            db.Terms.Add(term);

            var note = Clean(request.Note, 200);
            submission.Status = "approved";
            submission.Category = category;
            submission.Text = text!;
            submission.ReviewedByAdminId = admin!.Id;
            submission.ReviewedAt = now;
            submission.ReviewNote = note;

            db.AppNotifications.Add(new AppNotification
            {
                UserId = submission.UserId,
                Type = "system",
                Title = "标语投稿已通过",
                Body = $"你投稿的标语「{text}」已通过审核并加入标语库，感谢你的贡献！",
                RelatedId = submission.Id.ToString(),
                CreatedAt = now,
            });

            AdminAudit.Add(db, admin, "term.submission.approve", "term-submission", submission.Id.ToString(),
                "投稿 #" + ShortId(submission.Id), note ?? "审核通过", $"标语：{text}（{category}/{tag}，权重 {term.Weight}）");
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true, term = new TermDto(term.Id, term.Text, term.Category, term.Category == "festival" ? term.FestivalName : null, term.Tag, term.Weight, term.Active) });
        });

        // POST /api/admin/term-submissions/{id}/reject —— 驳回（理由仅后台可见 + 通知投稿人）
        app.MapPost("/api/admin/term-submissions/{id:guid}/reject", async (Guid id, AdminSubmissionRejectRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var submission = await db.TermSubmissions.FirstOrDefaultAsync(s => s.Id == id);
            if (submission is null)
            {
                return Results.NotFound(new { message = "投稿不存在。" });
            }

            if (!string.Equals(submission.Status, "pending", StringComparison.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new { message = "该投稿已经审核过了。" });
            }

            var note = Clean(request.Note, 200);
            if (note is null)
            {
                return Results.BadRequest(new { message = "请填写驳回理由。" });
            }

            var now = DateTimeOffset.UtcNow;
            submission.Status = "rejected";
            submission.ReviewedByAdminId = admin!.Id;
            submission.ReviewedAt = now;
            submission.ReviewNote = note;

            db.AppNotifications.Add(new AppNotification
            {
                UserId = submission.UserId,
                Type = "system",
                Title = "标语投稿未通过",
                Body = $"你投稿的标语「{submission.Text}」未通过审核。理由：{note}",
                RelatedId = submission.Id.ToString(),
                CreatedAt = now,
            });

            AdminAudit.Add(db, admin, "term.submission.reject", "term-submission", submission.Id.ToString(),
                "投稿 #" + ShortId(submission.Id), note, $"标语：{submission.Text}");
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });
    }

    // ---------------------------------------------------------------- 联机房间

    private static void MapRooms(WebApplication app)
    {
        // GET /api/admin/rooms?status=all|active|closed&page=&pageSize=
        app.MapGet("/api/admin/rooms", async (string? status, int? page, int? pageSize, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var now = DateTimeOffset.UtcNow;
            var names = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Username);
            var rooms = (await db.Rooms.AsNoTracking().ToListAsync()).OrderBy(r => r.IsClosed).ThenByDescending(r => r.LastActiveAt).ToList();
            var members = await db.RoomMembers.AsNoTracking().ToListAsync();
            var st = (status ?? "all").Trim().ToLowerInvariant();
            if (st == "active")
            {
                rooms = rooms.Where(r => !r.IsClosed).ToList();
            }
            else if (st == "closed")
            {
                rooms = rooms.Where(r => r.IsClosed).ToList();
            }

            var activeCount = (await db.Rooms.CountAsync(r => !r.IsClosed));
            var closedCount = (await db.Rooms.CountAsync(r => r.IsClosed));
            var total = rooms.Count;
            var ps = Math.Clamp(pageSize ?? 20, 1, 100);
            var pg = Math.Max(1, page ?? 1);
            var items = rooms.Skip((pg - 1) * ps).Take(ps).Select(r =>
            {
                var ms = members.Where(m => m.RoomId == r.Id)
                    .Select(m => new AdminRoomMemberDto(m.UserId, names.GetValueOrDefault(m.UserId, "（未知用户）"), 0, m.AccountMode, m.JoinedAt, m.LastSeenAt > now.AddMinutes(-2)))
                    .ToList();
                return new AdminRoomDto(
                    r.Id, r.Name, r.Mode, r.VerifyOfficial, r.MaxPlayers, r.GameAddress,
                    r.OwnerId, names.GetValueOrDefault(r.OwnerId, "（未知用户）"), ms.Count, !string.IsNullOrEmpty(r.PasswordHash),
                    r.CreatedAt, r.LastActiveAt, r.IsClosed, r.ClosedReason, r.ClosedAt, ms);
            }).ToList();
            return Results.Ok(new AdminRoomListResponse(total, pg, ps, items, activeCount, closedCount));
        });

        // POST /api/admin/rooms/{id}/close —— 强制关闭房间
        app.MapPost("/api/admin/rooms/{id:guid}/close", async (Guid id, AdminActionReasonRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var reason = CleanReason(request.Reason);
            if (reason is null)
            {
                return Results.BadRequest(new { message = "请填写关闭原因。" });
            }

            var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == id);
            if (room is null)
            {
                return Results.NotFound(new { message = "房间不存在。" });
            }

            if (room.IsClosed)
            {
                return Results.BadRequest(new { message = "该房间已经关闭。" });
            }

            var now = DateTimeOffset.UtcNow;
            room.IsClosed = true;
            room.ClosedReason = reason;
            room.ClosedByAdminId = admin!.Id;
            room.ClosedAt = now;
            room.LastActiveAt = now;
            var members = await db.RoomMembers.Where(m => m.RoomId == room.Id).ToListAsync();
            db.RoomMembers.RemoveRange(members);

            AdminAudit.Add(db, admin, "room.close", "room", room.Id.ToString(), room.Name, reason);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });
    }

    // ---------------------------------------------------------------- 操作日志

    private static void MapAudit(WebApplication app)
    {
        // GET /api/admin/audit?page=&pageSize=
        app.MapGet("/api/admin/audit", async (int? page, int? pageSize, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var total = await db.AdminAuditLogs.CountAsync();
            var ps = Math.Clamp(pageSize ?? 30, 1, 100);
            var pg = Math.Max(1, page ?? 1);
            var items = (await db.AdminAuditLogs.AsNoTracking().ToListAsync())
                .OrderByDescending(a => a.CreatedAt)
                .Skip((pg - 1) * ps).Take(ps)
                .Select(a => new AdminAuditDto(a.Id, a.AdminName, a.Action, a.TargetType, a.TargetId, a.TargetName, a.Reason, a.Detail, a.CreatedAt))
                .ToList();
            return Results.Ok(new AdminAuditListResponse(total, pg, ps, items));
        });
    }

    // ---------------------------------------------------------------- 内部工具

    private static AdminUserDto ToUserDto(User u, int friendCount, int reportCount, DateTimeOffset now)
        => new(
            u.Id, u.Email, u.Username, u.Level, u.Experience,
            AccountState.IsSupportActive(u, now),
            AccountState.IsSupportActive(u, now) ? u.SupportExpiresAt : null,
            AccountState.IsBannedActive(u, now),
            AccountState.IsBannedActive(u, now) ? u.BannedUntil : null,
            AccountState.IsBannedActive(u, now) ? u.BanReason : null,
            AccountState.IsMutedActive(u, now),
            AccountState.IsMutedActive(u, now) ? u.MutedUntil : null,
            AccountState.IsMutedActive(u, now) ? u.MuteReason : null,
            u.DeletedAt is not null, u.DeletedAt,
            u.CreatedAt, u.LastSeenAt, u.RegisterIp,
            AdminConfig.IsAdmin(u), friendCount, reportCount,
            string.IsNullOrEmpty(u.AvatarUrl) ? null : u.AvatarUrl);

    private static AdminReportDto ToReportDto(Report r, Dictionary<Guid, string> names)
        => new(
            r.Id,
            r.ReporterId,
            names.GetValueOrDefault(r.ReporterId, "（未知用户）"),
            r.TargetUserId,
            r.TargetUserId is { } tid ? names.GetValueOrDefault(tid, "（未知用户）") : null,
            r.Category,
            r.Description,
            r.Status,
            r.CreatedAt,
            r.HandledAt,
            r.HandleNote,
            r.HandledByAdminId is { } aid ? names.GetValueOrDefault(aid, "（管理员）") : null);

    private static async Task ApplyBanAsync(AppDbContext db, User target, int? days, string reason, DateTimeOffset now)
    {
        target.IsBanned = true;
        target.BannedUntil = days is null ? null : now.AddDays(Math.Clamp(days.Value, 1, 3650));
        target.BanReason = reason.Length > 200 ? reason[..200] : reason;
        target.TokenVersion++;
        var tokens = await db.RefreshTokens.Where(t => t.UserId == target.Id).ToListAsync();
        db.RefreshTokens.RemoveRange(tokens);
    }

    private static Task ApplyMuteAsync(AppDbContext db, User target, int? days, string reason, DateTimeOffset now)
    {
        target.IsMuted = true;
        target.MutedUntil = days is null ? null : now.AddDays(Math.Clamp(days.Value, 1, 3650));
        target.MuteReason = reason.Length > 200 ? reason[..200] : reason;
        return Task.CompletedTask;
    }

    private static string? CleanReason(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return null;
        }

        return text.Length > 200 ? text[..200] : text;
    }

    private static string ShortId(Guid id) => id.ToString("N")[..8];

    private static string GeneratePassword(int length)
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
        var bytes = RandomNumberGenerator.GetBytes(length);
        var chars = new char[length];
        for (var i = 0; i < length; i++)
        {
            chars[i] = alphabet[bytes[i] % alphabet.Length];
        }

        return new string(chars);
    }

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
}

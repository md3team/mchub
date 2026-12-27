using System.Security.Cryptography;
using System.Text;
using MChub.Server.Auth;
using MChub.Server.Data;
using MChub.Server.Services;
using Microsoft.EntityFrameworkCore;

namespace MChub.Server.Endpoints;

public sealed record CreateRoomRequest(
    string Name,
    string Mode,
    string? Password,
    bool VerifyOfficial,
    int MaxPlayers,
    string? GameAddress,
    string? AccountMode);

public sealed record JoinRoomRequest(string? Password, string? AccountMode);

public sealed record RoomDto(
    Guid Id,
    string Name,
    string Mode,
    bool VerifyOfficial,
    int MaxPlayers,
    string? GameAddress,
    Guid OwnerId,
    string OwnerName,
    int MemberCount,
    bool HasPassword,
    DateTimeOffset CreatedAt,
    int? LanPort = null,
    bool TunnelEnabled = false,
    string? TunnelHost = null,
    int TunnelPort = 0,
    bool TunnelOnline = false,
    int TunnelLocalPort = 0);

public sealed record RoomMemberDto(
    Guid UserId,
    string Username,
    int Level,
    string AccountMode,
    DateTimeOffset JoinedAt,
    DateTimeOffset LastSeenAt,
    bool Online);

public sealed record RoomDetailDto(RoomDto Room, IReadOnlyList<RoomMemberDto> Members);

public sealed record TunnelStartRequest(int? LanPort);

/// <summary>联机房间：创建 / 列表 / 加入 / 离开 / 心跳 / 成员。</summary>
/// <remarks>
/// 正版验证（VerifyOfficial）依据客户端上报的游戏账号模式做友好限制，
/// 真正的防作弊仍应由 MC 服务端开启 online-mode=true。
/// </remarks>
public static class RoomEndpoints
{
    private const int MaxRoomNameLength = 32;

    public static void MapRoomEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/rooms");

        group.MapGet("", async (string? scope, HttpContext context, AppDbContext db) =>
        {
            var userId = context.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var roomsQuery = db.Rooms.AsNoTracking().Where(r => !r.IsClosed);

            List<Room> rooms;
            if (string.Equals(scope, "mine", StringComparison.OrdinalIgnoreCase))
            {
                var roomIds = await db.RoomMembers
                    .Where(m => m.UserId == userId.Value)
                    .Select(m => m.RoomId)
                    .ToListAsync();
                rooms = await roomsQuery.Where(r => roomIds.Contains(r.Id)).ToListAsync();
            }
            else if (string.Equals(scope, "friends", StringComparison.OrdinalIgnoreCase))
            {
                // v9：好友联机 —— 好友（accepted）拥有或加入的未关闭房间
                var me = userId.Value;
                var fr = await db.FriendRequests.AsNoTracking()
                    .Where(f => f.Status == "accepted" && (f.FromUserId == me || f.ToUserId == me))
                    .ToListAsync();
                var friendIds = fr.Select(f => f.FromUserId == me ? f.ToUserId : f.FromUserId).Distinct().ToList();
                if (friendIds.Count == 0)
                {
                    rooms = new List<Room>();
                }
                else
                {
                    var friendRoomIds = await db.RoomMembers.AsNoTracking()
                        .Where(m => friendIds.Contains(m.UserId))
                        .Select(m => m.RoomId)
                        .ToListAsync();
                    rooms = await roomsQuery.Where(r => friendIds.Contains(r.OwnerId) || friendRoomIds.Contains(r.Id)).ToListAsync();
                }
            }
            else
            {
                rooms = await roomsQuery.Where(r => r.Mode == "public").ToListAsync();
            }

            var dtos = await ToDtosAsync(db, rooms);
            return Results.Ok(dtos.OrderByDescending(r => r.CreatedAt).ToList());
        });

        group.MapPost("", async (CreateRoomRequest request, HttpContext context, AppDbContext db) =>
        {
            var userId = context.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var name = (request.Name ?? string.Empty).Trim();
            if (name.Length < 2 || name.Length > MaxRoomNameLength)
            {
                return Results.BadRequest(new { error = "房间名需要 2-32 个字符。" });
            }

            var mode = (request.Mode ?? "public").Trim().ToLowerInvariant();
            if (mode is not ("friend" or "public" or "password"))
            {
                return Results.BadRequest(new { error = "房间模式只能是 friend / public / password。" });
            }

            var maxPlayers = Math.Clamp(request.MaxPlayers, 1, 32);
            string? passwordHash = null;
            string? passwordSalt = null;
            if (mode == "password")
            {
                var password = request.Password ?? string.Empty;
                if (password.Length < 4 || password.Length > 32)
                {
                    return Results.BadRequest(new { error = "暗号房间需要 4-32 位暗号。" });
                }

                passwordSalt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
                passwordHash = HashPassword(password, passwordSalt);
            }

            var room = new Room
            {
                OwnerId = userId.Value,
                Name = name,
                Mode = mode,
                PasswordHash = passwordHash,
                PasswordSalt = passwordSalt,
                VerifyOfficial = request.VerifyOfficial,
                MaxPlayers = maxPlayers,
                GameAddress = string.IsNullOrWhiteSpace(request.GameAddress) ? null : request.GameAddress.Trim(),
            };

            db.Rooms.Add(room);
            db.RoomMembers.Add(new RoomMember
            {
                RoomId = room.Id,
                UserId = userId.Value,
                AccountMode = NormalizeAccountMode(request.AccountMode),
            });
            await db.SaveChangesAsync();

            var owner = await db.Users.FindAsync(userId.Value);
            var dto = ToDto(room, owner?.Username ?? "未知", 1);
            return Results.Created($"/api/rooms/{room.Id}", new RoomDetailDto(dto, await ToMemberDtosAsync(db, room.Id)));
        });

        group.MapGet("/{id:guid}", async (Guid id, HttpContext context, AppDbContext db) =>
        {
            var userId = context.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var room = await db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
            if (room is null) return Results.NotFound(new { error = "房间不存在。" });

            var dto = (await ToDtosAsync(db, new List<Room> { room })).Single();
            return Results.Ok(new RoomDetailDto(dto, await ToMemberDtosAsync(db, room.Id)));
        });

        group.MapPost("/{id:guid}/join", async (Guid id, JoinRoomRequest request, HttpContext context, AppDbContext db) =>
        {
            var userId = context.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == id);
            if (room is null) return Results.NotFound(new { error = "房间不存在。" });
            if (room.IsClosed) return Results.BadRequest(new { error = "房间已关闭。" });

            var existing = await db.RoomMembers.FirstOrDefaultAsync(m => m.RoomId == id && m.UserId == userId.Value);
            if (existing is not null)
            {
                return Results.Ok(await DetailAsync(db, room));
            }

            var memberCount = await db.RoomMembers.CountAsync(m => m.RoomId == id);
            if (memberCount >= room.MaxPlayers)
            {
                return Results.BadRequest(new { error = "房间已满。" });
            }

            if (room.Mode == "friend" && !await AreFriendsAsync(db, room.OwnerId, userId.Value))
            {
                return Results.Json(new { error = "该房间仅限房主的好友加入。" }, statusCode: StatusCodes.Status403Forbidden);
            }

            if (room.Mode == "password")
            {
                var password = request.Password ?? string.Empty;
                if (!VerifyPassword(password, room.PasswordHash, room.PasswordSalt))
                {
                    return Results.BadRequest(new { error = "房间暗号不正确。" });
                }
            }

            var accountMode = NormalizeAccountMode(request.AccountMode);
            if (room.VerifyOfficial && accountMode != "microsoft")
            {
                return Results.Json(
                    new { error = "该房间仅允许正版（微软登录）玩家加入。" },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            db.RoomMembers.Add(new RoomMember
            {
                RoomId = id,
                UserId = userId.Value,
                AccountMode = accountMode,
            });
            room.LastActiveAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();

            return Results.Created($"/api/rooms/{id}", await DetailAsync(db, room));
        });

        group.MapPost("/{id:guid}/leave", async (Guid id, HttpContext context, AppDbContext db) =>
        {
            var userId = context.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == id);
            if (room is null) return Results.NotFound(new { error = "房间不存在。" });

            var member = await db.RoomMembers.FirstOrDefaultAsync(m => m.RoomId == id && m.UserId == userId.Value);
            if (member is null) return Results.NotFound(new { error = "你不在该房间中。" });

            db.RoomMembers.Remove(member);
            if (room.OwnerId == userId.Value)
            {
                room.IsClosed = true;
                room.TunnelEnabled = false;
                room.HostSecret = null;
                room.LanPort = null;
                TunnelRuntime.Registry.UnregisterRoom(room.Id);
            }

            room.LastActiveAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { status = room.IsClosed ? "closed" : "left" });
        });

        group.MapPost("/{id:guid}/close", async (Guid id, HttpContext context, AppDbContext db) =>
        {
            var userId = context.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == id);
            if (room is null) return Results.NotFound(new { error = "房间不存在。" });
            if (room.OwnerId != userId.Value)
            {
                return Results.Json(new { error = "只有房主可以关闭房间。" }, statusCode: StatusCodes.Status403Forbidden);
            }

            room.IsClosed = true;
            room.TunnelEnabled = false;
            room.HostSecret = null;
            room.LanPort = null;
            TunnelRuntime.Registry.UnregisterRoom(room.Id);
            await db.SaveChangesAsync();
            return Results.Ok(new { status = "closed" });
        });

        group.MapPost("/{id:guid}/heartbeat", async (Guid id, HttpContext context, AppDbContext db) =>
        {
            var userId = context.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == id);
            if (room is null) return Results.NotFound(new { error = "房间不存在。" });

            var member = await db.RoomMembers.FirstOrDefaultAsync(m => m.RoomId == id && m.UserId == userId.Value);
            if (member is null) return Results.NotFound(new { error = "你不在该房间中。" });

            var now = DateTimeOffset.UtcNow;
            member.LastSeenAt = now;
            room.LastActiveAt = now;
            await db.SaveChangesAsync();
            return Results.Ok(new { status = "ok", serverTime = now });
        });

        group.MapGet("/{id:guid}/members", async (Guid id, HttpContext context, AppDbContext db) =>
        {
            var userId = context.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var room = await db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
            if (room is null) return Results.NotFound(new { error = "房间不存在。" });

            return Results.Ok(await ToMemberDtosAsync(db, id));
        });

        // ---------- v9.0：MChub 隧道（房主先「对局域网开放」，再开启隧道）----------
        group.MapPost("/{id:guid}/tunnel/start", async (Guid id, TunnelStartRequest request, HttpContext context, AppDbContext db) =>
        {
            var userId = context.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == id);
            if (room is null) return Results.NotFound(new { error = "房间不存在。" });
            if (room.IsClosed) return Results.BadRequest(new { error = "房间已关闭。" });
            if (room.OwnerId != userId.Value)
            {
                return Results.Json(new { error = "只有房主可以开启隧道。" }, statusCode: StatusCodes.Status403Forbidden);
            }

            var lanPort = request.LanPort ?? 0;
            if (lanPort is < 1 or > 65535)
            {
                return Results.BadRequest(new { error = "请填写游戏「对局域网开放」时显示的端口号（1-65535）。" });
            }

            var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            room.LanPort = lanPort;
            room.TunnelEnabled = true;
            room.HostSecret = secret;
            room.LastActiveAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            TunnelRuntime.Registry.RegisterRoom(room.Id, secret);

            return Results.Ok(new
            {
                ok = true,
                roomId = room.Id,
                lanPort,
                host = TunnelRuntime.Options.PublicHost,
                port = TunnelRuntime.Options.Port,
                localJoinPort = TunnelRuntime.Options.LocalJoinPort,
                secret,
            });
        });

        group.MapPost("/{id:guid}/tunnel/stop", async (Guid id, HttpContext context, AppDbContext db) =>
        {
            var userId = context.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == id);
            if (room is null) return Results.NotFound(new { error = "房间不存在。" });
            if (room.OwnerId != userId.Value)
            {
                return Results.Json(new { error = "只有房主可以关闭隧道。" }, statusCode: StatusCodes.Status403Forbidden);
            }

            room.TunnelEnabled = false;
            room.HostSecret = null;
            room.LanPort = null;
            TunnelRuntime.Registry.UnregisterRoom(room.Id);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });
    }

    private static async Task<RoomDetailDto> DetailAsync(AppDbContext db, Room room)
    {
        var dto = (await ToDtosAsync(db, new List<Room> { room })).Single();
        return new RoomDetailDto(dto, await ToMemberDtosAsync(db, room.Id));
    }

    private static async Task<List<RoomDto>> ToDtosAsync(AppDbContext db, List<Room> rooms)
    {
        if (rooms.Count == 0) return new List<RoomDto>();

        var ownerIds = rooms.Select(r => r.OwnerId).Distinct().ToList();
        var owners = await db.Users
            .Where(u => ownerIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Username);

        var roomIds = rooms.Select(r => r.Id).ToList();
        var counts = await db.RoomMembers
            .Where(m => roomIds.Contains(m.RoomId))
            .GroupBy(m => m.RoomId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);

        return rooms
            .Select(r => ToDto(r, owners.GetValueOrDefault(r.OwnerId, "未知"), counts.GetValueOrDefault(r.Id)))
            .ToList();
    }

    private static RoomDto ToDto(Room room, string ownerName, int memberCount)
        => new(
            room.Id,
            room.Name,
            room.Mode,
            room.VerifyOfficial,
            room.MaxPlayers,
            room.GameAddress,
            room.OwnerId,
            ownerName,
            memberCount,
            room.PasswordHash is not null,
            room.CreatedAt,
            room.LanPort,
            room.TunnelEnabled,
            TunnelRuntime.Options.PublicHost,
            TunnelRuntime.Options.Port,
            room.TunnelEnabled && TunnelRuntime.Registry.IsOnline(room.Id),
            TunnelRuntime.Options.LocalJoinPort);

    private static async Task<List<RoomMemberDto>> ToMemberDtosAsync(AppDbContext db, Guid roomId)
    {
        var members = await db.RoomMembers.AsNoTracking()
            .Where(m => m.RoomId == roomId)
            .ToListAsync();

        if (members.Count == 0) return new List<RoomMemberDto>();

        var userIds = members.Select(m => m.UserId).Distinct().ToList();
        var users = await db.Users
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id);

        var now = DateTimeOffset.UtcNow;
        return members
            .Select(m =>
            {
                var user = users.GetValueOrDefault(m.UserId);
                return new RoomMemberDto(
                    m.UserId,
                    user?.Username ?? "未知",
                    user?.Level ?? 1,
                    m.AccountMode,
                    m.JoinedAt,
                    m.LastSeenAt,
                    m.LastSeenAt > now.AddMinutes(-2));
            })
            .OrderBy(m => m.JoinedAt)
            .ToList();
    }

    private static string NormalizeAccountMode(string? mode)
        => string.Equals(mode, "microsoft", StringComparison.OrdinalIgnoreCase) ? "microsoft" : "offline";

    private static string HashPassword(string password, string salt)
        => Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            Convert.FromBase64String(salt),
            100_000,
            HashAlgorithmName.SHA256,
            32));

    private static bool VerifyPassword(string password, string? hash, string? salt)
    {
        if (string.IsNullOrEmpty(hash) || string.IsNullOrEmpty(salt)) return false;
        var actual = HashPassword(password, salt);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(actual),
            Encoding.UTF8.GetBytes(hash));
    }

    private static async Task<bool> AreFriendsAsync(AppDbContext db, Guid a, Guid b)
    {
        if (a == b) return true;
        return await db.FriendRequests.AnyAsync(r =>
            r.Status == "accepted"
            && ((r.FromUserId == a && r.ToUserId == b) || (r.FromUserId == b && r.ToUserId == a)));
    }
}

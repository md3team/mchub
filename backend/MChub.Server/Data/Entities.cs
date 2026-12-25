namespace MChub.Server.Data;

public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Email { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public string PasswordSalt { get; set; } = string.Empty;

    public int Level { get; set; } = 1;

    public int Experience { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>是否为 Support 用户（兑换码或配置中的用户名自动标记）。</summary>
    public bool IsSupport { get; set; }

    /// <summary>头像地址，例如 /avatars/xxx.png。</summary>
    public string? AvatarUrl { get; set; }

    /// <summary>用户设置 JSON（语言、主题色、背景、内存、签名等）。</summary>
    public string? SettingsJson { get; set; }

    /// <summary>注册时的客户端 IP（用于隐藏分同 IP 账号数扣减）。</summary>
    public string? RegisterIp { get; set; }

    /// <summary>上次发放每日登录经验的日期（UTC+8，yyyy-MM-dd）；每日首次登录自动 +10 / Support +15。</summary>
    public string? LastExpGrantDate { get; set; }
}

public sealed class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string Token { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset ExpiresAt { get; set; }
}

/// <summary>好友请求；Status = pending / accepted / rejected。</summary>
public sealed class FriendRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid FromUserId { get; set; }

    public Guid ToUserId { get; set; }

    public string Status { get; set; } = "pending";

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ChatMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid FromUserId { get; set; }

    public Guid ToUserId { get; set; }

    public string Text { get; set; } = string.Empty;

    public DateTimeOffset SentAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? ReadAt { get; set; }
}

public sealed class Report
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ReporterId { get; set; }

    public Guid? TargetUserId { get; set; }

    public string Category { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Status { get; set; } = "open";

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>联机房间；Mode = friend（仅好友）/ public（大厅公开）/ password（暗号）。</summary>
public sealed class Room
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid OwnerId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Mode { get; set; } = "public";

    public string? PasswordHash { get; set; }

    public string? PasswordSalt { get; set; }

    /// <summary>是否只允许正版（微软登录）玩家加入。</summary>
    public bool VerifyOfficial { get; set; }

    public int MaxPlayers { get; set; } = 8;

    /// <summary>房主填写的 MC 服务器地址（例如 192.168.1.5:25565），可选。</summary>
    public string? GameAddress { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset LastActiveAt { get; set; } = DateTimeOffset.UtcNow;

    public bool IsClosed { get; set; }
}

public sealed class RoomMember
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid RoomId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>客户端上报的游戏账号模式（offline / microsoft），仅用于房间内展示与友好限制。</summary>
    public string AccountMode { get; set; } = "offline";

    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>隐藏分（每个用户一条，UserId 即主键）。</summary>
public sealed class HiddenScore
{
    public Guid UserId { get; set; }

    public int Score { get; set; } = 150;

    /// <summary>上次恢复日期（UTC+8 的日期）。</summary>
    public DateOnly? LastRecoveryDate { get; set; }
}

/// <summary>标语；Category = festival（节日）/ daily（日常）。</summary>
public sealed class Term
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Text { get; set; } = string.Empty;

    public string Category { get; set; } = "daily";

    /// <summary>节日名称（仅 festival 类有值，例如"春节"）。</summary>
    public string? FestivalName { get; set; }

    public int Weight { get; set; } = 1;

    public bool Active { get; set; } = true;

    public bool Official { get; set; } = true;

    /// <summary>标签（v7.0）：空 = 普通；religion = 宗教；folk = 民俗。管理员可维护。</summary>
    public string Tag { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>离线账号头像（v7.0）：按「平台账号 + 离线用户名」分别保存。</summary>
public sealed class OfflineAvatar
{
    public Guid UserId { get; set; }

    public string OfflineName { get; set; } = string.Empty;

    /// <summary>头像地址，例如 /offline-avatars/xxx/yyy.png。</summary>
    public string Url { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>用户投稿的标语；Status = pending / approved / rejected。</summary>
public sealed class TermSubmission
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string Text { get; set; } = string.Empty;

    public string Status { get; set; } = "pending";

    public string Category { get; set; } = "daily";

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>好友设置（备注与标签）；UserId 视角，FriendUserId 是对方。</summary>
public sealed class FriendSetting
{
    public Guid UserId { get; set; }

    public Guid FriendUserId { get; set; }

    public string Remark { get; set; } = string.Empty;

    /// <summary>normal（正常）/ mute（免打扰）/ special（特别关注）。</summary>
    public string Tag { get; set; } = "normal";
}

/// <summary>用户收藏数据（本地 + 账号同步；整份 JSON 存储，Last-Write-Wins）。</summary>
public sealed class UserFavorite
{
    public Guid UserId { get; set; }

    public string DataJson { get; set; } = "{}";

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

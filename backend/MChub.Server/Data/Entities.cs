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

    // ---------- v7.2：管理员管理站 ----------

    /// <summary>令牌版本：重置密码 / 封禁 / 注销时自增，使旧访问令牌立即失效（立即踢下线）。</summary>
    public int TokenVersion { get; set; }

    public bool IsBanned { get; set; }

    /// <summary>封禁到期时间；为空表示永久封禁。</summary>
    public DateTimeOffset? BannedUntil { get; set; }

    public string? BanReason { get; set; }

    public bool IsMuted { get; set; }

    /// <summary>禁言到期时间；为空表示永久禁言。</summary>
    public DateTimeOffset? MutedUntil { get; set; }

    public string? MuteReason { get; set; }

    /// <summary>软删除（注销）时间：保留用户名/邮箱不可再注册，对外显示“已注销”，不能登录。</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>Support 到期时间；为空且 IsSupport=true 表示永久 Support。</summary>
    public DateTimeOffset? SupportExpiresAt { get; set; }

    // ---------- v8.0：UID / 昵称 / 合规 / 在线状态 ----------

    /// <summary>唯一数字 UID（从 1 起递增；系统官方账号为 0）。</summary>
    public int Uid { get; set; }

    /// <summary>玩家可改昵称（2–16 字，与所有用户名/昵称全局唯一，不区分大小写）；默认等于 Username。</summary>
    public string Nickname { get; set; } = string.Empty;

    /// <summary>上次修改昵称的时间（30 天限改 1 次）。</summary>
    public DateTimeOffset? NicknameChangedAt { get; set; }

    /// <summary>B 类处罚：停用在线功能（加好友除外）。</summary>
    public bool OnlineRestricted { get; set; }

    public DateTimeOffset? OnlineRestrictedAt { get; set; }

    public string? OnlineRestrictedReason { get; set; }

    /// <summary>已同意的社区规则/隐私协议版本。</summary>
    public string? RulesAcceptedVersion { get; set; }

    public DateTimeOffset? RulesAcceptedAt { get; set; }

    /// <summary>最近一次登录/注册的客户端 IP（用于同 IP 关联账号处罚与 IP 封禁判定）。</summary>
    public string? LastIp { get; set; }

    /// <summary>系统官方账号（如「MD3官方」）：不可登录、不出现在用户列表。</summary>
    public bool IsSystem { get; set; }

    /// <summary>客户端上报的在线状态：single / multi / lan / minigame；空 = 仅在线。</summary>
    public string? OnlineStatus { get; set; }

    public DateTimeOffset? OnlineStatusAt { get; set; }

    // ---------- v9.0：成长系统 ----------

    /// <summary>累计启动游戏次数（「感谢支持」50 次 / 「莫欺少年穷」300 次）。</summary>
    public int GameLaunches { get; set; }

    /// <summary>当日（UTC+8）已上报的「打开世界」分钟数。</summary>
    public int WorldMinutesToday { get; set; }

    /// <summary>WorldMinutesToday 对应的日期 yyyy-MM-dd。</summary>
    public string? WorldDateKey { get; set; }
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

    /// <summary>v8.0：被管理员删除（举报处理时删消息）；仅对双方保留占位，不再返回原文。</summary>
    public bool IsDeleted { get; set; }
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

    // ---------- v7.2：举报处理 ----------
    public string? HandleNote { get; set; }

    public Guid? HandledByAdminId { get; set; }

    public DateTimeOffset? HandledAt { get; set; }

    // ---------- v8.0：消息级举报 ----------
    public Guid? MessageId { get; set; }

    /// <summary>chat / group；为空表示旧版用户举报。</summary>
    public string? MessageKind { get; set; }

    public string? MessageText { get; set; }

    public Guid? GroupId { get; set; }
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

    // ---------- v7.2：管理员强制关闭 ----------
    public string? ClosedReason { get; set; }

    public Guid? ClosedByAdminId { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    // ---------- v9.0：MChub 隧道（P2P 中转）----------

    /// <summary>房主 Minecraft 对局域网开放时监听的本机端口（1-65535）；为空表示未开启。</summary>
    public int? LanPort { get; set; }

    /// <summary>房主是否已开启 MChub 隧道。</summary>
    public bool TunnelEnabled { get; set; }

    /// <summary>房主建立隧道控制连接时使用的密钥（房主调用 tunnel/start 时生成）。</summary>
    public string? HostSecret { get; set; }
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

    // ---------- v7.2：管理员审核 ----------
    public Guid? ReviewedByAdminId { get; set; }

    public DateTimeOffset? ReviewedAt { get; set; }

    public string? ReviewNote { get; set; }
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

// ======================= v7.2：管理员管理站新增表 =======================

/// <summary>管理员操作日志（每次管理操作必须写一条）。</summary>
public sealed class AdminAuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid AdminId { get; set; }

    public string AdminName { get; set; } = string.Empty;

    /// <summary>如 user.ban / user.unban / user.mute / user.unmute / user.reset-password / user.support / user.level / user.delete / user.restore / report.handle / room.close / score.adjust / term.submission.approve / term.submission.reject / support-code.generate / support-code.revoke / announcement.create / announcement.delete。</summary>
    public string Action { get; set; } = string.Empty;

    public string TargetType { get; set; } = string.Empty;

    public string TargetId { get; set; } = string.Empty;

    public string TargetName { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    public string? Detail { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>隐藏分管理员调整记录。</summary>
public sealed class HiddenScoreAdjustment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public Guid AdminId { get; set; }

    public string AdminName { get; set; } = string.Empty;

    /// <summary>delta = 加/减分；set = 直接设定目标分数。</summary>
    public string Mode { get; set; } = "delta";

    public int OldScore { get; set; }

    public int NewScore { get; set; }

    public int Delta { get; set; }

    public string Reason { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Support 兑换码（一次性）。</summary>
public sealed class SupportCode
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Code { get; set; } = string.Empty;

    public string? Note { get; set; }

    /// <summary>兑换后 Support 时长（天）；空 = 永久 Support。</summary>
    public int? SupportDays { get; set; }

    /// <summary>兑换截止时间（超过后不可再兑换）；空 = 不过期。</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    public Guid? UsedByUserId { get; set; }

    public DateTimeOffset? UsedAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public Guid CreatedByAdminId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>站内通知（发给单个用户，例如举报处理结果）。</summary>
public sealed class AppNotification
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    /// <summary>report = 举报处理结果；system = 系统通知。</summary>
    public string Type { get; set; } = "system";

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public string? RelatedId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? ReadAt { get; set; }
}

/// <summary>系统公告（广播给所有用户，客户端邮箱页显示）。</summary>
public sealed class Announcement
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public Guid CreatedByAdminId { get; set; }

    public string CreatedByName { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

// ======================= v8.0：合规（处罚 / IP 封禁 / 境外三振） =======================

/// <summary>处罚记录：Level = A / B / C / D；Source = admin（管理员）/ overseas（境外三振）/ auto-b（B 累计两次升 A）/ auto-d（D 累计三次转 C）。</summary>
public sealed class Punishment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string Level { get; set; } = "D";

    public string Reason { get; set; } = string.Empty;

    public string? EvidenceText { get; set; }

    /// <summary>证据图片地址（例如 /punish-evidence/xxx.png）。</summary>
    public string? EvidenceUrl { get; set; }

    public string Source { get; set; } = "admin";

    public Guid? AdminId { get; set; }

    public string? AdminName { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>C 类禁言的到期时间；为空表示永久禁言。</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public Guid? RevokedByAdminId { get; set; }

    public string? RevokeReason { get; set; }
}

/// <summary>IP 封禁（永久或临时）。</summary>
public sealed class IpBan
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Ip { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    /// <summary>admin = 管理员手动；auto-punish = 同 IP 关联账号累计处罚；overseas = 境外三振第三次；rate = 短时请求过多。</summary>
    public string Source { get; set; } = "admin";

    public bool IsPermanent { get; set; } = true;

    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Guid? CreatedByAdminId { get; set; }

    public string? CreatedByName { get; set; }

    public DateTimeOffset? LiftedAt { get; set; }

    public string? LiftReason { get; set; }
}

/// <summary>境外 IP 三振计数（同一 IP 累计；12 小时内最多计 1 次）。</summary>
public sealed class OverseasStrike
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Ip { get; set; } = string.Empty;

    public int Strikes { get; set; }

    public Guid? LastUserId { get; set; }

    public DateTimeOffset FirstAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset LastAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? LastCountedAt { get; set; }
}

// ======================= v8.0：社交群组 =======================

/// <summary>群组：IsPlaza = 交友广场大群（全员默认加入、默认免打扰）；公开群可搜索加入，私密群仅邀请。</summary>
public sealed class ChatGroup
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public Guid OwnerId { get; set; }

    public bool IsPublic { get; set; } = true;

    public bool IsPlaza { get; set; }

    public int MaxMembers { get; set; } = 100;

    public string? Announcement { get; set; }

    public DateTimeOffset? AnnouncementUpdatedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class GroupMember
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GroupId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>owner / admin / member。</summary>
    public string Role { get; set; } = "member";

    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? LastReadAt { get; set; }

    public bool DoNotDisturb { get; set; }

    public DateTimeOffset? MuteUntil { get; set; }

    public string? MuteReason { get; set; }
}

public sealed class GroupMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GroupId { get; set; }

    public Guid UserId { get; set; }

    public string Text { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public bool IsDeleted { get; set; }
}

// ======================= v8.0：站内邮箱 =======================

/// <summary>站内邮件：发件人/收件人各有一份删除标记；MD3 官方账号（Uid=0）可收可发；不接外网真实邮件。</summary>
public sealed class MailMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? FromUserId { get; set; }

    public string FromAddress { get; set; } = string.Empty;

    public string FromName { get; set; } = string.Empty;

    public Guid? ToUserId { get; set; }

    public string ToAddress { get; set; } = string.Empty;

    public string ToName { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public Guid? ReplyToId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? ReadAt { get; set; }

    public bool SenderDeleted { get; set; }

    public bool RecipientDeleted { get; set; }

    public bool IsSystem { get; set; }
}

// ================= v9.0：成长与玩法 =================

/// <summary>经验发放记录：同一用户 + 同一种类（active / chat / world / support）+ 同一天只发一次。</summary>
public sealed class ExpGrant
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    /// <summary>active（活跃天）/ chat（当日与好友互发 10 条）/ world（当日打开世界 5 分钟）/ support（成为 Support）。</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>UTC+8 日期 yyyy-MM-dd（support 为固定值 "once"）。</summary>
    public string DayKey { get; set; } = string.Empty;

    public int Amount { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>用户已解锁的成就。</summary>
public sealed class UserAchievement
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    /// <summary>成就键（见 GrowthService.AchievementDefs）。</summary>
    public string Key { get; set; } = string.Empty;

    public DateTimeOffset UnlockedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>成就事件计数：click / overlay / theme 等客户端事件累计次数。</summary>
public sealed class AchievementEvent
{
    public Guid UserId { get; set; }

    public string Key { get; set; } = string.Empty;

    public int Count { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

// ================= v9.2：邀请码注册 =================

/// <summary>注册邀请码：一次性使用，注册成功即失效；管理员可批量生成与作废。</summary>
public sealed class InviteCode
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>邀请码（大写，形如 MCHUB-INV-XXXX-XXXX）。</summary>
    public string Code { get; set; } = string.Empty;

    public string Note { get; set; } = string.Empty;

    /// <summary>兑换截止时间；null 表示不限期。</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    /// <summary>使用该邀请码注册的用户。</summary>
    public Guid? UsedByUserId { get; set; }

    public DateTimeOffset? UsedAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public Guid? CreatedByAdminId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}


// ================= v9.3：Hub 协助者申请（A04） =================

/// <summary>「Hub 协助者」成就申请：用户提交 MChub GitHub issue 链接，管理员审核通过后授予成就。</summary>
public sealed class HubClaim
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string IssueUrl { get; set; } = string.Empty;

    public string Note { get; set; } = string.Empty;

    /// <summary>pending / approved / rejected。</summary>
    public string Status { get; set; } = "pending";

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? ReviewedAt { get; set; }

    public Guid? ReviewedByAdminId { get; set; }

    public string? ReviewNote { get; set; }
}

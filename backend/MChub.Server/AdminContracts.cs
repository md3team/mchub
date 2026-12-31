using System.Text.Json.Serialization;

namespace MChub.Server;

// ======================= v7.2 管理员管理站：请求 / 响应 DTO =======================

public sealed record AdminLoginRequest(string? Email, string? Password);

public sealed record AdminUserDto(
    Guid Id,
    string Email,
    string Username,
    int Level,
    int Experience,
    bool IsSupport,
    DateTimeOffset? SupportExpiresAt,
    bool IsBanned,
    DateTimeOffset? BannedUntil,
    string? BanReason,
    bool IsMuted,
    DateTimeOffset? MutedUntil,
    string? MuteReason,
    bool IsDeleted,
    DateTimeOffset? DeletedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt,
    string? RegisterIp,
    bool IsAdmin,
    int FriendCount,
    int ReportCount,
    string? AvatarUrl,
    int Uid = 0,
    string? Nickname = null,
    bool OnlineRestricted = false,
    string? OnlineRestrictedReason = null,
    DateTimeOffset? OnlineRestrictedAt = null,
    string? LastIp = null,
    bool OnlineRestrictedActive = false,
    DateTimeOffset? RulesAcceptedAt = null,
    string? RulesAcceptedVersion = null);

public sealed record AdminUserListResponse(int Total, int Page, int PageSize, List<AdminUserDto> Items);

public sealed record AdminFriendDto(Guid Id, string Username, int Level, bool Online, string Remark, string Tag);

public sealed record AdminUserDetailResponse(
    AdminUserDto User,
    List<AdminFriendDto> Friends,
    List<AdminAuditDto> Audit,
    List<AdminScoreAdjustmentDto> Adjustments,
    List<AdminPunishmentDto>? Punishments = null);

public sealed record AdminPunishmentDto(
    Guid Id,
    Guid UserId,
    string Level,
    string LevelTitle,
    string Reason,
    string? EvidenceText,
    string? EvidenceUrl,
    string Source,
    string SourceLabel,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RevokedAt,
    string? RevokeReason,
    string? AdminName,
    bool Active);

public sealed record AdminAuditDto(
    Guid Id,
    string AdminName,
    string Action,
    string TargetType,
    string TargetId,
    string TargetName,
    string Reason,
    string? Detail,
    DateTimeOffset CreatedAt);

public sealed record AdminActionReasonRequest(string? Reason);

public sealed record AdminDurationActionRequest(string? Reason, int? DurationDays);

public sealed record AdminLevelRequest(int? Level, int? Experience, string? Reason);

public sealed record AdminSupportRequest(bool? Enabled, int? Days, string? Reason);

public sealed record AdminResetPasswordResponse(string Password);

public sealed record AdminReportDto(
    Guid Id,
    Guid ReporterId,
    string ReporterName,
    Guid? TargetUserId,
    string? TargetUsername,
    string Category,
    string Description,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? HandledAt,
    string? HandleNote,
    string? HandledByName,
    Guid? MessageId = null,
    string? MessageKind = null,
    string? MessageText = null,
    Guid? GroupId = null);

public sealed record AdminReportListResponse(int Total, int Page, int PageSize, List<AdminReportDto> Items);

public sealed record AdminReportHandleRequest(
    string? Action,
    string? Note,
    int? BanDays,
    string? BanReason,
    int? MuteDays,
    string? MuteReason,
    bool? DeleteMessage = null);

// ---------- 标语投稿审核 ----------

public sealed record AdminTermSubmissionDto(
    Guid Id,
    Guid UserId,
    string Username,
    string Text,
    string Status,
    string Category,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReviewedAt,
    string? ReviewNote);

public sealed record AdminTermSubmissionListResponse(int Total, int Page, int PageSize, List<AdminTermSubmissionDto> Items);

public sealed record AdminSubmissionApproveRequest(
    string? Text,
    string? Category,
    string? FestivalName,
    string? Tag,
    int? Weight,
    string? Note);

public sealed record AdminSubmissionRejectRequest(string? Note);

// ---------- 联机房间 ----------

public sealed record AdminRoomMemberDto(Guid UserId, string Username, int Level, string AccountMode, DateTimeOffset JoinedAt, bool Online);

public sealed record AdminRoomDto(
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
    DateTimeOffset LastActiveAt,
    bool IsClosed,
    string? ClosedReason,
    DateTimeOffset? ClosedAt,
    List<AdminRoomMemberDto> Members);

public sealed record AdminRoomListResponse(int Total, int Page, int PageSize, List<AdminRoomDto> Items, int ActiveCount, int ClosedCount);

// ---------- 隐藏分 ----------

public sealed record AdminScoreItemDto(
    Guid UserId,
    string Username,
    string Email,
    int Level,
    bool IsSupport,
    int Score,
    int Cap,
    int DeltaTotal,
    bool IsBanned,
    bool IsMuted,
    bool IsDeleted);

public sealed record AdminScoreListResponse(int Total, int Page, int PageSize, List<AdminScoreItemDto> Items);

public sealed record AdminScoreAdjustmentDto(
    Guid Id,
    string AdminName,
    string Mode,
    int OldScore,
    int NewScore,
    int Delta,
    string Reason,
    DateTimeOffset CreatedAt);

public sealed record AdminScoreDetailResponse(
    AdminScoreItemDto User,
    int BaseCap,
    int RecoveryPerDay,
    string? LastRecoveryDate,
    List<object> Deductions,
    List<AdminScoreAdjustmentDto> Adjustments);

public sealed record AdminScoreAdjustRequest(string? Mode, int? Value, string? Reason);

// ---------- Support 兑换码 ----------

public sealed record AdminSupportCodeDto(
    Guid Id,
    string Code,
    string? Note,
    int? SupportDays,
    DateTimeOffset? ExpiresAt,
    Guid? UsedByUserId,
    string? UsedByName,
    DateTimeOffset? UsedAt,
    DateTimeOffset? RevokedAt,
    string CreatedByName,
    DateTimeOffset CreatedAt,
    string State);

public sealed record AdminSupportCodeListResponse(int Total, int Page, int PageSize, List<AdminSupportCodeDto> Items);

public sealed record AdminSupportCodeGenerateRequest(int? Count, int? SupportDays, int? ExpiresInDays, string? Note);

public sealed record AdminSupportCodeGenerateResponse(List<AdminSupportCodeDto> Items);

// ---------- 系统公告 / 通知 ----------

public sealed record AdminAnnouncementDto(Guid Id, string Title, string Body, string CreatedByName, DateTimeOffset CreatedAt);

public sealed record AdminAnnouncementCreateRequest(string? Title, string? Body);

public sealed record AdminAnnouncementListResponse(List<AdminAnnouncementDto> Items);

public sealed record NotificationDto(Guid Id, string Type, string Title, string Body, string? RelatedId, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

public sealed record NotificationListResponse(List<NotificationDto> Items, int Unread);

public sealed record NotificationReadRequest(List<Guid>? Ids);

public sealed record AdminAuditListResponse(int Total, int Page, int PageSize, List<AdminAuditDto> Items);

// ---------- 邀请码（v9.2 注册邀请制） ----------

public sealed record AdminInviteCodeDto(
    Guid Id,
    string Code,
    string Note,
    string State,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? UsedAt,
    Guid? UsedByUserId,
    string? UsedByName,
    DateTimeOffset? RevokedAt,
    DateTimeOffset CreatedAt,
    string CreatedByName);

public sealed record AdminInviteCodeListResponse(int Total, int Page, int PageSize, List<AdminInviteCodeDto> Items);

public sealed record AdminInviteCodeGenerateRequest(int? Count, int? ExpiresInDays, string? Note);

public sealed record AdminInviteCodeGenerateResponse(List<AdminInviteCodeDto> Items);

// ---------- 请求里可选字段为空时兼容 ----------

public static class AdminJson
{
    public static string Clean(string? text, int max) => (text ?? string.Empty).Trim() is var t && t.Length > max ? t[..max] : (text ?? string.Empty).Trim();
}

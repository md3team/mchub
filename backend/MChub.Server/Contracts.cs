using System.Text.Json.Serialization;
using MChub.Server.Data;

namespace MChub.Server;

public sealed record RegisterRequest(string Email, string Username, string Password, string? InviteCode = null);

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshRequest(string RefreshToken);

public sealed record UserDto(
    Guid Id,
    string Email,
    string Username,
    int Level,
    int Experience,
    bool IsSupport,
    string? AvatarUrl,
    DateTimeOffset CreatedAt,
    bool IsAdmin = false,
    int Uid = 0,
    string Nickname = "",
    bool OnlineRestricted = false,
    bool IsMuted = false,
    bool RulesAccepted = false)
{
    public static UserDto From(User user)
        => new(
            user.Id,
            user.Email,
            user.Username,
            user.Level,
            user.Experience,
            MChub.Server.Services.AccountState.IsSupportActive(user, DateTimeOffset.UtcNow),
            string.IsNullOrEmpty(user.AvatarUrl) ? null : user.AvatarUrl,
            user.CreatedAt,
            MChub.Server.Services.AdminConfig.IsAdmin(user),
            user.Uid,
            string.IsNullOrEmpty(user.Nickname) ? user.Username : user.Nickname,
            user.OnlineRestricted,
            MChub.Server.Services.AccountState.IsMutedActive(user, DateTimeOffset.UtcNow),
            user.RulesAcceptedVersion == MChub.Server.Services.LegalContent.Version);
}

public sealed record AuthResponse(string AccessToken, string RefreshToken, UserDto User);

public sealed record FriendDto(
    Guid Id,
    string Username,
    int Level,
    bool Online,
    string Remark,
    string Tag,
    int Uid = 0,
    string Nickname = "",
    string OnlineStatus = "",
    DateTimeOffset? LastSeenAt = null);

public sealed record FriendRequestCreate(string Username);

public sealed record FriendRequestDto(
    Guid Id,
    Guid FromUserId,
    string FromUsername,
    DateTimeOffset CreatedAt,
    string? FromNickname = null,
    int FromUid = 0,
    string? FromAvatarUrl = null);

public sealed record MessageCreate(string Text);

public sealed record MessageDto(Guid Id, Guid FromUserId, string Text, DateTimeOffset SentAt, DateTimeOffset? ReadAt);

public sealed record ReportCreate(Guid? TargetUserId, string Category, string Description);

// ---------- v6 新增 ----------

public sealed record AvatarUploadRequest(string? DataUrl);

public sealed record PasswordChangeRequest(string? CurrentPassword, string? NewPassword);

public sealed record EmailChangeRequest(string? Password, string? NewEmail);

public sealed record SupportRedeemRequest(string? Code);

public sealed record TermSubmissionRequest(string? Text);

public sealed record FriendTagUpdate(string? Tag, string? Remark);

public sealed record BulkDeleteRequest(List<Guid>? UserIds);

public sealed record SettingsDto(
    string Language,
    string ThemeColor,
    string BackgroundId,
    bool ShowTerms,
    bool NewsEmail,
    string VersionIsolation,
    int DownloadSpeedLimitKb,
    double MemoryGb,
    string Signature,
    bool ShowReligionTerms = false);

public sealed record SettingsUpdate(
    string? Language,
    string? ThemeColor,
    string? BackgroundId,
    bool? ShowTerms,
    bool? NewsEmail,
    string? VersionIsolation,
    int? DownloadSpeedLimitKb,
    double? MemoryGb,
    string? Signature,
    bool? ShowReligionTerms = null);

public sealed record TermDto(
    Guid Id,
    string Text,
    string Category,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FestivalName,
    string Tag = "",
    int Weight = 1,
    bool Active = true);

// ---------- v7.0 新增：管理员标语维护 / 离线头像 / 公开个人主页 ----------

public sealed record AdminTermRequest(
    string? Text,
    string? Category,
    string? FestivalName,
    string? Tag,
    int? Weight,
    bool? Active);

public sealed record OfflineAvatarRequest(string? DataUrl);

public sealed record OfflineAvatarDto(string OfflineName, string Url);

public sealed record PublicProfileDto(
    Guid Id,
    string Username,
    int Level,
    int Experience,
    bool IsSupport,
    string? AvatarUrl,
    string Signature,
    DateTimeOffset CreatedAt,
    IReadOnlyList<OfflineAvatarDto> OfflineAvatars,
    int Uid = 0,
    string Nickname = "",
    string OnlineStatus = "",
    DateTimeOffset? LastSeenAt = null);

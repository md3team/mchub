using System.Text.Json.Serialization;
using MChub.Server.Data;

namespace MChub.Server;

public sealed record RegisterRequest(string Email, string Username, string Password);

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshRequest(string RefreshToken);

public sealed record UserDto(Guid Id, string Email, string Username, int Level, int Experience, bool IsSupport, string? AvatarUrl)
{
    public static UserDto From(User user)
        => new(
            user.Id,
            user.Email,
            user.Username,
            user.Level,
            user.Experience,
            user.IsSupport,
            string.IsNullOrEmpty(user.AvatarUrl) ? null : user.AvatarUrl);
}

public sealed record AuthResponse(string AccessToken, string RefreshToken, UserDto User);

public sealed record FriendDto(Guid Id, string Username, int Level, bool Online, string Remark, string Tag);

public sealed record FriendRequestCreate(string Username);

public sealed record FriendRequestDto(Guid Id, Guid FromUserId, string FromUsername, DateTimeOffset CreatedAt);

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
    string Signature);

public sealed record SettingsUpdate(
    string? Language,
    string? ThemeColor,
    string? BackgroundId,
    bool? ShowTerms,
    bool? NewsEmail,
    string? VersionIsolation,
    int? DownloadSpeedLimitKb,
    double? MemoryGb,
    string? Signature);

public sealed record TermDto(
    Guid Id,
    string Text,
    string Category,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FestivalName);

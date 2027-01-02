using Microsoft.EntityFrameworkCore;

namespace MChub.Server.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<FriendRequest> FriendRequests => Set<FriendRequest>();

    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

    public DbSet<Report> Reports => Set<Report>();

    public DbSet<Room> Rooms => Set<Room>();

    public DbSet<RoomMember> RoomMembers => Set<RoomMember>();

    public DbSet<HiddenScore> HiddenScores => Set<HiddenScore>();

    public DbSet<Term> Terms => Set<Term>();

    public DbSet<TermSubmission> TermSubmissions => Set<TermSubmission>();

    public DbSet<FriendSetting> FriendSettings => Set<FriendSetting>();

    public DbSet<UserFavorite> UserFavorites => Set<UserFavorite>();

    public DbSet<OfflineAvatar> OfflineAvatars => Set<OfflineAvatar>();

    // v7.2 管理员管理站
    public DbSet<AdminAuditLog> AdminAuditLogs => Set<AdminAuditLog>();

    public DbSet<HiddenScoreAdjustment> HiddenScoreAdjustments => Set<HiddenScoreAdjustment>();

    public DbSet<SupportCode> SupportCodes => Set<SupportCode>();

    public DbSet<AppNotification> AppNotifications => Set<AppNotification>();

    public DbSet<Announcement> Announcements => Set<Announcement>();

    // v8.0 合规 / 群组 / 站内邮箱
    public DbSet<Punishment> Punishments => Set<Punishment>();

    public DbSet<IpBan> IpBans => Set<IpBan>();

    public DbSet<OverseasStrike> OverseasStrikes => Set<OverseasStrike>();

    public DbSet<ChatGroup> ChatGroups => Set<ChatGroup>();

    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();

    public DbSet<GroupMessage> GroupMessages => Set<GroupMessage>();

    public DbSet<MailMessage> MailMessages => Set<MailMessage>();

    // v9.0：成长与玩法
    public DbSet<ExpGrant> ExpGrants => Set<ExpGrant>();
    public DbSet<UserAchievement> UserAchievements => Set<UserAchievement>();
    public DbSet<AchievementEvent> AchievementEvents => Set<AchievementEvent>();

    // v9.2：邀请码注册
    public DbSet<InviteCode> InviteCodes => Set<InviteCode>();

    // v9.3：Hub 协助者申请（A04）
    public DbSet<HubClaim> HubClaims => Set<HubClaim>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Email).IsUnique();
            entity.HasIndex(u => u.Username).IsUnique();
            entity.Property(u => u.Email).HasMaxLength(256);
            entity.Property(u => u.Username).HasMaxLength(32);
            entity.Property(u => u.AvatarUrl).HasMaxLength(512);
            entity.Property(u => u.RegisterIp).HasMaxLength(64);
            entity.Property(u => u.Nickname).HasMaxLength(32);
            entity.Property(u => u.LastIp).HasMaxLength(64);
            entity.Property(u => u.OnlineRestrictedReason).HasMaxLength(200);
            entity.Property(u => u.RulesAcceptedVersion).HasMaxLength(32);
            entity.Property(u => u.OnlineStatus).HasMaxLength(16);
            entity.HasIndex(u => u.Uid);
        });

        modelBuilder.Entity<HiddenScore>(entity =>
        {
            entity.HasKey(h => h.UserId);
        });

        modelBuilder.Entity<Term>(entity =>
        {
            entity.Property(t => t.Text).HasMaxLength(200);
            entity.Property(t => t.Category).HasMaxLength(16);
            entity.Property(t => t.FestivalName).HasMaxLength(32);
        });

        modelBuilder.Entity<TermSubmission>(entity =>
        {
            entity.HasIndex(s => new { s.UserId, s.CreatedAt });
            entity.Property(s => s.Text).HasMaxLength(200);
            entity.Property(s => s.Status).HasMaxLength(16);
            entity.Property(s => s.Category).HasMaxLength(16);
        });

        modelBuilder.Entity<FriendSetting>(entity =>
        {
            entity.HasKey(s => new { s.UserId, s.FriendUserId });
            entity.Property(s => s.Remark).HasMaxLength(64);
            entity.Property(s => s.Tag).HasMaxLength(16);
        });

        modelBuilder.Entity<UserFavorite>(entity =>
        {
            entity.HasKey(f => f.UserId);
        });

        modelBuilder.Entity<OfflineAvatar>(entity =>
        {
            entity.HasKey(a => new { a.UserId, a.OfflineName });
            entity.Property(a => a.OfflineName).HasMaxLength(32);
            entity.Property(a => a.Url).HasMaxLength(512);
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasIndex(t => t.Token).IsUnique();
            entity.HasIndex(t => t.UserId);
        });

        modelBuilder.Entity<FriendRequest>(entity =>
        {
            entity.HasIndex(r => new { r.FromUserId, r.ToUserId }).IsUnique();
        });

        modelBuilder.Entity<ChatMessage>(entity =>
        {
            entity.HasIndex(m => new { m.FromUserId, m.ToUserId, m.SentAt });
            entity.Property(m => m.Text).HasMaxLength(2000);
        });

        modelBuilder.Entity<Room>(entity =>
        {
            entity.HasIndex(r => r.Mode);
            entity.HasIndex(r => r.OwnerId);
            entity.Property(r => r.Name).HasMaxLength(32);
            entity.Property(r => r.Mode).HasMaxLength(16);
            entity.Property(r => r.GameAddress).HasMaxLength(128);
        });

        modelBuilder.Entity<RoomMember>(entity =>
        {
            entity.HasIndex(m => new { m.RoomId, m.UserId }).IsUnique();
            entity.HasIndex(m => m.UserId);
        });

        modelBuilder.Entity<AdminAuditLog>(entity =>
        {
            entity.HasIndex(a => a.CreatedAt);
            entity.HasIndex(a => new { a.TargetType, a.TargetId });
            entity.Property(a => a.Action).HasMaxLength(64);
            entity.Property(a => a.TargetType).HasMaxLength(32);
            entity.Property(a => a.TargetId).HasMaxLength(64);
            entity.Property(a => a.TargetName).HasMaxLength(64);
            entity.Property(a => a.AdminName).HasMaxLength(32);
            entity.Property(a => a.Reason).HasMaxLength(200);
        });

        modelBuilder.Entity<HiddenScoreAdjustment>(entity =>
        {
            entity.HasIndex(a => a.UserId);
            entity.HasIndex(a => a.CreatedAt);
            entity.Property(a => a.Mode).HasMaxLength(8);
            entity.Property(a => a.Reason).HasMaxLength(200);
            entity.Property(a => a.AdminName).HasMaxLength(32);
        });

        modelBuilder.Entity<SupportCode>(entity =>
        {
            entity.HasIndex(c => c.Code).IsUnique();
            entity.Property(c => c.Code).HasMaxLength(40);
            entity.Property(c => c.Note).HasMaxLength(100);
        });

        modelBuilder.Entity<AppNotification>(entity =>
        {
            entity.HasIndex(n => new { n.UserId, n.CreatedAt });
            entity.Property(n => n.Type).HasMaxLength(16);
            entity.Property(n => n.Title).HasMaxLength(120);
            entity.Property(n => n.RelatedId).HasMaxLength(64);
        });

        modelBuilder.Entity<Announcement>(entity =>
        {
            entity.HasIndex(a => a.CreatedAt);
            entity.Property(a => a.Title).HasMaxLength(120);
            entity.Property(a => a.CreatedByName).HasMaxLength(32);
        });

        modelBuilder.Entity<Punishment>(entity =>
        {
            entity.HasIndex(p => new { p.UserId, p.CreatedAt });
            entity.HasIndex(p => p.Level);
            entity.Property(p => p.Level).HasMaxLength(8);
            entity.Property(p => p.Source).HasMaxLength(16);
            entity.Property(p => p.Reason).HasMaxLength(500);
            entity.Property(p => p.AdminName).HasMaxLength(32);
            entity.Property(p => p.EvidenceUrl).HasMaxLength(512);
        });

        modelBuilder.Entity<IpBan>(entity =>
        {
            entity.HasIndex(b => b.Ip);
            entity.HasIndex(b => b.CreatedAt);
            entity.Property(b => b.Ip).HasMaxLength(64);
            entity.Property(b => b.Source).HasMaxLength(16);
            entity.Property(b => b.Reason).HasMaxLength(500);
            entity.Property(b => b.CreatedByName).HasMaxLength(32);
        });

        modelBuilder.Entity<OverseasStrike>(entity =>
        {
            entity.HasIndex(s => s.Ip).IsUnique();
            entity.Property(s => s.Ip).HasMaxLength(64);
        });

        modelBuilder.Entity<ChatGroup>(entity =>
        {
            entity.HasIndex(g => g.IsPublic);
            entity.HasIndex(g => g.OwnerId);
            entity.Property(g => g.Name).HasMaxLength(40);
            entity.Property(g => g.Description).HasMaxLength(200);
        });

        modelBuilder.Entity<GroupMember>(entity =>
        {
            entity.HasIndex(m => new { m.GroupId, m.UserId }).IsUnique();
            entity.HasIndex(m => m.UserId);
            entity.Property(m => m.Role).HasMaxLength(16);
            entity.Property(m => m.MuteReason).HasMaxLength(200);
        });

        modelBuilder.Entity<GroupMessage>(entity =>
        {
            entity.HasIndex(m => new { m.GroupId, m.CreatedAt });
            entity.Property(m => m.Text).HasMaxLength(2000);
        });

        modelBuilder.Entity<MailMessage>(entity =>
        {
            entity.HasIndex(m => new { m.ToUserId, m.CreatedAt });
            entity.HasIndex(m => new { m.FromUserId, m.CreatedAt });
            entity.HasIndex(m => m.FromAddress);
            entity.HasIndex(m => m.ToAddress);
            entity.Property(m => m.FromAddress).HasMaxLength(128);
            entity.Property(m => m.FromName).HasMaxLength(64);
            entity.Property(m => m.ToAddress).HasMaxLength(128);
            entity.Property(m => m.ToName).HasMaxLength(64);
            entity.Property(m => m.Subject).HasMaxLength(120);
        });

        // v9.0：成长与玩法
        modelBuilder.Entity<ExpGrant>(entity =>
        {
            entity.HasIndex(g => new { g.UserId, g.Kind, g.DayKey }).IsUnique();
            entity.Property(g => g.Kind).HasMaxLength(16);
            entity.Property(g => g.DayKey).HasMaxLength(16);
        });

        modelBuilder.Entity<UserAchievement>(entity =>
        {
            entity.HasIndex(a => new { a.UserId, a.Key }).IsUnique();
            entity.Property(a => a.Key).HasMaxLength(48);
        });

        modelBuilder.Entity<AchievementEvent>(entity =>
        {
            entity.HasKey(e => new { e.UserId, e.Key });
            entity.Property(e => e.Key).HasMaxLength(32);
        });

        // v9.2：邀请码注册
        modelBuilder.Entity<InviteCode>(entity =>
        {
            entity.HasIndex(c => c.Code).IsUnique();
            entity.Property(c => c.Code).HasMaxLength(64);
            entity.Property(c => c.Note).HasMaxLength(100);
        });
    }
}

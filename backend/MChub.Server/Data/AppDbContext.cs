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
    }
}

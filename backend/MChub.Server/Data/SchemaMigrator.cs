using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using MChub.Server.Services;

namespace MChub.Server.Data;

/// <summary>
/// 轻量兼容迁移：EnsureCreated 不会给已存在的旧库加列/加表，
/// 这里按数据库类型补列、补表并写入标语种子；全部容错（失败只记日志，不阻断启动）。
/// </summary>
public static class SchemaMigrator
{
    public static void MigrateAndSeed(AppDbContext db, ILogger? logger = null)
    {
        var provider = db.Database.ProviderName ?? string.Empty;
        try
        {
            if (provider.Contains("Sqlite", StringComparison.OrdinalIgnoreCase))
            {
                MigrateSqlite(db, logger);
            }
            else if (provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase)
                || provider.Contains("PostgreSql", StringComparison.OrdinalIgnoreCase)
                || provider.Contains("Postgres", StringComparison.OrdinalIgnoreCase))
            {
                MigratePostgres(db, logger);
            }
            else
            {
                logger?.LogWarning("未知数据库提供程序 {Provider}，跳过兼容迁移。", provider);
            }
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "数据库兼容迁移执行失败（已忽略，继续启动）。");
        }

        try
        {
            TermSeeder.SeedIfEmpty(db);
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "写入标语种子数据失败（已忽略，继续启动）。");
        }

        try
        {
            TermSeeder.EnsureExtraTerms(db);
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "补充新标语失败（已忽略，继续启动）。");
        }

        MigrateThemeToBlueWhite(db, logger);
    }

    /// <summary>v6.1：一次性把已有用户的主题色迁移为蓝白（用 AppMeta 标记，避免每次启动重置用户新选的主题）。</summary>
    private static void MigrateThemeToBlueWhite(AppDbContext db, ILogger? logger)
    {
        try
        {
            var connection = db.Database.GetDbConnection();
            var shouldClose = connection.State != ConnectionState.Open;
            if (shouldClose)
            {
                connection.Open();
            }

            try
            {
                using (var check = connection.CreateCommand())
                {
                    check.CommandText = "SELECT \"Value\" FROM \"AppMeta\" WHERE \"Key\" = 'ThemeV2Done'";
                    var done = check.ExecuteScalar();
                    if (done is not null)
                    {
                        return;
                    }
                }

                var users = db.Users.ToList();
                var changed = 0;
                foreach (var user in users)
                {
                    if (string.IsNullOrWhiteSpace(user.SettingsJson))
                    {
                        continue;
                    }

                    try
                    {
                        var obj = System.Text.Json.Nodes.JsonNode.Parse(user.SettingsJson) as System.Text.Json.Nodes.JsonObject;
                        if (obj is null)
                        {
                            continue;
                        }

                        if (obj["themeColor"] is System.Text.Json.Nodes.JsonValue tv
                            && tv.TryGetValue<string>(out var cur)
                            && cur != "bluewhite")
                        {
                            obj["themeColor"] = "bluewhite";
                            user.SettingsJson = obj.ToJsonString();
                            changed++;
                        }
                    }
                    catch
                    {
                        // 单条脏数据不影响其他用户
                    }
                }

                if (changed > 0)
                {
                    db.SaveChanges();
                }

                using (var mark = connection.CreateCommand())
                {
                    mark.CommandText = "INSERT INTO \"AppMeta\" (\"Key\", \"Value\") VALUES ('ThemeV2Done', '1')";
                    mark.ExecuteNonQuery();
                }

                logger?.LogInformation("主题色迁移完成：{Changed} 位用户已切换为蓝白。", changed);
            }
            finally
            {
                if (shouldClose)
                {
                    connection.Close();
                }
            }
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "主题色迁移失败（已忽略，继续启动）。");
        }
    }

    private static readonly (string Name, string SqliteSql, string PostgresSql)[] NewUserColumns =
    {
        ("IsSupport",
            "ALTER TABLE \"Users\" ADD COLUMN \"IsSupport\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"IsSupport\" boolean NOT NULL DEFAULT FALSE"),
        ("AvatarUrl",
            "ALTER TABLE \"Users\" ADD COLUMN \"AvatarUrl\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"AvatarUrl\" character varying(512) NULL"),
        ("SettingsJson",
            "ALTER TABLE \"Users\" ADD COLUMN \"SettingsJson\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"SettingsJson\" text NULL"),
        ("RegisterIp",
            "ALTER TABLE \"Users\" ADD COLUMN \"RegisterIp\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"RegisterIp\" character varying(64) NULL"),
        ("LastExpGrantDate",
            "ALTER TABLE \"Users\" ADD COLUMN \"LastExpGrantDate\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"LastExpGrantDate\" character varying(16) NULL"),
        ("TokenVersion",
            "ALTER TABLE \"Users\" ADD COLUMN \"TokenVersion\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"TokenVersion\" integer NOT NULL DEFAULT 0"),
        ("IsBanned",
            "ALTER TABLE \"Users\" ADD COLUMN \"IsBanned\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"IsBanned\" boolean NOT NULL DEFAULT FALSE"),
        ("BannedUntil",
            "ALTER TABLE \"Users\" ADD COLUMN \"BannedUntil\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"BannedUntil\" timestamp with time zone NULL"),
        ("BanReason",
            "ALTER TABLE \"Users\" ADD COLUMN \"BanReason\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"BanReason\" character varying(200) NULL"),
        ("IsMuted",
            "ALTER TABLE \"Users\" ADD COLUMN \"IsMuted\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"IsMuted\" boolean NOT NULL DEFAULT FALSE"),
        ("MutedUntil",
            "ALTER TABLE \"Users\" ADD COLUMN \"MutedUntil\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"MutedUntil\" timestamp with time zone NULL"),
        ("MuteReason",
            "ALTER TABLE \"Users\" ADD COLUMN \"MuteReason\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"MuteReason\" character varying(200) NULL"),
        ("DeletedAt",
            "ALTER TABLE \"Users\" ADD COLUMN \"DeletedAt\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"DeletedAt\" timestamp with time zone NULL"),
        ("SupportExpiresAt",
            "ALTER TABLE \"Users\" ADD COLUMN \"SupportExpiresAt\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"SupportExpiresAt\" timestamp with time zone NULL"),
        // v8.0：UID / 昵称 / 在线限制 / 规则同意 / 最近 IP / 系统账号 / 在线状态
        ("Uid",
            "ALTER TABLE \"Users\" ADD COLUMN \"Uid\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"Uid\" integer NOT NULL DEFAULT 0"),
        ("Nickname",
            "ALTER TABLE \"Users\" ADD COLUMN \"Nickname\" TEXT NOT NULL DEFAULT ''",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"Nickname\" character varying(32) NOT NULL DEFAULT ''"),
        ("NicknameChangedAt",
            "ALTER TABLE \"Users\" ADD COLUMN \"NicknameChangedAt\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"NicknameChangedAt\" timestamp with time zone NULL"),
        ("OnlineRestricted",
            "ALTER TABLE \"Users\" ADD COLUMN \"OnlineRestricted\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"OnlineRestricted\" boolean NOT NULL DEFAULT FALSE"),
        ("OnlineRestrictedAt",
            "ALTER TABLE \"Users\" ADD COLUMN \"OnlineRestrictedAt\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"OnlineRestrictedAt\" timestamp with time zone NULL"),
        ("OnlineRestrictedReason",
            "ALTER TABLE \"Users\" ADD COLUMN \"OnlineRestrictedReason\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"OnlineRestrictedReason\" character varying(200) NULL"),
        ("RulesAcceptedVersion",
            "ALTER TABLE \"Users\" ADD COLUMN \"RulesAcceptedVersion\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"RulesAcceptedVersion\" character varying(32) NULL"),
        ("RulesAcceptedAt",
            "ALTER TABLE \"Users\" ADD COLUMN \"RulesAcceptedAt\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"RulesAcceptedAt\" timestamp with time zone NULL"),
        ("LastIp",
            "ALTER TABLE \"Users\" ADD COLUMN \"LastIp\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"LastIp\" character varying(64) NULL"),
        ("IsSystem",
            "ALTER TABLE \"Users\" ADD COLUMN \"IsSystem\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"IsSystem\" boolean NOT NULL DEFAULT FALSE"),
        ("OnlineStatus",
            "ALTER TABLE \"Users\" ADD COLUMN \"OnlineStatus\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"OnlineStatus\" character varying(16) NULL"),
        ("OnlineStatusAt",
            "ALTER TABLE \"Users\" ADD COLUMN \"OnlineStatusAt\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"OnlineStatusAt\" timestamp with time zone NULL"),
        // v9.0：成长与玩法
        ("GameLaunches",
            "ALTER TABLE \"Users\" ADD COLUMN \"GameLaunches\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"GameLaunches\" integer NOT NULL DEFAULT 0"),
        ("WorldMinutesToday",
            "ALTER TABLE \"Users\" ADD COLUMN \"WorldMinutesToday\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"WorldMinutesToday\" integer NOT NULL DEFAULT 0"),
        ("WorldDateKey",
            "ALTER TABLE \"Users\" ADD COLUMN \"WorldDateKey\" TEXT NULL",
            "ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"WorldDateKey\" character varying(16) NULL"),
    };

    private static readonly (string Name, string SqliteSql, string PostgresSql)[] NewTermColumns =
    {
        ("Tag",
            "ALTER TABLE \"Terms\" ADD COLUMN \"Tag\" TEXT NOT NULL DEFAULT ''",
            "ALTER TABLE \"Terms\" ADD COLUMN IF NOT EXISTS \"Tag\" character varying(16) NOT NULL DEFAULT ''"),
    };

    private static readonly (string Name, string SqliteSql, string PostgresSql)[] NewReportColumns =
    {
        ("HandleNote",
            "ALTER TABLE \"Reports\" ADD COLUMN \"HandleNote\" TEXT NULL",
            "ALTER TABLE \"Reports\" ADD COLUMN IF NOT EXISTS \"HandleNote\" character varying(500) NULL"),
        ("HandledByAdminId",
            "ALTER TABLE \"Reports\" ADD COLUMN \"HandledByAdminId\" TEXT NULL",
            "ALTER TABLE \"Reports\" ADD COLUMN IF NOT EXISTS \"HandledByAdminId\" uuid NULL"),
        ("HandledAt",
            "ALTER TABLE \"Reports\" ADD COLUMN \"HandledAt\" TEXT NULL",
            "ALTER TABLE \"Reports\" ADD COLUMN IF NOT EXISTS \"HandledAt\" timestamp with time zone NULL"),
        // v8.0：消息级举报
        ("MessageId",
            "ALTER TABLE \"Reports\" ADD COLUMN \"MessageId\" TEXT NULL",
            "ALTER TABLE \"Reports\" ADD COLUMN IF NOT EXISTS \"MessageId\" uuid NULL"),
        ("MessageKind",
            "ALTER TABLE \"Reports\" ADD COLUMN \"MessageKind\" TEXT NULL",
            "ALTER TABLE \"Reports\" ADD COLUMN IF NOT EXISTS \"MessageKind\" character varying(16) NULL"),
        ("MessageText",
            "ALTER TABLE \"Reports\" ADD COLUMN \"MessageText\" TEXT NULL",
            "ALTER TABLE \"Reports\" ADD COLUMN IF NOT EXISTS \"MessageText\" text NULL"),
        ("GroupId",
            "ALTER TABLE \"Reports\" ADD COLUMN \"GroupId\" TEXT NULL",
            "ALTER TABLE \"Reports\" ADD COLUMN IF NOT EXISTS \"GroupId\" uuid NULL"),
    };

    private static readonly (string Name, string SqliteSql, string PostgresSql)[] NewRoomColumns =
    {
        ("ClosedReason",
            "ALTER TABLE \"Rooms\" ADD COLUMN \"ClosedReason\" TEXT NULL",
            "ALTER TABLE \"Rooms\" ADD COLUMN IF NOT EXISTS \"ClosedReason\" character varying(200) NULL"),
        ("ClosedByAdminId",
            "ALTER TABLE \"Rooms\" ADD COLUMN \"ClosedByAdminId\" TEXT NULL",
            "ALTER TABLE \"Rooms\" ADD COLUMN IF NOT EXISTS \"ClosedByAdminId\" uuid NULL"),
        ("ClosedAt",
            "ALTER TABLE \"Rooms\" ADD COLUMN \"ClosedAt\" TEXT NULL",
            "ALTER TABLE \"Rooms\" ADD COLUMN IF NOT EXISTS \"ClosedAt\" timestamp with time zone NULL"),
        // v9.0：MChub 隧道（P2P 中转）
        ("LanPort",
            "ALTER TABLE \"Rooms\" ADD COLUMN \"LanPort\" INTEGER NULL",
            "ALTER TABLE \"Rooms\" ADD COLUMN IF NOT EXISTS \"LanPort\" integer NULL"),
        ("TunnelEnabled",
            "ALTER TABLE \"Rooms\" ADD COLUMN \"TunnelEnabled\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Rooms\" ADD COLUMN IF NOT EXISTS \"TunnelEnabled\" boolean NOT NULL DEFAULT FALSE"),
        ("HostSecret",
            "ALTER TABLE \"Rooms\" ADD COLUMN \"HostSecret\" TEXT NULL",
            "ALTER TABLE \"Rooms\" ADD COLUMN IF NOT EXISTS \"HostSecret\" character varying(64) NULL"),
    };

    private static readonly (string Name, string SqliteSql, string PostgresSql)[] NewSubmissionColumns =
    {
        ("ReviewedByAdminId",
            "ALTER TABLE \"TermSubmissions\" ADD COLUMN \"ReviewedByAdminId\" TEXT NULL",
            "ALTER TABLE \"TermSubmissions\" ADD COLUMN IF NOT EXISTS \"ReviewedByAdminId\" uuid NULL"),
        ("ReviewedAt",
            "ALTER TABLE \"TermSubmissions\" ADD COLUMN \"ReviewedAt\" TEXT NULL",
            "ALTER TABLE \"TermSubmissions\" ADD COLUMN IF NOT EXISTS \"ReviewedAt\" timestamp with time zone NULL"),
        ("ReviewNote",
            "ALTER TABLE \"TermSubmissions\" ADD COLUMN \"ReviewNote\" TEXT NULL",
            "ALTER TABLE \"TermSubmissions\" ADD COLUMN IF NOT EXISTS \"ReviewNote\" character varying(200) NULL"),
    };

    private static readonly (string Name, string SqliteSql, string PostgresSql)[] NewChatMessageColumns =
    {
        ("IsDeleted",
            "ALTER TABLE \"ChatMessages\" ADD COLUMN \"IsDeleted\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"ChatMessages\" ADD COLUMN IF NOT EXISTS \"IsDeleted\" boolean NOT NULL DEFAULT FALSE"),
    };

    private static readonly string[] SqliteTables =
    {
        """
        CREATE TABLE IF NOT EXISTS "HiddenScores" (
            "UserId" TEXT NOT NULL CONSTRAINT "PK_HiddenScores" PRIMARY KEY,
            "Score" INTEGER NOT NULL,
            "LastRecoveryDate" TEXT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS "Terms" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_Terms" PRIMARY KEY,
            "Text" TEXT NOT NULL,
            "Category" TEXT NOT NULL,
            "FestivalName" TEXT NULL,
            "Weight" INTEGER NOT NULL,
            "Active" INTEGER NOT NULL,
            "Official" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS "TermSubmissions" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_TermSubmissions" PRIMARY KEY,
            "UserId" TEXT NOT NULL,
            "Text" TEXT NOT NULL,
            "Status" TEXT NOT NULL,
            "Category" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS "FriendSettings" (
            "UserId" TEXT NOT NULL,
            "FriendUserId" TEXT NOT NULL,
            "Remark" TEXT NOT NULL,
            "Tag" TEXT NOT NULL,
            CONSTRAINT "PK_FriendSettings" PRIMARY KEY ("UserId", "FriendUserId")
        )
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_TermSubmissions_UserId_CreatedAt"
            ON "TermSubmissions" ("UserId", "CreatedAt")
        """,
        """
        CREATE TABLE IF NOT EXISTS "AppMeta" (
            "Key" TEXT NOT NULL CONSTRAINT "PK_AppMeta" PRIMARY KEY,
            "Value" TEXT NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS "UserFavorites" (
            "UserId" TEXT NOT NULL CONSTRAINT "PK_UserFavorites" PRIMARY KEY,
            "DataJson" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS "OfflineAvatars" (
            "UserId" TEXT NOT NULL,
            "OfflineName" TEXT NOT NULL,
            "Url" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "PK_OfflineAvatars" PRIMARY KEY ("UserId", "OfflineName")
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS "AdminAuditLogs" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_AdminAuditLogs" PRIMARY KEY,
            "AdminId" TEXT NOT NULL,
            "AdminName" TEXT NOT NULL,
            "Action" TEXT NOT NULL,
            "TargetType" TEXT NOT NULL,
            "TargetId" TEXT NOT NULL,
            "TargetName" TEXT NOT NULL,
            "Reason" TEXT NOT NULL,
            "Detail" TEXT NULL,
            "CreatedAt" TEXT NOT NULL
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_AdminAuditLogs_CreatedAt" ON "AdminAuditLogs" ("CreatedAt")""",
        """CREATE INDEX IF NOT EXISTS "IX_AdminAuditLogs_TargetType_TargetId" ON "AdminAuditLogs" ("TargetType", "TargetId")""",
        """
        CREATE TABLE IF NOT EXISTS "HiddenScoreAdjustments" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_HiddenScoreAdjustments" PRIMARY KEY,
            "UserId" TEXT NOT NULL,
            "AdminId" TEXT NOT NULL,
            "AdminName" TEXT NOT NULL,
            "Mode" TEXT NOT NULL,
            "OldScore" INTEGER NOT NULL,
            "NewScore" INTEGER NOT NULL,
            "Delta" INTEGER NOT NULL,
            "Reason" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_HiddenScoreAdjustments_UserId" ON "HiddenScoreAdjustments" ("UserId")""",
        """CREATE INDEX IF NOT EXISTS "IX_HiddenScoreAdjustments_CreatedAt" ON "HiddenScoreAdjustments" ("CreatedAt")""",
        """
        CREATE TABLE IF NOT EXISTS "SupportCodes" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_SupportCodes" PRIMARY KEY,
            "Code" TEXT NOT NULL,
            "Note" TEXT NULL,
            "SupportDays" INTEGER NULL,
            "ExpiresAt" TEXT NULL,
            "UsedByUserId" TEXT NULL,
            "UsedAt" TEXT NULL,
            "RevokedAt" TEXT NULL,
            "CreatedByAdminId" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL
        )
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_SupportCodes_Code" ON "SupportCodes" ("Code")""",
        """
        CREATE TABLE IF NOT EXISTS "AppNotifications" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_AppNotifications" PRIMARY KEY,
            "UserId" TEXT NOT NULL,
            "Type" TEXT NOT NULL,
            "Title" TEXT NOT NULL,
            "Body" TEXT NOT NULL,
            "RelatedId" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "ReadAt" TEXT NULL
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_AppNotifications_UserId_CreatedAt" ON "AppNotifications" ("UserId", "CreatedAt")""",
        """
        CREATE TABLE IF NOT EXISTS "Announcements" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_Announcements" PRIMARY KEY,
            "Title" TEXT NOT NULL,
            "Body" TEXT NOT NULL,
            "CreatedByAdminId" TEXT NOT NULL,
            "CreatedByName" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_Announcements_CreatedAt" ON "Announcements" ("CreatedAt")""",
        // ---- v8.0：合规 / 群组 / 站内邮箱 ----
        """
        CREATE TABLE IF NOT EXISTS "Punishments" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_Punishments" PRIMARY KEY,
            "UserId" TEXT NOT NULL,
            "Level" TEXT NOT NULL,
            "Reason" TEXT NOT NULL,
            "EvidenceText" TEXT NULL,
            "EvidenceUrl" TEXT NULL,
            "Source" TEXT NOT NULL,
            "AdminId" TEXT NULL,
            "AdminName" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "ExpiresAt" TEXT NULL,
            "RevokedAt" TEXT NULL,
            "RevokedByAdminId" TEXT NULL,
            "RevokeReason" TEXT NULL
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_Punishments_UserId_CreatedAt" ON "Punishments" ("UserId", "CreatedAt")""",
        """CREATE INDEX IF NOT EXISTS "IX_Punishments_Level" ON "Punishments" ("Level")""",
        """
        CREATE TABLE IF NOT EXISTS "IpBans" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_IpBans" PRIMARY KEY,
            "Ip" TEXT NOT NULL,
            "Reason" TEXT NOT NULL,
            "Source" TEXT NOT NULL,
            "IsPermanent" INTEGER NOT NULL,
            "ExpiresAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "CreatedByAdminId" TEXT NULL,
            "CreatedByName" TEXT NULL,
            "LiftedAt" TEXT NULL,
            "LiftReason" TEXT NULL
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_IpBans_Ip" ON "IpBans" ("Ip")""",
        """CREATE INDEX IF NOT EXISTS "IX_IpBans_CreatedAt" ON "IpBans" ("CreatedAt")""",
        """
        CREATE TABLE IF NOT EXISTS "OverseasStrikes" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_OverseasStrikes" PRIMARY KEY,
            "Ip" TEXT NOT NULL,
            "Strikes" INTEGER NOT NULL,
            "LastUserId" TEXT NULL,
            "FirstAt" TEXT NOT NULL,
            "LastAt" TEXT NOT NULL,
            "LastCountedAt" TEXT NULL
        )
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_OverseasStrikes_Ip" ON "OverseasStrikes" ("Ip")""",
        """
        CREATE TABLE IF NOT EXISTS "ChatGroups" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ChatGroups" PRIMARY KEY,
            "Name" TEXT NOT NULL,
            "Description" TEXT NOT NULL,
            "OwnerId" TEXT NOT NULL,
            "IsPublic" INTEGER NOT NULL,
            "IsPlaza" INTEGER NOT NULL,
            "MaxMembers" INTEGER NOT NULL,
            "Announcement" TEXT NULL,
            "AnnouncementUpdatedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_ChatGroups_IsPublic" ON "ChatGroups" ("IsPublic")""",
        """CREATE INDEX IF NOT EXISTS "IX_ChatGroups_OwnerId" ON "ChatGroups" ("OwnerId")""",
        """
        CREATE TABLE IF NOT EXISTS "GroupMembers" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GroupMembers" PRIMARY KEY,
            "GroupId" TEXT NOT NULL,
            "UserId" TEXT NOT NULL,
            "Role" TEXT NOT NULL,
            "JoinedAt" TEXT NOT NULL,
            "LastReadAt" TEXT NULL,
            "DoNotDisturb" INTEGER NOT NULL,
            "MuteUntil" TEXT NULL,
            "MuteReason" TEXT NULL
        )
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_GroupMembers_GroupId_UserId" ON "GroupMembers" ("GroupId", "UserId")""",
        """CREATE INDEX IF NOT EXISTS "IX_GroupMembers_UserId" ON "GroupMembers" ("UserId")""",
        """
        CREATE TABLE IF NOT EXISTS "GroupMessages" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GroupMessages" PRIMARY KEY,
            "GroupId" TEXT NOT NULL,
            "UserId" TEXT NOT NULL,
            "Text" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "IsDeleted" INTEGER NOT NULL
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_GroupMessages_GroupId_CreatedAt" ON "GroupMessages" ("GroupId", "CreatedAt")""",
        """
        CREATE TABLE IF NOT EXISTS "MailMessages" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_MailMessages" PRIMARY KEY,
            "FromUserId" TEXT NULL,
            "FromAddress" TEXT NOT NULL,
            "FromName" TEXT NOT NULL,
            "ToUserId" TEXT NULL,
            "ToAddress" TEXT NOT NULL,
            "ToName" TEXT NOT NULL,
            "Subject" TEXT NOT NULL,
            "Body" TEXT NOT NULL,
            "ReplyToId" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "ReadAt" TEXT NULL,
            "SenderDeleted" INTEGER NOT NULL,
            "RecipientDeleted" INTEGER NOT NULL,
            "IsSystem" INTEGER NOT NULL
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_MailMessages_ToUserId_CreatedAt" ON "MailMessages" ("ToUserId", "CreatedAt")""",
        """CREATE INDEX IF NOT EXISTS "IX_MailMessages_FromUserId_CreatedAt" ON "MailMessages" ("FromUserId", "CreatedAt")""",
        """CREATE INDEX IF NOT EXISTS "IX_MailMessages_FromAddress" ON "MailMessages" ("FromAddress")""",
        """CREATE INDEX IF NOT EXISTS "IX_MailMessages_ToAddress" ON "MailMessages" ("ToAddress")""",
        // v9.0：成长与玩法
        """
        CREATE TABLE IF NOT EXISTS "ExpGrants" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ExpGrants" PRIMARY KEY,
            "UserId" TEXT NOT NULL,
            "Kind" TEXT NOT NULL,
            "DayKey" TEXT NOT NULL,
            "Amount" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL
        )
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ExpGrants_UserId_Kind_DayKey" ON "ExpGrants" ("UserId", "Kind", "DayKey")""",
        """
        CREATE TABLE IF NOT EXISTS "UserAchievements" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_UserAchievements" PRIMARY KEY,
            "UserId" TEXT NOT NULL,
            "Key" TEXT NOT NULL,
            "UnlockedAt" TEXT NOT NULL
        )
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_UserAchievements_UserId_Key" ON "UserAchievements" ("UserId", "Key")""",
        """
        CREATE TABLE IF NOT EXISTS "AchievementEvents" (
            "UserId" TEXT NOT NULL,
            "Key" TEXT NOT NULL,
            "Count" INTEGER NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "PK_AchievementEvents" PRIMARY KEY ("UserId", "Key")
        )
        """,
        // v9.2：邀请码注册
        """
        CREATE TABLE IF NOT EXISTS "InviteCodes" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_InviteCodes" PRIMARY KEY,
            "Code" TEXT NOT NULL,
            "Note" TEXT NOT NULL,
            "ExpiresAt" TEXT NULL,
            "UsedByUserId" TEXT NULL,
            "UsedAt" TEXT NULL,
            "RevokedAt" TEXT NULL,
            "CreatedByAdminId" TEXT NULL,
            "CreatedAt" TEXT NOT NULL
        )
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_InviteCodes_Code" ON "InviteCodes" ("Code")""",
        // v9.3：Hub 协助者申请（A04）
        """
        CREATE TABLE IF NOT EXISTS "HubClaims" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_HubClaims" PRIMARY KEY,
            "UserId" TEXT NOT NULL,
            "IssueUrl" TEXT NOT NULL,
            "Note" TEXT NOT NULL,
            "Status" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "ReviewedAt" TEXT NULL,
            "ReviewedByAdminId" TEXT NULL,
            "ReviewNote" TEXT NULL
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_HubClaims_UserId" ON "HubClaims" ("UserId")""",
        """CREATE INDEX IF NOT EXISTS "IX_HubClaims_Status" ON "HubClaims" ("Status")""",
    };

    private static readonly string[] PostgresTables =
    {
        """
        CREATE TABLE IF NOT EXISTS "HiddenScores" (
            "UserId" uuid NOT NULL,
            "Score" integer NOT NULL,
            "LastRecoveryDate" date NULL,
            CONSTRAINT "PK_HiddenScores" PRIMARY KEY ("UserId")
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS "Terms" (
            "Id" uuid NOT NULL,
            "Text" character varying(200) NOT NULL,
            "Category" character varying(16) NOT NULL,
            "FestivalName" character varying(32) NULL,
            "Weight" integer NOT NULL,
            "Active" boolean NOT NULL,
            "Official" boolean NOT NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_Terms" PRIMARY KEY ("Id")
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS "TermSubmissions" (
            "Id" uuid NOT NULL,
            "UserId" uuid NOT NULL,
            "Text" character varying(200) NOT NULL,
            "Status" character varying(16) NOT NULL,
            "Category" character varying(16) NOT NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_TermSubmissions" PRIMARY KEY ("Id")
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS "FriendSettings" (
            "UserId" uuid NOT NULL,
            "FriendUserId" uuid NOT NULL,
            "Remark" character varying(64) NOT NULL,
            "Tag" character varying(16) NOT NULL,
            CONSTRAINT "PK_FriendSettings" PRIMARY KEY ("UserId", "FriendUserId")
        )
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_TermSubmissions_UserId_CreatedAt"
            ON "TermSubmissions" ("UserId", "CreatedAt")
        """,
        """
        CREATE TABLE IF NOT EXISTS "AppMeta" (
            "Key" character varying(64) NOT NULL,
            "Value" character varying(512) NOT NULL,
            CONSTRAINT "PK_AppMeta" PRIMARY KEY ("Key")
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS "UserFavorites" (
            "UserId" uuid NOT NULL,
            "DataJson" text NOT NULL,
            "UpdatedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_UserFavorites" PRIMARY KEY ("UserId")
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS "OfflineAvatars" (
            "UserId" uuid NOT NULL,
            "OfflineName" character varying(32) NOT NULL,
            "Url" character varying(512) NOT NULL,
            "UpdatedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_OfflineAvatars" PRIMARY KEY ("UserId", "OfflineName")
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS "AdminAuditLogs" (
            "Id" uuid NOT NULL,
            "AdminId" uuid NOT NULL,
            "AdminName" character varying(32) NOT NULL,
            "Action" character varying(64) NOT NULL,
            "TargetType" character varying(32) NOT NULL,
            "TargetId" character varying(64) NOT NULL,
            "TargetName" character varying(64) NOT NULL,
            "Reason" character varying(200) NOT NULL,
            "Detail" text NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_AdminAuditLogs" PRIMARY KEY ("Id")
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_AdminAuditLogs_CreatedAt" ON "AdminAuditLogs" ("CreatedAt")""",
        """CREATE INDEX IF NOT EXISTS "IX_AdminAuditLogs_TargetType_TargetId" ON "AdminAuditLogs" ("TargetType", "TargetId")""",
        """
        CREATE TABLE IF NOT EXISTS "HiddenScoreAdjustments" (
            "Id" uuid NOT NULL,
            "UserId" uuid NOT NULL,
            "AdminId" uuid NOT NULL,
            "AdminName" character varying(32) NOT NULL,
            "Mode" character varying(8) NOT NULL,
            "OldScore" integer NOT NULL,
            "NewScore" integer NOT NULL,
            "Delta" integer NOT NULL,
            "Reason" character varying(200) NOT NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_HiddenScoreAdjustments" PRIMARY KEY ("Id")
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_HiddenScoreAdjustments_UserId" ON "HiddenScoreAdjustments" ("UserId")""",
        """CREATE INDEX IF NOT EXISTS "IX_HiddenScoreAdjustments_CreatedAt" ON "HiddenScoreAdjustments" ("CreatedAt")""",
        """
        CREATE TABLE IF NOT EXISTS "SupportCodes" (
            "Id" uuid NOT NULL,
            "Code" character varying(40) NOT NULL,
            "Note" character varying(100) NULL,
            "SupportDays" integer NULL,
            "ExpiresAt" timestamp with time zone NULL,
            "UsedByUserId" uuid NULL,
            "UsedAt" timestamp with time zone NULL,
            "RevokedAt" timestamp with time zone NULL,
            "CreatedByAdminId" uuid NOT NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_SupportCodes" PRIMARY KEY ("Id")
        )
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_SupportCodes_Code" ON "SupportCodes" ("Code")""",
        """
        CREATE TABLE IF NOT EXISTS "AppNotifications" (
            "Id" uuid NOT NULL,
            "UserId" uuid NOT NULL,
            "Type" character varying(16) NOT NULL,
            "Title" character varying(120) NOT NULL,
            "Body" text NOT NULL,
            "RelatedId" character varying(64) NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            "ReadAt" timestamp with time zone NULL,
            CONSTRAINT "PK_AppNotifications" PRIMARY KEY ("Id")
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_AppNotifications_UserId_CreatedAt" ON "AppNotifications" ("UserId", "CreatedAt")""",
        """
        CREATE TABLE IF NOT EXISTS "Announcements" (
            "Id" uuid NOT NULL,
            "Title" character varying(120) NOT NULL,
            "Body" text NOT NULL,
            "CreatedByAdminId" uuid NOT NULL,
            "CreatedByName" character varying(32) NOT NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_Announcements" PRIMARY KEY ("Id")
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_Announcements_CreatedAt" ON "Announcements" ("CreatedAt")""",
        // ---- v8.0：合规 / 群组 / 站内邮箱 ----
        """
        CREATE TABLE IF NOT EXISTS "Punishments" (
            "Id" uuid NOT NULL,
            "UserId" uuid NOT NULL,
            "Level" character varying(8) NOT NULL,
            "Reason" character varying(500) NOT NULL,
            "EvidenceText" text NULL,
            "EvidenceUrl" character varying(512) NULL,
            "Source" character varying(16) NOT NULL,
            "AdminId" uuid NULL,
            "AdminName" character varying(32) NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            "ExpiresAt" timestamp with time zone NULL,
            "RevokedAt" timestamp with time zone NULL,
            "RevokedByAdminId" uuid NULL,
            "RevokeReason" text NULL,
            CONSTRAINT "PK_Punishments" PRIMARY KEY ("Id")
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_Punishments_UserId_CreatedAt" ON "Punishments" ("UserId", "CreatedAt")""",
        """CREATE INDEX IF NOT EXISTS "IX_Punishments_Level" ON "Punishments" ("Level")""",
        """
        CREATE TABLE IF NOT EXISTS "IpBans" (
            "Id" uuid NOT NULL,
            "Ip" character varying(64) NOT NULL,
            "Reason" character varying(500) NOT NULL,
            "Source" character varying(16) NOT NULL,
            "IsPermanent" boolean NOT NULL,
            "ExpiresAt" timestamp with time zone NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            "CreatedByAdminId" uuid NULL,
            "CreatedByName" character varying(32) NULL,
            "LiftedAt" timestamp with time zone NULL,
            "LiftReason" text NULL,
            CONSTRAINT "PK_IpBans" PRIMARY KEY ("Id")
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_IpBans_Ip" ON "IpBans" ("Ip")""",
        """CREATE INDEX IF NOT EXISTS "IX_IpBans_CreatedAt" ON "IpBans" ("CreatedAt")""",
        """
        CREATE TABLE IF NOT EXISTS "OverseasStrikes" (
            "Id" uuid NOT NULL,
            "Ip" character varying(64) NOT NULL,
            "Strikes" integer NOT NULL,
            "LastUserId" uuid NULL,
            "FirstAt" timestamp with time zone NOT NULL,
            "LastAt" timestamp with time zone NOT NULL,
            "LastCountedAt" timestamp with time zone NULL,
            CONSTRAINT "PK_OverseasStrikes" PRIMARY KEY ("Id")
        )
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_OverseasStrikes_Ip" ON "OverseasStrikes" ("Ip")""",
        """
        CREATE TABLE IF NOT EXISTS "ChatGroups" (
            "Id" uuid NOT NULL,
            "Name" character varying(40) NOT NULL,
            "Description" character varying(200) NOT NULL,
            "OwnerId" uuid NOT NULL,
            "IsPublic" boolean NOT NULL,
            "IsPlaza" boolean NOT NULL,
            "MaxMembers" integer NOT NULL,
            "Announcement" text NULL,
            "AnnouncementUpdatedAt" timestamp with time zone NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_ChatGroups" PRIMARY KEY ("Id")
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_ChatGroups_IsPublic" ON "ChatGroups" ("IsPublic")""",
        """CREATE INDEX IF NOT EXISTS "IX_ChatGroups_OwnerId" ON "ChatGroups" ("OwnerId")""",
        """
        CREATE TABLE IF NOT EXISTS "GroupMembers" (
            "Id" uuid NOT NULL,
            "GroupId" uuid NOT NULL,
            "UserId" uuid NOT NULL,
            "Role" character varying(16) NOT NULL,
            "JoinedAt" timestamp with time zone NOT NULL,
            "LastReadAt" timestamp with time zone NULL,
            "DoNotDisturb" boolean NOT NULL,
            "MuteUntil" timestamp with time zone NULL,
            "MuteReason" character varying(200) NULL,
            CONSTRAINT "PK_GroupMembers" PRIMARY KEY ("Id")
        )
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_GroupMembers_GroupId_UserId" ON "GroupMembers" ("GroupId", "UserId")""",
        """CREATE INDEX IF NOT EXISTS "IX_GroupMembers_UserId" ON "GroupMembers" ("UserId")""",
        """
        CREATE TABLE IF NOT EXISTS "GroupMessages" (
            "Id" uuid NOT NULL,
            "GroupId" uuid NOT NULL,
            "UserId" uuid NOT NULL,
            "Text" character varying(2000) NOT NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            "IsDeleted" boolean NOT NULL,
            CONSTRAINT "PK_GroupMessages" PRIMARY KEY ("Id")
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_GroupMessages_GroupId_CreatedAt" ON "GroupMessages" ("GroupId", "CreatedAt")""",
        """
        CREATE TABLE IF NOT EXISTS "MailMessages" (
            "Id" uuid NOT NULL,
            "FromUserId" uuid NULL,
            "FromAddress" character varying(128) NOT NULL,
            "FromName" character varying(64) NOT NULL,
            "ToUserId" uuid NULL,
            "ToAddress" character varying(128) NOT NULL,
            "ToName" character varying(64) NOT NULL,
            "Subject" character varying(120) NOT NULL,
            "Body" text NOT NULL,
            "ReplyToId" uuid NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            "ReadAt" timestamp with time zone NULL,
            "SenderDeleted" boolean NOT NULL,
            "RecipientDeleted" boolean NOT NULL,
            "IsSystem" boolean NOT NULL,
            CONSTRAINT "PK_MailMessages" PRIMARY KEY ("Id")
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_MailMessages_ToUserId_CreatedAt" ON "MailMessages" ("ToUserId", "CreatedAt")""",
        """CREATE INDEX IF NOT EXISTS "IX_MailMessages_FromUserId_CreatedAt" ON "MailMessages" ("FromUserId", "CreatedAt")""",
        """CREATE INDEX IF NOT EXISTS "IX_MailMessages_FromAddress" ON "MailMessages" ("FromAddress")""",
        """CREATE INDEX IF NOT EXISTS "IX_MailMessages_ToAddress" ON "MailMessages" ("ToAddress")""",
        // v9.0：成长与玩法
        """
        CREATE TABLE IF NOT EXISTS "ExpGrants" (
            "Id" uuid NOT NULL,
            "UserId" uuid NOT NULL,
            "Kind" character varying(16) NOT NULL,
            "DayKey" character varying(16) NOT NULL,
            "Amount" integer NOT NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_ExpGrants" PRIMARY KEY ("Id")
        )
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ExpGrants_UserId_Kind_DayKey" ON "ExpGrants" ("UserId", "Kind", "DayKey")""",
        """
        CREATE TABLE IF NOT EXISTS "UserAchievements" (
            "Id" uuid NOT NULL,
            "UserId" uuid NOT NULL,
            "Key" character varying(48) NOT NULL,
            "UnlockedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_UserAchievements" PRIMARY KEY ("Id")
        )
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_UserAchievements_UserId_Key" ON "UserAchievements" ("UserId", "Key")""",
        """
        CREATE TABLE IF NOT EXISTS "AchievementEvents" (
            "UserId" uuid NOT NULL,
            "Key" character varying(32) NOT NULL,
            "Count" integer NOT NULL,
            "UpdatedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_AchievementEvents" PRIMARY KEY ("UserId", "Key")
        )
        """,
        // v9.2：邀请码注册
        """
        CREATE TABLE IF NOT EXISTS "InviteCodes" (
            "Id" uuid NOT NULL,
            "Code" character varying(64) NOT NULL,
            "Note" character varying(100) NOT NULL,
            "ExpiresAt" timestamp with time zone NULL,
            "UsedByUserId" uuid NULL,
            "UsedAt" timestamp with time zone NULL,
            "RevokedAt" timestamp with time zone NULL,
            "CreatedByAdminId" uuid NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_InviteCodes" PRIMARY KEY ("Id")
        )
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_InviteCodes_Code" ON "InviteCodes" ("Code")""",
        // v9.3：Hub 协助者申请（A04）
        """
        CREATE TABLE IF NOT EXISTS "HubClaims" (
            "Id" uuid NOT NULL,
            "UserId" uuid NOT NULL,
            "IssueUrl" character varying(300) NOT NULL,
            "Note" character varying(200) NOT NULL,
            "Status" character varying(16) NOT NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            "ReviewedAt" timestamp with time zone NULL,
            "ReviewedByAdminId" uuid NULL,
            "ReviewNote" character varying(200) NULL,
            CONSTRAINT "PK_HubClaims" PRIMARY KEY ("Id")
        )
        """,
        """CREATE INDEX IF NOT EXISTS "IX_HubClaims_UserId" ON "HubClaims" ("UserId")""",
        """CREATE INDEX IF NOT EXISTS "IX_HubClaims_Status" ON "HubClaims" ("Status")""",
    };

    private static void MigrateSqlite(AppDbContext db, ILogger? logger)
    {
        var existing = GetSqliteColumns(db, "Users", logger);
        foreach (var column in NewUserColumns)
        {
            if (existing.Contains(column.Name))
            {
                continue;
            }

            ExecuteRaw(db, column.SqliteSql, "SQLite", logger);
        }

        var existingTermColumns = GetSqliteColumns(db, "Terms", logger);
        foreach (var column in NewTermColumns)
        {
            if (existingTermColumns.Contains(column.Name))
            {
                continue;
            }

            ExecuteRaw(db, column.SqliteSql, "SQLite", logger);
        }

        MigrateSqliteColumns(db, "Reports", NewReportColumns, logger);
        MigrateSqliteColumns(db, "Rooms", NewRoomColumns, logger);
        MigrateSqliteColumns(db, "TermSubmissions", NewSubmissionColumns, logger);
        MigrateSqliteColumns(db, "ChatMessages", NewChatMessageColumns, logger);

        foreach (var sql in SqliteTables)
        {
            ExecuteRaw(db, sql, "SQLite", logger);
        }

        BackfillV8(db, logger);
    }

    private static void MigratePostgres(AppDbContext db, ILogger? logger)
    {
        foreach (var column in NewUserColumns)
        {
            ExecuteRaw(db, column.PostgresSql, "PostgreSQL", logger);
        }

        foreach (var column in NewTermColumns)
        {
            ExecuteRaw(db, column.PostgresSql, "PostgreSQL", logger);
        }

        foreach (var column in NewReportColumns)
        {
            ExecuteRaw(db, column.PostgresSql, "PostgreSQL", logger);
        }

        foreach (var column in NewRoomColumns)
        {
            ExecuteRaw(db, column.PostgresSql, "PostgreSQL", logger);
        }

        foreach (var column in NewSubmissionColumns)
        {
            ExecuteRaw(db, column.PostgresSql, "PostgreSQL", logger);
        }

        foreach (var column in NewChatMessageColumns)
        {
            ExecuteRaw(db, column.PostgresSql, "PostgreSQL", logger);
        }

        foreach (var sql in PostgresTables)
        {
            ExecuteRaw(db, sql, "PostgreSQL", logger);
        }

        BackfillV8(db, logger);
    }

    /// <summary>v8.0 数据回填：补齐 Uid / Nickname / LastIp，创建 MD3官方 系统账号与交友广场大群并让所有玩家入群（幂等）。</summary>
    private static void BackfillV8(AppDbContext db, ILogger? logger)
    {
        try
        {
            var changed = false;

            // 1) 旧用户 Uid 从 1 起按注册时间补齐；昵称默认=用户名；LastIp 默认=注册 IP
            // SQLite 不支持 DateTimeOffset 的 ORDER BY：先取回内存再排序。
            var unassigned = db.Users.Where(u => u.Uid == 0 && !u.IsSystem).ToList().OrderBy(u => u.CreatedAt).ToList();
            if (unassigned.Count > 0)
            {
                // EF Core + SQLite 不翻译 DefaultIfEmpty(0).Max()：用可空 Max() 再兜底。
                var maxUid = db.Users.Select(u => (int?)u.Uid).Max() ?? 0;
                foreach (var u in unassigned)
                {
                    u.Uid = ++maxUid;
                    if (string.IsNullOrWhiteSpace(u.Nickname)) u.Nickname = u.Username;
                    if (string.IsNullOrWhiteSpace(u.LastIp)) u.LastIp = u.RegisterIp;
                    changed = true;
                }
            }
            foreach (var u in db.Users.Where(u => u.Nickname == "" && !u.IsSystem).ToList())
            {
                u.Nickname = u.Username;
                changed = true;
            }

            // 2) MD3官方 系统账号
            var official = db.Users.FirstOrDefault(u => u.IsSystem && u.Username == OfficialAccount.Username);
            if (official is null)
            {
                official = new User
                {
                    Email = OfficialAccount.Email,
                    Username = OfficialAccount.Username,
                    Nickname = OfficialAccount.DisplayName,
                    PasswordHash = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
                    PasswordSalt = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
                    Uid = 0,
                    IsSystem = true,
                    CreatedAt = DateTimeOffset.UtcNow,
                    LastSeenAt = DateTimeOffset.UtcNow,
                };
                db.Users.Add(official);
                db.SaveChanges();
                changed = true;
            }
            else if (string.IsNullOrWhiteSpace(official.Nickname))
            {
                official.Nickname = OfficialAccount.DisplayName;
                changed = true;
            }

            // 3) 交友广场大群 + 全员入群（默认免打扰）
            var plaza = db.ChatGroups.FirstOrDefault(g => g.IsPlaza);
            if (plaza is null)
            {
                plaza = new ChatGroup
                {
                    Name = OfficialAccount.PlazaName,
                    Description = "MChub 交友广场大群，所有玩家默认加入（默认免打扰）。",
                    OwnerId = official.Id,
                    IsPublic = true,
                    IsPlaza = true,
                    MaxMembers = 1000000,
                    CreatedAt = DateTimeOffset.UtcNow,
                };
                db.ChatGroups.Add(plaza);
                db.SaveChanges();
            }

            var memberIds = db.GroupMembers.Where(m => m.GroupId == plaza.Id).Select(m => m.UserId).ToHashSet();
            var userIds = db.Users.Where(u => !u.IsSystem).Select(u => u.Id).ToList();
            var added = 0;
            // 群主（官方账号）作为 owner 成员
            if (!memberIds.Contains(official.Id))
            {
                db.GroupMembers.Add(new GroupMember
                {
                    GroupId = plaza.Id,
                    UserId = official.Id,
                    Role = "owner",
                    JoinedAt = DateTimeOffset.UtcNow,
                    DoNotDisturb = true,
                });
                added++;
            }
            foreach (var uid in userIds)
            {
                if (memberIds.Contains(uid)) continue;
                db.GroupMembers.Add(new GroupMember
                {
                    GroupId = plaza.Id,
                    UserId = uid,
                    Role = "member",
                    JoinedAt = DateTimeOffset.UtcNow,
                    DoNotDisturb = true,
                });
                added++;
            }

            if (changed || added > 0)
            {
                db.SaveChanges();
                logger?.LogInformation("v8.0 回填完成：Uid/昵称补齐 {Changed} 项，交友广场新增成员 {Added}。", changed, added);
            }
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "v8.0 回填失败（已忽略，继续启动）。");
        }
    }

    private static void MigrateSqliteColumns(
        AppDbContext db,
        string table,
        (string Name, string SqliteSql, string PostgresSql)[] columns,
        ILogger? logger)
    {
        var existing = GetSqliteColumns(db, table, logger);
        foreach (var column in columns)
        {
            if (existing.Contains(column.Name))
            {
                continue;
            }

            ExecuteRaw(db, column.SqliteSql, "SQLite", logger);
        }
    }

    private static HashSet<string> GetSqliteColumns(AppDbContext db, string table, ILogger? logger)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var connection = db.Database.GetDbConnection();
            var shouldClose = connection.State != ConnectionState.Open;
            if (shouldClose)
            {
                connection.Open();
            }

            try
            {
                using var command = connection.CreateCommand();
                command.CommandText = $"PRAGMA table_info(\"{table}\")";
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    // PRAGMA table_info 的第 2 列（下标 1）是列名
                    columns.Add(reader.GetString(1));
                }
            }
            finally
            {
                if (shouldClose)
                {
                    connection.Close();
                }
            }
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "读取 SQLite 表 {Table} 的列信息失败。", table);
        }

        return columns;
    }

    private static void ExecuteRaw(AppDbContext db, string sql, string providerLabel, ILogger? logger)
    {
        try
        {
            db.Database.ExecuteSqlRaw(sql);
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "{Provider} 迁移语句执行失败（已忽略）：{Sql}", providerLabel, sql);
        }
    }
}

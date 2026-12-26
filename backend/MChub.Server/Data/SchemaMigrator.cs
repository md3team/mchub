using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;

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

        foreach (var sql in SqliteTables)
        {
            ExecuteRaw(db, sql, "SQLite", logger);
        }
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

        foreach (var sql in PostgresTables)
        {
            ExecuteRaw(db, sql, "PostgreSQL", logger);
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

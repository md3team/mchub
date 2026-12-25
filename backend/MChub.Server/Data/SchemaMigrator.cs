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
    };

    private static readonly (string Name, string SqliteSql, string PostgresSql)[] NewTermColumns =
    {
        ("Tag",
            "ALTER TABLE \"Terms\" ADD COLUMN \"Tag\" TEXT NOT NULL DEFAULT ''",
            "ALTER TABLE \"Terms\" ADD COLUMN IF NOT EXISTS \"Tag\" character varying(16) NOT NULL DEFAULT ''"),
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

        foreach (var sql in PostgresTables)
        {
            ExecuteRaw(db, sql, "PostgreSQL", logger);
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

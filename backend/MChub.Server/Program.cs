using MChub.Server.Auth;
using MChub.Server.Data;
using MChub.Server.Endpoints;
using MChub.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using System.Net;
using System.Security.Cryptography.X509Certificates;

var builder = WebApplication.CreateBuilder(args);

var connection = builder.Configuration.GetConnectionString("Default") ?? "Data Source=mchub.db";
builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (connection.Contains("Host=", StringComparison.OrdinalIgnoreCase)
        || connection.Contains("Server=", StringComparison.OrdinalIgnoreCase))
    {
        options.UseNpgsql(connection);
    }
    else
    {
        options.UseSqlite(connection);
    }
});

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddSingleton<JwtService>();

// v9.0：MChub 隧道（P2P 中转）配置与中继服务
var tunnelOptions = new TunnelOptions
{
    Port = builder.Configuration.GetValue<int?>("Tunnel:Port") ?? 8101,
    PublicHost = builder.Configuration["Tunnel:PublicHost"] ?? "189.24.77.6",
    LocalJoinPort = builder.Configuration.GetValue<int?>("Tunnel:LocalJoinPort") ?? 25566,
};
TunnelRuntime.Options = tunnelOptions;
TunnelRuntime.Registry = new TunnelRegistry();
builder.Services.AddSingleton(tunnelOptions);
builder.Services.AddSingleton(TunnelRuntime.Registry);
builder.Services.AddHostedService<TunnelRelayService>();

// Modrinth 代理用的命名 HttpClient（BaseUrl / User-Agent 来自 appsettings）
var modrinthBaseUrl = (builder.Configuration["Modrinth:BaseUrl"] ?? "https://api.modrinth.com/v2").TrimEnd('/') + "/";
var modrinthUserAgent = builder.Configuration["Modrinth:UserAgent"] ?? "MChub/1.0";
builder.Services.AddHttpClient("modrinth", client =>
{
    client.BaseAddress = new Uri(modrinthBaseUrl);
    client.DefaultRequestHeaders.UserAgent.ParseAdd(modrinthUserAgent);
    client.Timeout = TimeSpan.FromSeconds(15);
});

// v7.2 管理员管理站：独立 HTTPS 端口（默认 8100，自签证书放在 certs/ 下），与 API 共用同一个数据库。
var adminPort = builder.Configuration.GetValue<int?>("Admin:Port") ?? 8100;
var adminCert = builder.Configuration["Admin:CertPath"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "certs", "admin-console.crt");
var adminKey = builder.Configuration["Admin:KeyPath"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "certs", "admin-console.key");
var adminTlsAvailable = File.Exists(adminCert) && File.Exists(adminKey);
if (adminTlsAvailable)
{
    // 配置了显式 Listen 后 Urls 会被忽略，因此这里把公网 HTTP 端口也显式监听。
    var publicPort = 8099;
    var configuredUrls = builder.Configuration["Urls"] ?? Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? string.Empty;
    foreach (var raw in configuredUrls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        if (Uri.TryCreate(raw.Replace("://+", "://0.0.0.0").Replace("://*", "://0.0.0.0"), UriKind.Absolute, out var uri)
            && uri.Port > 0)
        {
            publicPort = uri.Port;
            break;
        }
    }

    // PEM 证书 + 私钥：用 CreateFromPemFile 载入后再转 PKCS12，Kestrel 才能拿到带私钥的证书。
    X509Certificate2 LoadAdminTlsCertificate()
    {
        using var pem = X509Certificate2.CreateFromPemFile(adminCert, adminKey);
        return X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pkcs12), null);
    }

    builder.WebHost.ConfigureKestrel(options =>
    {
        options.ListenAnyIP(publicPort);
        options.ListenAnyIP(adminPort, listen => listen.UseHttps(LoadAdminTlsCertificate()));
    });
}

var app = builder.Build();

// v8.0：IP 归属地离线库（ip2region）。文件缺失时 GeoIp 自动降级为“不判定境外”，不影响其他功能。
GeoIp.Init(Path.Combine(app.Environment.ContentRootPath, "data", "ip2region_v4.xdb"));

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    // 旧库兼容迁移（加列/加表）+ 标语种子
    SchemaMigrator.MigrateAndSeed(db, app.Logger);
}

// 管理站静态资源目录（不放进 wwwroot，公网端口不可访问）
var adminRoot = Path.Combine(app.Environment.ContentRootPath, "admin");
// v8.0：管理站来源 IP 白名单（admin-allowlist.json，空/不存在 = 不限制；可在管理站「处罚与合规 → IP 白名单」维护）
var adminAllowFile = Path.Combine(app.Environment.ContentRootPath, "admin-allowlist.json");
string[] LoadAdminAllowList()
{
    try
    {
        if (!File.Exists(adminAllowFile))
        {
            return Array.Empty<string>();
        }

        return System.Text.Json.JsonSerializer.Deserialize<string[]>(File.ReadAllText(adminAllowFile)) ?? Array.Empty<string>();
    }
    catch
    {
        return Array.Empty<string>();
    }
}

app.Use(async (context, next) =>
{
    var isAdminPort = adminTlsAvailable && context.Connection.LocalPort == adminPort;
    var path = context.Request.Path.Value ?? "/";
    if (isAdminPort)
    {
        var allowList = LoadAdminAllowList();
        if (allowList.Length > 0 && !AdminIpAllowed(context.GetClientIp(), allowList))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync("管理站已启用来源 IP 白名单，当前 IP 不在允许范围内。");
            return;
        }

        if (path == "/" || path == "/admin")
        {
            context.Response.Redirect("/admin/");
            return;
        }

        // UseStaticFiles 不会自动返回目录首页，这里显式返回管理站入口页面。
        if (path == "/admin/" || path == "/admin/index.html")
        {
            var indexFile = Path.Combine(adminRoot, "index.html");
            if (File.Exists(indexFile))
            {
                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.SendFileAsync(indexFile);
                return;
            }
        }

        if (!path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsync("Not Found");
            return;
        }
    }
    else if (path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await context.Response.WriteAsync("Not Found");
        return;
    }

    await next();
});

// v7.0：Web 版已下线，后端只保留 API（根路径提示）；仍托管 wwwroot 下的头像文件（/avatars、/offline-avatars）。
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers.CacheControl = "no-cache";
    },
});

// 管理站页面（仅 8100 端口可达，见上面的端口判断中间件）
if (Directory.Exists(adminRoot))
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(adminRoot),
        RequestPath = "/admin",
        OnPrepareResponse = ctx =>
        {
            ctx.Context.Response.Headers.CacheControl = "no-cache";
        },
    });
}

app.MapGet("/", () => Results.Text("MChub 原生客户端专用服务", "text/plain; charset=utf-8"));

app.Use(async (context, next) =>
{
    var header = context.Request.Headers.Authorization.ToString();
    if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
    {
        var jwt = context.RequestServices.GetRequiredService<JwtService>();
        if (jwt.TryValidate(header["Bearer ".Length..].Trim(), out var userId, out var tokenVersion))
        {
            // v7.2：令牌版本（封禁 / 重置密码 / 注销后立即失效）+ 账号状态校验
            var db = context.RequestServices.GetRequiredService<AppDbContext>();
            var snapshot = await db.Users.AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new { u.TokenVersion, u.DeletedAt, u.IsBanned, u.BannedUntil })
                .FirstOrDefaultAsync();
            var now = DateTimeOffset.UtcNow;
            var banned = snapshot is not null && snapshot.IsBanned && (snapshot.BannedUntil is null || snapshot.BannedUntil > now);
            if (snapshot is not null && snapshot.DeletedAt is null && !banned && snapshot.TokenVersion == tokenVersion)
            {
                context.Items["uid"] = userId;
            }
        }
    }

    await next();
});

// v8.0：IP 封禁 / 短时请求限流 / 境外 IP 三振 / 在线功能停用拦截（仅玩家 API 生效；管理站与健康检查不受影响）
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? "/";
    var isPlayerApi = path.StartsWith("/api", StringComparison.OrdinalIgnoreCase)
        && !path.StartsWith("/api/admin", StringComparison.OrdinalIgnoreCase)
        && !path.StartsWith("/api/health", StringComparison.OrdinalIgnoreCase);
    if (!isPlayerApi)
    {
        await next();
        return;
    }

    var db = context.RequestServices.GetRequiredService<AppDbContext>();
    var ip = context.GetClientIp();
    var now = DateTimeOffset.UtcNow;

    // 1) IP 封禁（管理员 / 自动处罚 / 境外三振 / 限流临时封禁）
    var ban = await Compliance.FindActiveIpBanAsync(db, ip, now);
    if (ban is not null)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(new
        {
            code = "ip_banned",
            error = $"你的 IP 已被封禁：{Compliance.DescribeIpBan(ban, now)}。如有异议，请通过站内邮箱联系 MD3 官方。",
        }));
        return;
    }

    // 2) 短时请求过多 → 临时封禁 15 分钟
    if (IpRateLimiter.Hit(ip, now))
    {
        await IpRateLimiter.ApplyTempBanAsync(db, ip, now);
        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(new
        {
            code = "rate_limited",
            error = "请求过于频繁，你的 IP 已被临时限制 15 分钟，请稍后再试。",
        }));
        return;
    }

    // 3) 已登录用户：境外 IP 三振 + 在线功能停用拦截
    if (context.Items["uid"] is Guid uid)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == uid);
        if (user is not null && !AccountState.IsDeleted(user))
        {
            var outcome = await Compliance.HandleOverseasAsync(db, user, ip, now);
            if (AccountState.IsBannedActive(user, now))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json; charset=utf-8";
                var remain = AccountState.FormatRemaining(user.BannedUntil, now);
                await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(new
                {
                    code = "banned",
                    error = user.BannedUntil is null
                        ? $"你的账号已被封禁：{user.BanReason ?? "违反社区规范"}。"
                        : $"你的账号已被封禁：{user.BanReason ?? "违反社区规范"}（剩余 {remain}）。",
                }));
                return;
            }

            if (user.OnlineRestricted && IsOnlineWrite(context))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json; charset=utf-8";
                await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(new
                {
                    code = "online_restricted",
                    error = "你的在线功能已被停用（添加好友不受影响），暂时不能使用该功能。",
                }));
                return;
            }
        }
    }

    await next();
});

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "ok",
    service = "MChub.Server",
    time = DateTimeOffset.UtcNow,
}));

app.MapAuthEndpoints();
app.MapSocialEndpoints();
app.MapRoomEndpoints();
app.MapMeEndpoints();
app.MapSupportEndpoints();
app.MapHiddenScoreEndpoints();
app.MapTermEndpoints();
app.MapModrinthEndpoints();
app.MapFavoritesEndpoints();
app.MapProfileEndpoints();
app.MapAdminEndpoints();
app.MapAdminConsoleEndpoints();
app.MapAdminScoreEndpoints();
app.MapAdminNotifyEndpoints();
app.MapAdminInviteEndpoints();
app.MapComplianceEndpoints();
app.MapGroupEndpoints();
app.MapMailEndpoints();
app.MapGrowthEndpoints();
app.MapHubClaimEndpoints();

app.Run();

static bool AdminIpAllowed(string? clientIp, string[] allowed)
{
    if (string.IsNullOrEmpty(clientIp))
    {
        return false;
    }

    if (allowed.Any(a => a.Trim() == "*"))
    {
        return true;
    }

    if (!IPAddress.TryParse(clientIp, out var addr))
    {
        return false;
    }

    foreach (var raw in allowed)
    {
        var entry = (raw ?? string.Empty).Trim();
        if (entry.Length == 0)
        {
            continue;
        }

        if (entry == clientIp)
        {
            return true;
        }

        if (IPNetwork.TryParse(entry, out var network) && network.Contains(addr))
        {
            return true;
        }
    }

    return false;
}

// v8.0：判断某个请求是否属于「在线功能写操作」（B 类 / 境外三振第 2 次后停用；加好友与只读请求不受影响）。
static bool IsOnlineWrite(HttpContext context)
{
    var method = context.Request.Method;
    if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
    {
        return false;
    }

    var path = (context.Request.Path.Value ?? string.Empty).ToLowerInvariant();
    if (path.StartsWith("/api/friends") || path.StartsWith("/api/me") || path.StartsWith("/api/auth")
        || path.StartsWith("/api/reports") || path.StartsWith("/api/support") || path.StartsWith("/api/terms"))
    {
        return false;
    }

    if (path.StartsWith("/api/messages") || path.StartsWith("/api/groups") || path.StartsWith("/api/rooms") || path.StartsWith("/api/mail"))
    {
        // 已读 / 免打扰等本地偏好类操作不算在线内容
        if (path.EndsWith("/read") || path.EndsWith("/read-all") || path.EndsWith("/settings"))
        {
            return false;
        }

        return true;
    }

    return false;
}

using MChub.Server.Auth;
using MChub.Server.Data;
using MChub.Server.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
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

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    // 旧库兼容迁移（加列/加表）+ 标语种子
    SchemaMigrator.MigrateAndSeed(db, app.Logger);
}

// 管理站静态资源目录（不放进 wwwroot，公网端口不可访问）
var adminRoot = Path.Combine(app.Environment.ContentRootPath, "admin");
app.Use(async (context, next) =>
{
    var isAdminPort = adminTlsAvailable && context.Connection.LocalPort == adminPort;
    var path = context.Request.Path.Value ?? "/";
    if (isAdminPort)
    {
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

app.Run();

using MChub.Server.Auth;
using MChub.Server.Data;
using MChub.Server.Endpoints;
using Microsoft.EntityFrameworkCore;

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

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    // 旧库兼容迁移（加列/加表）+ 标语种子
    SchemaMigrator.MigrateAndSeed(db, app.Logger);
}

// v7.0：Web 版已下线，后端只保留 API（根路径提示）；仍托管 wwwroot 下的头像文件（/avatars、/offline-avatars）。
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers.CacheControl = "no-cache";
    },
});

app.MapGet("/", () => Results.Text("MChub 原生客户端专用服务", "text/plain; charset=utf-8"));

app.Use(async (context, next) =>
{
    var header = context.Request.Headers.Authorization.ToString();
    if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
    {
        var jwt = context.RequestServices.GetRequiredService<JwtService>();
        if (jwt.TryValidate(header["Bearer ".Length..].Trim(), out var userId))
        {
            context.Items["uid"] = userId;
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

app.Run();

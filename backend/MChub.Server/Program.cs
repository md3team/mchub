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

// 前端静态页面（wwwroot/index.html），与后端同源，无需 CORS。
// 统一 no-cache（配合 ETag / Last-Modified）：页面、脚本、图标更新后客户端会立刻重新验证，不会继续用旧缓存。
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers.CacheControl = "no-cache";
    },
});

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

app.Run();

using MChub.Core.Accounts;
using MChub.Core.Config;
using MChub.Core.Download;
using MChub.Core.Java;
using MChub.Core.Minecraft;
using MChub.Core.Paths;

var target = args.Length > 0 ? args[0] : "1.21.1";
var withAssets = args.Contains("--with-assets");
var explicitId = args.SkipWhile(a => a != "--id").Skip(1).FirstOrDefault();

var config = new ConfigStore().Load();
var paths = new McPaths(config.DataRoot);
paths.EnsureSharedDirectories();
Console.WriteLine("data root          : " + paths.Root);
Console.WriteLine("mirror fallback    : " + config.MirrorFallbackEnabled);

using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
var manifestService = new ManifestService(http);
var (manifest, source) = await manifestService.GetManifestAsync(config.MirrorFallbackEnabled);
Console.WriteLine($"manifest           : {source} / {manifest.Versions.Count} versions");

var summary = manifest.Versions.FirstOrDefault(v => v.Id == target);
if (summary is null)
{
    Console.WriteLine("version not found  : " + target);
    return 1;
}

Console.WriteLine($"target             : {summary.Id} ({summary.Type}) {summary.ReleaseTime:yyyy-MM-dd}");

var json = await manifestService.GetVersionJsonAsync(summary.Url);
Console.WriteLine($"mainClass          : {json.MainClass}");
Console.WriteLine($"libraries          : {json.Libraries.Count}");
Console.WriteLine($"java requirement   : {json.JavaVersion?.MajorVersion?.ToString() ?? "(legacy/8)"}");
Console.WriteLine($"asset index        : {json.AssetIndex?.Id ?? "(none)"}");

var engine = new DownloadEngine(config.MaxConnections, config.ChunkSizeKb, http);
var installer = new VersionInstaller(engine);

var lastPercent = -1;
var progress = new Progress<InstallProgress>(p =>
{
    var percent = (int)(p.Fraction * 100);
    if (percent / 10 == lastPercent / 10 && percent != 100) return;
    lastPercent = percent;
    Console.WriteLine($"  [{percent,3}%] {p.Phase}: {p.Message}");
});

var started = DateTimeOffset.Now;
var result = await installer.InstallAsync(summary.Id, json, paths, withAssets, progress);
Console.WriteLine($"installed          : success={result.Success} files={result.Files} skipped={result.Skipped} bytes={result.Bytes} elapsed={DateTimeOffset.Now - started:hh\\:mm\\:ss} error={result.Error}");
foreach (var error in result.Errors.Take(5))
{
    Console.WriteLine("  error: " + error);
}

Console.WriteLine("jar exists         : " + File.Exists(paths.VersionJarPath(summary.Id)));
Console.WriteLine("natives dir files  : " + (Directory.Exists(paths.VersionNativesDir(summary.Id))
    ? Directory.GetFiles(paths.VersionNativesDir(summary.Id), "*", SearchOption.AllDirectories).Length
    : 0));

string? fabricVersionId = null;
if (args.Contains("--fabric"))
{
    var fabric = new FabricInstaller(http, engine);
    var loaders = await fabric.GetLoaderVersionsAsync(summary.Id);
    var latestStable = loaders.FirstOrDefault(l => l.Stable)?.Version ?? "(none)";
    Console.WriteLine($"fabric             : {loaders.Count} 个加载器版本，最新 stable={latestStable}");

    var lastFabric = -1;
    var fabricProgress = new Progress<InstallProgress>(p =>
    {
        var percent = (int)(p.Fraction * 100);
        if (percent / 10 == lastFabric / 10 && percent != 100) return;
        lastFabric = percent;
        Console.WriteLine($"  [fabric {percent,3}%] {p.Message}");
    });

    var fabricStarted = DateTimeOffset.Now;
    var fabricResult = await fabric.InstallAsync(summary.Id, null, paths, fabricProgress, default);
    Console.WriteLine($"fabric installed   : success={fabricResult.Success} id={fabricResult.VersionId} loader={fabricResult.LoaderVersion} files={fabricResult.Files} bytes={fabricResult.Bytes} elapsed={DateTimeOffset.Now - fabricStarted:hh\\:mm\\:ss} error={fabricResult.Error}");
    foreach (var error in fabricResult.Errors.Take(5))
    {
        Console.WriteLine("  error: " + error);
    }

    if (!fabricResult.Success)
    {
        return 4;
    }

    fabricVersionId = fabricResult.VersionId;
}

var runtimes = JavaLocator.Scan(paths);
Console.WriteLine("java runtimes      : " + runtimes.Count);foreach (var runtime in runtimes)
{
    Console.WriteLine($"  {runtime.MajorVersion} {runtime.Vendor} {runtime.Path}");
}

var requiredJava = json.JavaVersion?.MajorVersion ?? 8;

if (args.Contains("--java"))
{
    Console.WriteLine($"java download      : major={requiredJava} (Microsoft Build of OpenJDK / Adoptium)");
    var lastJavaPercent = -1;
    var javaProgress = new Progress<DownloadProgress>(p =>
    {
        var percent = (int)p.Percent;
        if (percent / 10 == lastJavaPercent / 10) return;
        lastJavaPercent = percent;
        Console.WriteLine($"  [java {percent,3}%] {FormatBytes(p.CompletedBytes)} / {FormatBytes(p.TotalBytes)}");
    });

    try
    {
        var installed = await new JavaDownloader(http).EnsureAsync(requiredJava, paths, javaProgress, default);
        Console.WriteLine($"java installed     : {installed.Vendor} {installed.MajorVersion} -> {installed.Path}");
    }
    catch (Exception ex)
    {
        Console.WriteLine("java download failed: " + ex.Message);
        return 3;
    }
}

if (args.Contains("--launch"))
{
    var java = JavaLocator.FindInstalled(requiredJava, paths)
        ?? JavaLocator.Scan(paths).OrderByDescending(r => r.MajorVersion).FirstOrDefault();
    if (java is null)
    {
        Console.WriteLine("launch             : 未找到可用的 Java 运行时，先跑 --java");
        return 2;
    }

    var launchVersionId = explicitId ?? fabricVersionId ?? summary.Id;
    var launchJson = GameVersionLoader.Load(paths, launchVersionId);

    var instanceDir = paths.InstanceDir("verify-" + launchVersionId);
    Directory.CreateDirectory(instanceDir);
    var logPath = Path.Combine(instanceDir, "launch.log");

    var options = new LaunchOptions
    {
        Paths = paths,
        VersionId = launchVersionId,
        Json = launchJson,
        InstanceDir = instanceDir,
        Session = OfflineAccount.Create("Player"),
        MemoryMb = config.MemoryMb > 0 ? config.MemoryMb : 4096,
        JavaPath = java.Path,
        Width = 1280,
        Height = 720,
    };

    Console.WriteLine($"launch             : java={java.Path} mem={options.MemoryMb}M log={logPath}");

    using var game = GameLauncher.Start(options, logPath, line =>
    {
        var text = line.Trim();
        if (text.Length == 0) return;
        if (text.Contains("OpenGL", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Backend library", StringComparison.OrdinalIgnoreCase)
            || text.Contains("LWJGL", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Setting user", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Narrator", StringComparison.OrdinalIgnoreCase)
            || text.Contains("ERROR", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Exception", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("  game: " + text);
        }
    });

    var deadline = DateTime.UtcNow.AddSeconds(120);
    string? windowTitle = null;
    while (DateTime.UtcNow < deadline)
    {
        if (game.Process.HasExited) break;
        game.Process.Refresh();
        var title = game.Process.MainWindowTitle;
        if (!string.IsNullOrEmpty(title))
        {
            windowTitle = title;
            break;
        }

        await Task.Delay(1000);
    }

    if (game.Process.HasExited)
    {
        Console.WriteLine("launch             : 进程已退出，exitCode=" + game.Process.ExitCode);
    }
    else
    {
        Console.WriteLine("launch             : 进程存活，窗口标题=" + (windowTitle ?? "(尚未出现)"));
        await Task.Delay(TimeSpan.FromSeconds(30));
        game.Process.Refresh();
        Console.WriteLine("launch             : 30 秒后仍存活=" + !game.Process.HasExited + " 标题=" + game.Process.MainWindowTitle);
        if (!game.Process.HasExited)
        {
            game.Process.Kill(entireProcessTree: true);
            Console.WriteLine("launch             : 已结束测试进程");
        }
    }

    Console.WriteLine("launch log tail    :");
    game.Dispose();
    foreach (var line in File.ReadLines(logPath).TakeLast(15))
    {
        Console.WriteLine("  " + line);
    }
}

return result.Success ? 0 : 1;

static string FormatBytes(long bytes) => bytes >= 1024 * 1024
    ? (bytes / 1024.0 / 1024.0).ToString("F1") + " MB"
    : (bytes / 1024.0).ToString("F1") + " KB";

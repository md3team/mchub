using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using MChub.Core.Download;
using MChub.Core.Java;
using MChub.Core.Minecraft;
using MChub.Core.Models;
using MChub.Core.Paths;

namespace MChub.Desktop;

/// <summary>整合包导入结果。</summary>
internal sealed record ModpackImportResult(
    bool Success,
    string? VersionId,
    string? Loader,
    string? Error,
    IReadOnlyList<string> SkippedFiles);

/// <summary>
/// Modrinth 整合包（.mrpack）导入：
/// 解析 modrinth.index.json → 确保原版版本 → 安装加载器 → 下载 files 到加载器版本目录 → 解压 overrides。
/// 已知限制：不支持 CurseForge zip 整合包；不支持 Quilt 加载器；forge/neoforge 需要本机已有可用 Java。
/// </summary>
internal sealed class ModpackImporter
{
    private readonly McPaths _paths;
    private readonly long _speedLimitBytesPerSecond;
    private readonly Action<string, double, string> _progress;
    private readonly Func<int, CancellationToken, Task<JavaRuntime>> _resolveJava;
    private readonly HttpClient _http;

    public ModpackImporter(
        McPaths paths,
        long speedLimitBytesPerSecond,
        Action<string, double, string> progress,
        Func<int, CancellationToken, Task<JavaRuntime>> resolveJava,
        HttpClient http)
    {
        _paths = paths;
        _speedLimitBytesPerSecond = speedLimitBytesPerSecond;
        _progress = progress;
        _resolveJava = resolveJava;
        _http = http;
    }

    public async Task<ModpackImportResult> ImportAsync(string mrpackPath, CancellationToken token)
    {
        if (!File.Exists(mrpackPath))
        {
            return Fail("找不到整合包文件：" + mrpackPath, null);
        }

        // PCL 等启动器导出的「导入包」：外层 zip 里包着 *.mrpack（Modrinth 格式）＋启动器文件。
        // 这种情况先把内层 mrpack 解出来，再按标准 Modrinth 整合包导入。
        mrpackPath = ResolveModrinthPack(mrpackPath);

        // PCL 等启动器导出的「版本文件夹」型导入包（zip 内是单个版本目录，如 YG/YG.json + libraries/ + mods/，无 modrinth.index.json）
        var folderResult = await TryImportVersionFolderAsync(mrpackPath, token).ConfigureAwait(false);
        if (folderResult is not null)
        {
            return folderResult;
        }

        string indexJson;
        try
        {
            using var zip = ZipFile.OpenRead(mrpackPath);
            var entry = zip.GetEntry("modrinth.index.json")
                        ?? zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').EndsWith("modrinth.index.json", StringComparison.OrdinalIgnoreCase));
            if (entry is null)
            {
                return Fail("不是有效的 Modrinth 整合包（缺少 modrinth.index.json）。若这是 PCL 等启动器导出的导入包，请确认压缩包内含 modpack.mrpack。", null);
            }

            using var reader = new StreamReader(entry.Open());
            indexJson = await reader.ReadToEndAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error)
        {
            return Fail("读取整合包失败：" + error.Message, null);
        }

        string mcVersion;
        string? fabricLoader;
        string? forgeVersion;
        string? neoForgeVersion;
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(indexJson);
        }
        catch (Exception error)
        {
            return Fail("modrinth.index.json 解析失败：" + error.Message, null);
        }

        using (document)
        {
            var root = document.RootElement;
            if (!root.TryGetProperty("dependencies", out var deps) || deps.ValueKind != JsonValueKind.Object)
            {
                return Fail("整合包缺少 dependencies 依赖声明。", null);
            }

            mcVersion = GetString(deps, "minecraft") ?? string.Empty;
            if (string.IsNullOrWhiteSpace(mcVersion))
            {
                return Fail("整合包没有声明 Minecraft 版本。", null);
            }

            fabricLoader = GetString(deps, "fabric-loader");
            forgeVersion = GetString(deps, "forge");
            neoForgeVersion = GetString(deps, "neoforge");
            if (!string.IsNullOrWhiteSpace(GetString(deps, "quilt-loader")))
            {
                return Fail("暂不支持 Quilt 加载器的整合包。", null);
            }
        }

        try
        {
            _paths.EnsureSharedDirectories();

            // 1) 确保原版版本已安装
            if (!File.Exists(_paths.VersionJsonPath(mcVersion)) || !File.Exists(_paths.VersionJarPath(mcVersion)))
            {
                _progress("vanilla", 0.03, $"下载原版 Minecraft {mcVersion}");
                var manifestService = new ManifestService();
                var (manifest, source) = await manifestService.GetManifestAsync(true, token).ConfigureAwait(false);
                var entry = manifest.Versions.FirstOrDefault(v => v.Id == mcVersion)
                            ?? throw new InvalidOperationException($"版本清单中没有 {mcVersion}");
                _progress("vanilla", 0.05, $"读取版本信息（{source}）");
                var versionJson = await manifestService.GetVersionJsonAsync(entry.Url, token).ConfigureAwait(false);
                using var vanillaEngine = new DownloadEngine(speedLimitBytesPerSecond: _speedLimitBytesPerSecond);
                var installer = new VersionInstaller(vanillaEngine);
                var vanillaResult = await installer.InstallAsync(
                    mcVersion,
                    versionJson,
                    _paths,
                    downloadAssets: true,
                    new SyncProgress<InstallProgress>(p => _progress(
                        "vanilla",
                        0.05 + Math.Clamp(p.Fraction, 0, 1) * 0.4,
                        p.Message)),
                    token).ConfigureAwait(false);
                if (!vanillaResult.Success)
                {
                    return Fail("原版安装失败：" + (vanillaResult.Error ?? string.Join("; ", vanillaResult.Errors.Take(3))), null);
                }
            }
            else
            {
                _progress("vanilla", 0.1, $"原版 {mcVersion} 已安装");
            }

            // 2) 安装加载器
            string versionId = mcVersion;
            string? loader = null;
            IProgress<InstallProgress> loaderProgress = new SyncProgress<InstallProgress>(p => _progress(
                "loader",
                0.45 + Math.Clamp(p.Fraction, 0, 1) * 0.25,
                p.Message));

            if (!string.IsNullOrWhiteSpace(fabricLoader))
            {
                _progress("loader", 0.45, $"安装 Fabric {fabricLoader}");
                using var engine = new DownloadEngine(speedLimitBytesPerSecond: _speedLimitBytesPerSecond);
                var fabric = new FabricInstaller(_http, engine);
                var result = await fabric.InstallAsync(mcVersion, fabricLoader, _paths, loaderProgress, token).ConfigureAwait(false);
                if (!result.Success || string.IsNullOrWhiteSpace(result.VersionId))
                {
                    return Fail("Fabric 安装失败：" + (result.Error ?? "未知错误"), null);
                }

                versionId = result.VersionId;
                loader = "fabric";
            }
            else if (!string.IsNullOrWhiteSpace(forgeVersion))
            {
                _progress("loader", 0.45, $"安装 Forge {forgeVersion}");
                var java = await ResolveJavaAsync(mcVersion, token).ConfigureAwait(false);
                var forge = new ForgeInstaller(_http);
                var result = await forge.InstallAsync(mcVersion, forgeVersion, _paths, java.Path, loaderProgress, token).ConfigureAwait(false);
                if (!result.Success || string.IsNullOrWhiteSpace(result.VersionId))
                {
                    return Fail("Forge 安装失败：" + (result.Error ?? "未知错误"), null);
                }

                versionId = result.VersionId;
                loader = "forge";
            }
            else if (!string.IsNullOrWhiteSpace(neoForgeVersion))
            {
                _progress("loader", 0.45, $"安装 NeoForge {neoForgeVersion}");
                var java = await ResolveJavaAsync(mcVersion, token).ConfigureAwait(false);
                var neoForge = new NeoForgeInstaller(_http);
                var result = await neoForge.InstallAsync(mcVersion, neoForgeVersion, _paths, java.Path, loaderProgress, token).ConfigureAwait(false);
                if (!result.Success || string.IsNullOrWhiteSpace(result.VersionId))
                {
                    return Fail("NeoForge 安装失败：" + (result.Error ?? "未知错误"), null);
                }

                versionId = result.VersionId;
                loader = "neoforge";
            }

            // 3) 下载 files 到加载器版本目录
            var versionDir = _paths.VersionDir(versionId);
            Directory.CreateDirectory(versionDir);
            var tasks = new List<DownloadTaskItem>();
            var skipped = new List<string>();
            using (var indexDoc = JsonDocument.Parse(indexJson))
            {
                if (indexDoc.RootElement.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
                {
                    foreach (var file in files.EnumerateArray())
                    {
                        var relative = GetString(file, "path");
                        if (string.IsNullOrWhiteSpace(relative))
                        {
                            continue;
                        }

                        // 收集全部候选地址：优先 cdn.modrinth.com（国内通常更稳），其余作为失败回退的 Mirrors。
                        var candidates = new List<string>();
                        if (file.TryGetProperty("downloads", out var downloads) && downloads.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var candidate in downloads.EnumerateArray())
                            {
                                if (candidate.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(candidate.GetString()))
                                {
                                    var u = candidate.GetString()!;
                                    if (!candidates.Contains(u, StringComparer.OrdinalIgnoreCase))
                                    {
                                        candidates.Add(u);
                                    }
                                }
                            }
                        }

                        var destination = SafeJoin(versionDir, relative);
                        if (candidates.Count == 0 || destination is null)
                        {
                            skipped.Add(relative);
                            continue;
                        }

                        var primaryIndex = candidates.FindIndex(u => u.Contains("cdn.modrinth.com", StringComparison.OrdinalIgnoreCase));
                        if (primaryIndex < 0)
                        {
                            primaryIndex = 0;
                        }

                        var url = candidates[primaryIndex];
                        var mirrors = new List<string>();
                        for (var ci = 0; ci < candidates.Count; ci++)
                        {
                            if (ci != primaryIndex)
                            {
                                mirrors.Add(candidates[ci]);
                            }
                        }

                        string? sha1 = null;
                        if (file.TryGetProperty("hashes", out var hashes))
                        {
                            sha1 = GetString(hashes, "sha1");
                        }

                        long? size = null;
                        if (file.TryGetProperty("fileSize", out var sizeElement) && sizeElement.TryGetInt64(out var bytes) && bytes > 0)
                        {
                            size = bytes;
                        }

                        tasks.Add(new DownloadTaskItem
                        {
                            Url = url,
                            Mirrors = mirrors,
                            DestinationPath = destination,
                            Sha1 = sha1,
                            Size = size,
                            Kind = DownloadKind.Other,
                            DisplayName = relative,
                        });
                    }
                }
            }

            if (tasks.Count > 0)
            {
                _progress("files", 0.72, $"下载整合包文件（{tasks.Count} 个）");
                using var fileEngine = new DownloadEngine(speedLimitBytesPerSecond: _speedLimitBytesPerSecond);
                var result = await fileEngine.RunAsync(
                    tasks,
                    new SyncProgress<DownloadProgress>(p =>
                    {
                        var fraction = p.TotalFiles > 0 ? (double)p.CompletedFiles / p.TotalFiles : 0;
                        _progress("files", 0.72 + Math.Clamp(fraction, 0, 1) * 0.2, p.CurrentFile ?? "下载整合包文件");
                    }),
                    token).ConfigureAwait(false);
                if (!result.Success)
                {
                    return Fail(
                        "整合包文件下载失败：" + string.Join("; ", result.Errors.Take(5)),
                        versionId,
                        loader,
                        skipped);
                }
            }

            // 4) 解压 overrides（以及 client-overrides）
            _progress("overrides", 0.94, "解压 overrides 覆盖文件");
            ExtractOverrides(mrpackPath, versionDir);

            _progress("done", 1, "整合包导入完成");
        return new ModpackImportResult(true, versionId, loader, null, skipped);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error)
        {
            return Fail("整合包导入失败：" + error.Message, null);
        }
    }

    /// <summary>
    /// 「版本文件夹」型导入包（PCL/HMCL 的版本导出 zip）：顶层为单个版本目录 &lt;name&gt;/，内含 &lt;name&gt;/&lt;name&gt;.json（完整版本 JSON，含 libraries 与 mods）。
    /// 处理：解压到 versions/&lt;id&gt;/（logs 除外），libraries/ 合并进公共 libraries/，再用 VersionInstaller 补全缺失的库与资源文件。
    /// 不符合该结构的 zip 返回 null，由调用方继续按 Modrinth 整合包处理。
    /// </summary>
    private async Task<ModpackImportResult?> TryImportVersionFolderAsync(string zipPath, CancellationToken token)
    {
        string top;
        string versionJsonRel;
        try
        {
            using var probe = ZipFile.OpenRead(zipPath);
            var names = probe.Entries
                .Where(e => e.Name.Length > 0)
                .Select(e => NormalizeZipPath(e.FullName))
                .Where(n => n.Length > 0)
                .ToList();
            if (names.Count == 0)
            {
                return null;
            }

            var tops = names.Select(n => n.Split('/')[0]).Distinct(StringComparer.Ordinal).ToList();
            if (tops.Count != 1)
            {
                return null;
            }

            top = tops[0];
            versionJsonRel = top + "/" + top + ".json";
            if (!names.Any(n => n.Equals(versionJsonRel, StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }
        }
        catch (Exception)
        {
            return null;
        }

        try
        {
            _paths.EnsureSharedDirectories();

            using var zip = ZipFile.OpenRead(zipPath);
            var jsonEntry = zip.Entries.FirstOrDefault(e => NormalizeZipPath(e.FullName).Equals(versionJsonRel, StringComparison.OrdinalIgnoreCase));
            if (jsonEntry is null)
            {
                return null;
            }

            string jsonText;
            using (var reader = new StreamReader(jsonEntry.Open()))
            {
                jsonText = await reader.ReadToEndAsync(token).ConfigureAwait(false);
            }

            VersionJson versionJson;
            try
            {
                versionJson = JsonSerializer.Deserialize<VersionJson>(jsonText)
                              ?? throw new InvalidOperationException("版本 JSON 为空");
            }
            catch (Exception error)
            {
                return Fail("版本 JSON 解析失败：" + error.Message, null);
            }

            var id = string.IsNullOrWhiteSpace(versionJson.Id) ? top : versionJson.Id!.Trim();
            if (id.IndexOfAny(new[] { '/', '\\' }) >= 0 || id == "." || id == "..")
            {
                return Fail("版本文件夹名称不合法：" + id, null);
            }

            var versionDir = Path.GetFullPath(_paths.VersionDir(id));
            var librariesDir = Path.GetFullPath(_paths.Libraries);
            Directory.CreateDirectory(versionDir);

            _progress("files", 0.2, $"解压版本文件夹 {top} …");
            var files = zip.Entries.Where(e => e.Name.Length > 0).ToList();
            var total = Math.Max(1, files.Count);
            var step = 0;
            foreach (var entry in files)
            {
                token.ThrowIfCancellationRequested();
                var full = NormalizeZipPath(entry.FullName);
                if (!full.StartsWith(top + "/", StringComparison.Ordinal))
                {
                    continue;
                }

                var rel = full.Substring(top.Length + 1);
                if (rel.Length == 0 || rel.StartsWith("logs/", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string dest;
                if (rel.StartsWith("libraries/", StringComparison.OrdinalIgnoreCase))
                {
                    dest = SafeJoin(librariesDir, rel.Substring("libraries/".Length))
                           ?? throw new InvalidOperationException("非法的库路径：" + rel);
                }
                else
                {
                    dest = SafeJoin(versionDir, rel)
                           ?? throw new InvalidOperationException("非法的文件路径：" + rel);
                }

                var parent = Path.GetDirectoryName(dest);
                if (!string.IsNullOrEmpty(parent))
                {
                    Directory.CreateDirectory(parent);
                }

                entry.ExtractToFile(dest, overwrite: true);
                step++;
                if (step % 40 == 0)
                {
                    _progress("files", 0.2 + 0.55 * step / total, $"解压 {rel}");
                }
            }

            // 让 VersionInstaller 规划：zip 里已有的库 / 客户端 jar 会跳过，缺的（如资源索引、资源对象、个别未打包的库）才下载。
            _progress("files", 0.76, "补全版本库与资源文件…");
            using (var engine = new DownloadEngine(speedLimitBytesPerSecond: _speedLimitBytesPerSecond))
            {
                var installer = new VersionInstaller(engine);
                var result = await installer.InstallAsync(
                    id,
                    versionJson,
                    _paths,
                    downloadAssets: true,
                    new SyncProgress<InstallProgress>(p => _progress(
                        "files",
                        0.76 + Math.Clamp(p.Fraction, 0, 1) * 0.22,
                        p.Message)),
                    token).ConfigureAwait(false);
                if (!result.Success)
                {
                    return Fail("版本文件补全失败：" + (result.Error ?? string.Join("; ", result.Errors.Take(3))), id, "version-folder");
                }
            }

            _progress("done", 1, $"版本文件夹 {id} 导入完成");
            return new ModpackImportResult(true, id, "version-folder", null, Array.Empty<string>());
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error)
        {
            return Fail("版本文件夹导入失败：" + error.Message, null);
        }
    }

    private static string NormalizeZipPath(string? fullName)
    {
        var n = (fullName ?? string.Empty).Replace('\\', '/').TrimStart('/');
        while (n.StartsWith("./", StringComparison.Ordinal))
        {
            n = n.Substring(2);
        }

        return n.TrimEnd('/');
    }

    /// <summary>
    /// 解析实际要导入的 Modrinth 整合包路径：
    /// 若传入的 zip 本身根/子目录含 modrinth.index.json → 原样返回；
    /// 若它只是一个「导入包」（zip 内含 *.mrpack，例如 PCL 的 modpack.mrpack）→ 把内层 mrpack 解到同目录的 .inner.mrpack 并返回该路径。
    /// </summary>
    private static string ResolveModrinthPack(string path)
    {
        try
        {
            using (var zip = ZipFile.OpenRead(path))
            {
                if (zip.Entries.Any(e => e.FullName.Replace('\\', '/').EndsWith("modrinth.index.json", StringComparison.OrdinalIgnoreCase)))
                {
                    return path;
                }

                var inner = zip.Entries
                    .Where(e => e.Name.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase) && e.Length > 0)
                    .OrderByDescending(e => e.Length)
                    .FirstOrDefault();
                if (inner is null)
                {
                    return path;
                }

                var dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? Path.GetTempPath();
                var extracted = Path.Combine(dir, Path.GetFileNameWithoutExtension(path) + ".inner.mrpack");
                inner.ExtractToFile(extracted, overwrite: true);
                return extracted;
            }
        }
        catch
        {
            return path;
        }
    }

    private async Task<JavaRuntime> ResolveJavaAsync(string mcVersion, CancellationToken token)
    {
        var major = JavaMajorFor(mcVersion);
        _progress("java", 0.46, $"准备 Java {major}");
        return await _resolveJava(major, token).ConfigureAwait(false);
    }

    private int JavaMajorFor(string mcVersion)
    {
        try
        {
            var jsonPath = _paths.VersionJsonPath(mcVersion);
            if (File.Exists(jsonPath))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(jsonPath));
                if (document.RootElement.TryGetProperty("javaVersion", out var javaVersion)
                    && javaVersion.TryGetProperty("majorVersion", out var majorElement)
                    && majorElement.TryGetInt32(out var major)
                    && major > 0)
                {
                    return major;
                }
            }
        }
        catch
        {
            // 退回按版本号推断
        }

        var match = Regex.Match(mcVersion, @"^1\.(\d+)(?:\.(\d+))?");
        if (match.Success)
        {
            var minor = int.Parse(match.Groups[1].Value);
            if (minor <= 16)
            {
                return 8;
            }

            if (minor == 20 && match.Groups[2].Success && int.Parse(match.Groups[2].Value) >= 5)
            {
                return 21;
            }

            return minor <= 20 ? 17 : 21;
        }

        return 21;
    }

    private static void ExtractOverrides(string mrpackPath, string versionDir)
    {
        using var zip = ZipFile.OpenRead(mrpackPath);
        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                continue;
            }

            var relative = entry.FullName.Replace('\\', '/');
            string? stripped = null;
            if (relative.StartsWith("overrides/", StringComparison.OrdinalIgnoreCase))
            {
                stripped = relative["overrides/".Length..];
            }
            else if (relative.StartsWith("client-overrides/", StringComparison.OrdinalIgnoreCase))
            {
                stripped = relative["client-overrides/".Length..];
            }

            if (string.IsNullOrWhiteSpace(stripped))
            {
                continue;
            }

            var destination = SafeJoin(versionDir, stripped);
            if (destination is null)
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
        }
    }

    /// <summary>把相对路径安全地拼到 baseDir 下；越界（.. / 绝对路径）时返回 null。</summary>
    internal static string? SafeJoin(string baseDir, string relativePath)
    {
        try
        {
            var normalized = relativePath.Replace('\\', '/').TrimStart('/');
            if (string.IsNullOrWhiteSpace(normalized) || Path.IsPathRooted(normalized))
            {
                return null;
            }

            var fullBase = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(Path.Combine(fullBase, normalized.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return full;
        }
        catch
        {
            return null;
        }
    }

    private static string? GetString(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString();
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        return null;
    }

    private static ModpackImportResult Fail(
        string message,
        string? versionId,
        string? loader = null,
        IReadOnlyList<string>? skipped = null) =>
        new(false, versionId, loader, message, skipped ?? []);
}

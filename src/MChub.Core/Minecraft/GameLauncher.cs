using System.Diagnostics;

namespace MChub.Core.Minecraft;

/// <summary>一次已启动的游戏进程与它的日志句柄。</summary>
public sealed class LaunchedGame : IDisposable
{
    private readonly StreamWriter _log;

    internal LaunchedGame(Process process, Task<int> exitTask, StreamWriter log)
    {
        Process = process;
        ExitTask = exitTask;
        _log = log;
    }

    public Process Process { get; }

    public Task<int> ExitTask { get; }

    public void Dispose()
    {
        try { _log.Dispose(); } catch { /* ignore */ }
        try { Process.Dispose(); } catch { /* ignore */ }
    }
}

/// <summary>按版本 JSON 组装并启动 java 游戏进程。</summary>
public static class GameLauncher
{
    public static LaunchedGame Start(LaunchOptions options, string logFilePath, Action<string>? onLine = null)
    {
        var jarVersionId = options.Json.Jar ?? options.VersionId;
        var jar = options.Paths.VersionJarPath(jarVersionId);
        if (!File.Exists(jar))
        {
            throw new FileNotFoundException($"未找到客户端 jar：{jar}", jar);
        }

        if (options.Json.AssetIndex is { } assetIndex)
        {
            var indexPath = options.Paths.AssetIndexPath(assetIndex.Id);
            if (!File.Exists(indexPath))
            {
                throw new FileNotFoundException($"未找到资源索引文件：{indexPath}", indexPath);
            }
        }

        var startInfo = LaunchArguments.Build(options);

        var logDirectory = Path.GetDirectoryName(logFilePath);
        if (!string.IsNullOrEmpty(logDirectory))
        {
            Directory.CreateDirectory(logDirectory);
        }

        var stream = new FileStream(logFilePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        var writer = new StreamWriter(stream) { AutoFlush = true };
        writer.WriteLine($"[MChub] {DateTimeOffset.Now:O} 启动版本 {options.VersionId}，实例 {Path.GetFileName(options.InstanceDir)}");
        writer.WriteLine($"[MChub] {startInfo.FileName}");
        writer.WriteLine($"[MChub] {string.Join(' ', startInfo.ArgumentList)}");

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => WriteLine(writer, onLine, e.Data);
        process.ErrorDataReceived += (_, e) => WriteLine(writer, onLine, e.Data);

        try
        {
            if (!process.Start())
            {
                writer.Dispose();
                stream.Dispose();
                throw new InvalidOperationException("无法启动 java 进程。");
            }
        }
        catch
        {
            writer.Dispose();
            stream.Dispose();
            process.Dispose();
            throw;
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        var exitTask = Task.Run(async () =>
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
            return process.ExitCode;
        });

        return new LaunchedGame(process, exitTask, writer);
    }

    private static void WriteLine(StreamWriter writer, Action<string>? onLine, string? line)
    {
        if (line is null)
        {
            return;
        }

        try { writer.WriteLine(line); } catch { /* 日志写入失败不影响游戏 */ }
        try { onLine?.Invoke(line); } catch { /* 订阅方异常不传播 */ }
    }
}

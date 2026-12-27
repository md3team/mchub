using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MChub.Server.Services;

/// <summary>MChub 隧道（P2P 中转）：房主对局域网开放后，由本中继在房主与加入者之间转发 TCP 字节流。</summary>
public sealed class TunnelOptions
{
    /// <summary>中继监听端口（公网）。</summary>
    public int Port { get; set; } = 8101;

    /// <summary>对外公布的中继主机（客户端连接用）。</summary>
    public string PublicHost { get; set; } = "189.24.77.6";

    /// <summary>加入者在客户端本机监听的端口（Minecraft 客户端连接 127.0.0.1:该端口）。</summary>
    public int LocalJoinPort { get; set; } = 25566;
}

public static class TunnelRuntime
{
    public static TunnelRegistry Registry { get; set; } = new();
    public static TunnelOptions Options { get; set; } = new();
}

/// <summary>
/// 隧道协议（纯 TCP，首行文本指令，之后为原始字节流）：
///   房主控制连接： `H &lt;roomId&gt; &lt;secret&gt;` → 服务端回 `OK`；之后服务端推送 `C &lt;token&gt;`（有加入者到来）
///   房主数据连接： `D &lt;token&gt;` → 服务端回 `OK`，之后与对应加入者双向透传
///   加入者连接：   `J &lt;roomId&gt;` → 服务端回 `OK` 后开始透传（服务端向房主推 C token，等待 D 连接，最长 15 秒）
/// </summary>
public sealed class TunnelRegistry
{
    private sealed class RoomState
    {
        public string Secret = string.Empty;
        public TcpClient? Control;
        public NetworkStream? ControlStream;
        public readonly object Gate = new();
    }

    private sealed class PendingJoin
    {
        public Guid RoomId;
        public TcpClient Joiner = null!;
        public NetworkStream JoinerStream = null!;
        public readonly TaskCompletionSource<(TcpClient Client, NetworkStream Stream)?> Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly ConcurrentDictionary<Guid, RoomState> _rooms = new();
    private readonly ConcurrentDictionary<string, PendingJoin> _pending = new();

    public void RegisterRoom(Guid roomId, string secret)
    {
        var state = _rooms.GetOrAdd(roomId, _ => new RoomState());
        state.Secret = secret;
    }

    /// <summary>停止隧道：断开房主控制连接并移除登记（pending 的加入者会超时/关闭）。</summary>
    public void UnregisterRoom(Guid roomId)
    {
        if (_rooms.TryRemove(roomId, out var state))
        {
            try { state.Control?.Close(); } catch { /* ignore */ }
            foreach (var kv in _pending.ToArray())
            {
                if (kv.Value.RoomId == roomId && _pending.TryRemove(kv.Key, out var pending))
                {
                    pending.Done.TrySetResult(null);
                }
            }
        }
    }

    public bool IsOnline(Guid roomId)
        => _rooms.TryGetValue(roomId, out var state) && state.Control is not null;

    internal bool AttachHost(Guid roomId, string secret, TcpClient client, NetworkStream stream)
    {
        if (!_rooms.TryGetValue(roomId, out var state))
        {
            return false;
        }

        lock (state.Gate)
        {
            if (state.Secret.Length == 0 || !string.Equals(state.Secret, secret, StringComparison.Ordinal))
            {
                return false;
            }

            var old = state.Control;
            state.Control = client;
            state.ControlStream = stream;
            if (old is not null && !ReferenceEquals(old, client))
            {
                try { old.Close(); } catch { /* ignore */ }
            }
        }

        return true;
    }

    internal void DetachHost(Guid roomId, TcpClient client)
    {
        if (_rooms.TryGetValue(roomId, out var state))
        {
            lock (state.Gate)
            {
                if (ReferenceEquals(state.Control, client))
                {
                    state.Control = null;
                    state.ControlStream = null;
                }
            }
        }
    }

    internal async Task JoinAsync(Guid roomId, TcpClient joiner, NetworkStream joinerStream, CancellationToken ct)
    {
        if (!_rooms.TryGetValue(roomId, out var state))
        {
            await WriteLineAsync(joinerStream, "ERR no room", ct);
            joiner.Close();
            return;
        }

        TcpClient? control;
        NetworkStream? controlStream;
        lock (state.Gate)
        {
            control = state.Control;
            controlStream = state.ControlStream;
        }

        if (control is null || controlStream is null)
        {
            await WriteLineAsync(joinerStream, "ERR host offline", ct);
            joiner.Close();
            return;
        }

        var token = Guid.NewGuid().ToString("N")[..12];
        var pending = new PendingJoin { RoomId = roomId, Joiner = joiner, JoinerStream = joinerStream };
        _pending[token] = pending;
        try
        {
            await WriteLineAsync(controlStream, "C " + token, ct);
        }
        catch
        {
            _pending.TryRemove(token, out _);
            try { control.Close(); } catch { /* ignore */ }
            await WriteLineAsync(joinerStream, "ERR host offline", ct);
            joiner.Close();
            return;
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));
        (TcpClient Client, NetworkStream Stream)? data;
        try
        {
            data = await pending.Done.Task.WaitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            data = null;
        }
        finally
        {
            _pending.TryRemove(token, out _);
        }

        if (data is null)
        {
            try { await WriteLineAsync(joinerStream, "ERR timeout", ct); } catch { /* ignore */ }
            joiner.Close();
            return;
        }

        // 协议约定：房主数据连接挂上后，先回加入者 `OK`，再开始双向透传
        await WriteLineAsync(joinerStream, "OK", ct);
        await PipeAsync(joiner, joinerStream, data.Value.Client, data.Value.Stream, ct);
    }

    internal async Task AttachDataAsync(string token, TcpClient client, NetworkStream stream, CancellationToken ct)
    {
        if (!_pending.TryGetValue(token, out var pending))
        {
            await WriteLineAsync(stream, "ERR bad token", ct);
            client.Close();
            return;
        }

        await WriteLineAsync(stream, "OK", ct);
        pending.Done.TrySetResult((client, stream));
    }

    internal static async Task WriteLineAsync(NetworkStream stream, string line, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(line + "\n");
        await stream.WriteAsync(bytes, ct);
        await stream.FlushAsync(ct);
    }

    internal static async Task PipeAsync(TcpClient a, NetworkStream sa, TcpClient b, NetworkStream sb, CancellationToken ct)
    {
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var t1 = sa.CopyToAsync(sb, linked.Token);
            var t2 = sb.CopyToAsync(sa, linked.Token);
            await Task.WhenAny(t1, t2);
            linked.Cancel();
            try { await Task.WhenAll(t1, t2); } catch { /* ignore */ }
        }
        catch
        {
            // ignore
        }
        finally
        {
            try { a.Close(); } catch { /* ignore */ }
            try { b.Close(); } catch { /* ignore */ }
        }
    }
}

/// <summary>隧道中继后台服务：监听 TunnelOptions.Port，按首行指令分流主机 / 数据 / 加入者连接。</summary>
public sealed class TunnelRelayService : BackgroundService
{
    private readonly TunnelOptions _options;
    private readonly TunnelRegistry _registry;
    private readonly ILogger<TunnelRelayService> _logger;

    public TunnelRelayService(TunnelOptions options, TunnelRegistry registry, ILogger<TunnelRelayService> logger)
    {
        _options = options;
        _registry = registry;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var listener = new TcpListener(IPAddress.Any, _options.Port);
        try
        {
            listener.Start();
            _logger.LogInformation("MChub 隧道中继已监听 :{Port}（对外公布 {Host}，加入端本机端口 {Local}）",
                _options.Port, _options.PublicHost, _options.LocalJoinPort);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MChub 隧道中继无法监听 :{Port}", _options.Port);
            return;
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception)
                {
                    continue;
                }

                _ = Task.Run(() => HandleAsync(client, stoppingToken), CancellationToken.None);
            }
        }
        finally
        {
            try { listener.Stop(); } catch { /* ignore */ }
        }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        client.NoDelay = true;
        var stream = client.GetStream();
        try
        {
            var first = await ReadLineAsync(stream, ct);
            if (string.IsNullOrWhiteSpace(first))
            {
                client.Close();
                return;
            }

            var parts = first.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (parts[0])
            {
                case "H" when parts.Length >= 3 && Guid.TryParse(parts[1], out var roomId):
                {
                    if (!_registry.AttachHost(roomId, parts[2], client, stream))
                    {
                        await TunnelRegistry.WriteLineAsync(stream, "ERR bad secret", ct);
                        client.Close();
                        return;
                    }

                    await TunnelRegistry.WriteLineAsync(stream, "OK", ct);
                    await WaitHostControlAsync(roomId, client, stream, ct);
                    return;
                }
                case "D" when parts.Length >= 2:
                    await _registry.AttachDataAsync(parts[1], client, stream, ct);
                    return;
                case "J" when parts.Length >= 2 && Guid.TryParse(parts[1], out var joinRoomId):
                    await _registry.JoinAsync(joinRoomId, client, stream, ct);
                    return;
                default:
                    await TunnelRegistry.WriteLineAsync(stream, "ERR bad command", ct);
                    client.Close();
                    return;
            }
        }
        catch
        {
            try { client.Close(); } catch { /* ignore */ }
        }
    }

    private async Task WaitHostControlAsync(Guid roomId, TcpClient client, NetworkStream stream, CancellationToken ct)
    {
        try
        {
            var buffer = new byte[256];
            while (!ct.IsCancellationRequested)
            {
                var n = await stream.ReadAsync(buffer, ct);
                if (n <= 0)
                {
                    break;
                }
                // 控制连接上客户端不发业务数据；收到任何数据都忽略（保活由 TCP 自身负责）
            }
        }
        catch
        {
            // ignore
        }
        finally
        {
            _registry.DetachHost(roomId, client);
            try { client.Close(); } catch { /* ignore */ }
        }
    }

    /// <summary>读取一行（最多 128 字节，遇到 \n 结束；兼容 \r\n）。</summary>
    private static async Task<string?> ReadLineAsync(NetworkStream stream, CancellationToken ct)
    {
        var buf = new List<byte>(64);
        var one = new byte[1];
        while (buf.Count < 128)
        {
            var n = await stream.ReadAsync(one.AsMemory(0, 1), ct);
            if (n == 0)
            {
                return null;
            }

            if (one[0] == (byte)'\n')
            {
                break;
            }

            if (one[0] == (byte)'\r')
            {
                continue;
            }

            buf.Add(one[0]);
        }

        return Encoding.UTF8.GetString(buf.ToArray());
    }
}

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MChub.App;

/// <summary>
/// P2P 联机中转隧道客户端（原生，v9）。
/// 协议（与服务器 Services/TunnelRelay.cs 对应）：
///   房主控制连接：`H &lt;roomId&gt; &lt;secret&gt;` → `OK`；随后服务器逐个推送 `C &lt;token&gt;`。
///   房主数据连接：`D &lt;token&gt;` → `OK`，与服务器双向透传；本端把数据接到本地游戏端口 127.0.0.1:&lt;lanPort&gt;。
///   加入者连接：  `J &lt;roomId&gt;` → 房主数据连接挂上后收到 `OK`，之后双向透传；
///                 本端在 127.0.0.1:&lt;localPort&gt; 监听，把每个本地连接桥接到隧道。
/// </summary>
public static class TunnelClient
{
    public static string? LastError { get; private set; }
    public static bool HostActive => _hostCtl is not null;
    public static bool JoinActive => _joiner is not null;

    private static readonly object Gate = new();
    private static TcpClient? _hostCtl;
    private static CancellationTokenSource? _hostCts;
    private static int _hostLanPort;
    private static string _relayHost = "";
    private static int _relayPort;
    private static readonly List<TcpClient> _hostData = new();

    private static TcpListener? _joiner;
    private static CancellationTokenSource? _joinCts;

    public static void StopAll() { StopHost(); StopJoin(); }

    public static void StopHost()
    {
        CancellationTokenSource? cts;
        lock (Gate)
        {
            cts = _hostCts; _hostCts = null;
            try { _hostCtl?.Close(); } catch { }
            _hostCtl = null;
            foreach (var c in _hostData) { try { c.Close(); } catch { } }
            _hostData.Clear();
        }
        try { cts?.Cancel(); cts?.Dispose(); } catch { }
    }

    public static void StopJoin()
    {
        CancellationTokenSource? cts;
        lock (Gate)
        {
            cts = _joinCts; _joinCts = null;
            try { _joiner?.Stop(); } catch { }
            _joiner = null;
        }
        try { cts?.Cancel(); cts?.Dispose(); } catch { }
    }

    public static async Task<bool> StartHostAsync(string roomId, string host, int port, string secret, int lanPort)
    {
        StopHost();
        LastError = null;
        var cts = new CancellationTokenSource();
        var ctl = new TcpClient { NoDelay = true };
        try
        {
            using (var to = CancellationTokenSource.CreateLinkedTokenSource(cts.Token))
            {
                to.CancelAfter(8000);
                await ctl.ConnectAsync(host, port, to.Token);
            }
            var s = ctl.GetStream();
            await WriteLineAsync(s, "H " + roomId + " " + secret, cts.Token);
            var line = await ReadLineAsync(s, cts.Token);
            if (line != "OK")
            {
                LastError = "隧道服务拒绝了房主连接：" + (line ?? "连接已断开");
                try { ctl.Close(); } catch { }
                return false;
            }
        }
        catch (Exception ex)
        {
            LastError = "连接隧道服务失败：" + ex.Message;
            try { ctl.Close(); } catch { }
            return false;
        }
        lock (Gate)
        {
            _hostCtl = ctl; _hostCts = cts; _hostLanPort = lanPort;
            _relayHost = host; _relayPort = port;
        }
        _ = Task.Run(() => HostControlLoopAsync(ctl, cts.Token));
        return true;
    }

    private static async Task HostControlLoopAsync(TcpClient ctl, CancellationToken ct)
    {
        try
        {
            var s = ctl.GetStream();
            while (!ct.IsCancellationRequested)
            {
                var line = await ReadLineAsync(s, ct);
                if (line is null) break;
                if (line.StartsWith("C ", StringComparison.Ordinal))
                {
                    var token = line.Substring(2).Trim();
                    if (token.Length > 0) _ = Task.Run(() => HostDataWorkerAsync(token, ct));
                }
            }
        }
        catch { }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                lock (Gate) { if (ReferenceEquals(_hostCtl, ctl)) { _hostCtl = null; try { ctl.Close(); } catch { } } }
            }
        }
    }

    private static async Task HostDataWorkerAsync(string token, CancellationToken ct)
    {
        var data = new TcpClient { NoDelay = true };
        TcpClient? game = null;
        try
        {
            using (var to = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                to.CancelAfter(8000);
                await data.ConnectAsync(_relayHost, _relayPort, to.Token);
            }
            var ds = data.GetStream();
            await WriteLineAsync(ds, "D " + token, ct);
            var line = await ReadLineAsync(ds, ct);
            if (line != "OK") { try { data.Close(); } catch { } return; }
            game = new TcpClient { NoDelay = true };
            try
            {
                using (var to = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    to.CancelAfter(4000);
                    await game.ConnectAsync(IPAddress.Loopback, _hostLanPort, to.Token);
                }
            }
            catch
            {
                try { data.Close(); } catch { }
                try { game.Close(); } catch { }
                return;
            }
            lock (Gate) _hostData.Add(data);
            await PipeAsync(data, game, ct);
        }
        catch { }
        finally
        {
            try { data.Close(); } catch { }
            try { game?.Close(); } catch { }
            lock (Gate) _hostData.Remove(data);
        }
    }

    public static bool StartJoin(string roomId, string host, int port, int localPort, out string? error)
    {
        StopJoin();
        LastError = null;
        error = null;
        var listener = new TcpListener(IPAddress.Loopback, localPort);
        try { listener.Start(); }
        catch (Exception ex)
        {
            error = "本地端口 " + localPort + " 被占用或无法监听：" + ex.Message;
            return false;
        }
        var cts = new CancellationTokenSource();
        lock (Gate) { _joiner = listener; _joinCts = cts; }
        _ = Task.Run(() => JoinAcceptLoopAsync(listener, roomId, host, port, cts.Token));
        return true;
    }

    private static async Task JoinAcceptLoopAsync(TcpListener listener, string roomId, string host, int port, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient local;
                try { local = await listener.AcceptTcpClientAsync(ct); } catch { break; }
                _ = Task.Run(() => JoinWorkerAsync(local, roomId, host, port, ct));
            }
        }
        catch { }
    }

    private static async Task JoinWorkerAsync(TcpClient local, string roomId, string host, int port, CancellationToken ct)
    {
        var remote = new TcpClient { NoDelay = true };
        try
        {
            using (var to = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                to.CancelAfter(8000);
                await remote.ConnectAsync(host, port, to.Token);
            }
            var rs = remote.GetStream();
            await WriteLineAsync(rs, "J " + roomId, ct);
            var line = await ReadLineAsync(rs, ct);
            if (line != "OK")
            {
                try { local.Close(); } catch { }
                try { remote.Close(); } catch { }
                return;
            }
            await PipeAsync(local, remote, ct);
        }
        catch
        {
            try { local.Close(); } catch { }
            try { remote.Close(); } catch { }
        }
    }

    private static async Task PipeAsync(TcpClient a, TcpClient b, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var t1 = CopyAsync(a.GetStream(), b.GetStream(), cts.Token);
        var t2 = CopyAsync(b.GetStream(), a.GetStream(), cts.Token);
        await Task.WhenAny(t1, t2);
        try { cts.Cancel(); } catch { }
        try { a.Close(); } catch { }
        try { b.Close(); } catch { }
        try { await Task.WhenAll(t1, t2); } catch { }
    }

    private static async Task CopyAsync(Stream from, Stream to, CancellationToken ct)
    {
        var buf = new byte[16384];
        try
        {
            while (true)
            {
                var n = await from.ReadAsync(buf.AsMemory(0, buf.Length), ct);
                if (n <= 0) break;
                await to.WriteAsync(buf.AsMemory(0, n), ct);
                await to.FlushAsync(ct);
            }
        }
        catch { }
    }

    private static async Task<string?> ReadLineAsync(Stream s, CancellationToken ct)
    {
        var sb = new StringBuilder();
        var one = new byte[1];
        while (sb.Length < 512)
        {
            var n = await s.ReadAsync(one, ct);
            if (n <= 0) return sb.Length > 0 ? sb.ToString() : null;
            var ch = (char)one[0];
            if (ch == '\n') return sb.ToString().TrimEnd('\r');
            sb.Append(ch);
        }
        return sb.ToString();
    }

    private static async Task WriteLineAsync(Stream s, string line, CancellationToken ct)
    {
        var b = Encoding.ASCII.GetBytes(line + "\n");
        await s.WriteAsync(b, ct);
        await s.FlushAsync(ct);
    }
}

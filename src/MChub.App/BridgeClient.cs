using System.Text.Json;
using System.Text.Json.Nodes;

namespace MChub.App;

/// <summary>原生页面层与 BridgeService 之间的请求/响应通道（替代旧网页的 chrome.webview.postMessage）。</summary>
public sealed class Bridge
{
    private sealed class Pending
    {
        public int Id;
        public string[] Types = Array.Empty<string>();
        public TaskCompletionSource<JsonElement> Tcs = null!;
    }

    private readonly Action<string> _send;
    private readonly List<Pending> _pending = new();
    private int _seq;

    public event Action<JsonElement>? OnMessage;

    public Bridge(Action<string> send) { _send = send; }

    public async Task<JsonElement> RequestAsync(string cmd, object? payload = null, string[]? types = null, int timeoutMs = 120000)
    {
        var id = Interlocked.Increment(ref _seq);
        var node = payload is null ? new JsonObject() : JsonNode.Parse(JsonSerializer.Serialize(payload))!.AsObject();
        node["cmd"] = cmd;
        node["id"] = id;
        var p = new Pending { Id = id, Types = types ?? Array.Empty<string>(), Tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously) };
        lock (_pending) _pending.Add(p);
        try
        {
            _send(node.ToJsonString());
            using var cts = new CancellationTokenSource(timeoutMs);
            using var reg = cts.Token.Register(() => p.Tcs.TrySetException(new TimeoutException("bridge timeout: " + cmd)));
            return await p.Tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            lock (_pending) _pending.Remove(p);
        }
    }

    public void Handle(string json)
    {
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(json);
            root = doc.RootElement.Clone();
        }
        catch
        {
            return;
        }

        if (root.ValueKind == JsonValueKind.String)
        {
            var inner = root.GetString();
            if (!string.IsNullOrEmpty(inner)) Handle(inner);
            return;
        }

        try { OnMessage?.Invoke(root); } catch { }

        if (root.ValueKind == JsonValueKind.Object && root.Get("id") is { } idEl && idEl.ValueKind == JsonValueKind.Number && idEl.TryGetInt32(out var id))
        {
            Pending? hit = null;
            lock (_pending) hit = _pending.FirstOrDefault(x => x.Id == id);
            if (hit is not null) hit.Tcs.TrySetResult(root);
        }
    }
}

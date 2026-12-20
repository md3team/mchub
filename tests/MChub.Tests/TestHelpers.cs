using System.Net;
using System.Net.Http.Headers;

namespace MChub.Tests;

internal static class TempDir
{
    public static string Create()
    {
        var path = Path.Combine(Path.GetTempPath(), "mchub-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    public static void Cleanup(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch
        {
            // 测试清理失败不影响结果。
        }
    }
}

/// <summary>支持 Range 请求与 HEAD 的假服务器。</summary>
internal sealed class RangeHttpHandler : HttpMessageHandler
{
    private readonly byte[] _payload;

    public RangeHttpHandler(byte[] payload) => _payload = payload;

    public List<string> RequestedRanges { get; } = [];

    public Func<HttpRequestMessage, HttpResponseMessage?>? Override { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (Override?.Invoke(request) is { } custom)
        {
            return Task.FromResult(custom);
        }

        if (request.Method == HttpMethod.Head)
        {
            var head = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(_payload),
            };
            return Task.FromResult(head);
        }

        var range = request.Headers.Range?.Ranges.FirstOrDefault();
        if (range?.From is long from)
        {
            var to = Math.Min(range.To ?? _payload.Length - 1, _payload.Length - 1);
            RequestedRanges.Add($"{from}-{to}");
            var bytes = _payload.AsSpan((int)from, (int)(to - from + 1)).ToArray();
            var response = new HttpResponseMessage(HttpStatusCode.PartialContent)
            {
                Content = new ByteArrayContent(bytes),
            };
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, _payload.Length);
            return Task.FromResult(response);
        }

        RequestedRanges.Add("0-end");
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(_payload),
        });
    }
}

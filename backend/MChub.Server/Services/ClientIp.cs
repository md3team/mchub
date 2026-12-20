using System.Net;

namespace MChub.Server.Services;

/// <summary>取客户端 IP：优先 X-Forwarded-For 的第一个地址，其次 X-Real-IP，最后为连接地址。</summary>
public static class ClientIpExtensions
{
    public static string? GetClientIp(this HttpContext context)
    {
        var forwarded = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            var first = forwarded.Split(',', 2)[0].Trim();
            if (first.Length > 0 && IPAddress.TryParse(first, out var forwardedIp))
            {
                return Normalize(forwardedIp);
            }
        }

        var realIp = context.Request.Headers["X-Real-IP"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(realIp) && IPAddress.TryParse(realIp.Trim(), out var real))
        {
            return Normalize(real);
        }

        var remote = context.Connection.RemoteIpAddress;
        return remote is null ? null : Normalize(remote);
    }

    private static string Normalize(IPAddress address)
        => address.IsIPv4MappedToIPv6 ? address.MapToIPv4().ToString() : address.ToString();
}

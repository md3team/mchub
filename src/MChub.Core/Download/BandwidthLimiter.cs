using System.Diagnostics;

namespace MChub.Core.Download;

/// <summary>
/// 全局限速器（令牌桶/预约时间戳实现）：多个并发下载共享同一份每秒字节额度。
/// 每次写入 <paramref name="bytes"/> 字节后调用 <see cref="WaitAsync"/>，按累计时间片 sleep，
/// 从而把整体吞吐压到设定上限附近。
/// </summary>
public sealed class BandwidthLimiter
{
    private readonly long _bytesPerSecond;
    private readonly object _gate = new();
    private long _nextTimestamp;

    public BandwidthLimiter(long bytesPerSecond)
    {
        if (bytesPerSecond <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bytesPerSecond), "限速必须大于 0 字节/秒。");
        }

        _bytesPerSecond = bytesPerSecond;
    }

    public long BytesPerSecond => _bytesPerSecond;

    /// <summary>按本次写入的字节数预约时间片，必要时等待到额度可用（可被取消）。</summary>
    public async ValueTask WaitAsync(int bytes, CancellationToken cancellationToken = default)
    {
        if (bytes <= 0)
        {
            return;
        }

        long delayTicks;
        lock (_gate)
        {
            var now = Stopwatch.GetTimestamp();
            var start = Math.Max(now, _nextTimestamp);
            var duration = (long)(bytes * (double)Stopwatch.Frequency / _bytesPerSecond);
            _nextTimestamp = start + duration;
            delayTicks = _nextTimestamp - now;
        }

        if (delayTicks <= 0)
        {
            return;
        }

        var delay = TimeSpan.FromSeconds((double)delayTicks / Stopwatch.Frequency);
        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
    }
}

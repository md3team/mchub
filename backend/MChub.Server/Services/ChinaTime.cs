namespace MChub.Server.Services;

/// <summary>时间统一按 UTC+8（北京时间）计算"今天"，用于隐藏分每日恢复与投稿日界。</summary>
public static class ChinaTime
{
    public static readonly TimeSpan UtcOffset = TimeSpan.FromHours(8);

    public static DateOnly Today => ToDate(DateTimeOffset.UtcNow);

    public static DateOnly ToDate(DateTimeOffset time)
        => DateOnly.FromDateTime((time.ToUniversalTime() + UtcOffset).DateTime);

    /// <summary>北京时间某天 00:00 对应的 UTC 时刻。</summary>
    public static DateTimeOffset StartOfDayUtc(DateOnly date)
        => new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), UtcOffset).ToUniversalTime();

    public static DateTimeOffset StartOfNextDayUtc(DateOnly date) => StartOfDayUtc(date.AddDays(1));
}

using System.Globalization;

namespace MChub.Server.Services;

/// <summary>
/// 中国农历（1900–2100）与节日查询，纯 C# 实现，不依赖外部库。
/// 农历编码表与节气表沿用通行的 lunarInfo / lTermInfo 数据（与 solarlunar 等实现一致）。
/// </summary>
public static class LunarCalendar
{
    public const int MinYear = 1900;
    public const int MaxYear = 2100;

    // 1900–2100 年农历编码表：低 4 位为闰月月份（0 表示无闰月），0x10000 位为闰月大小，其余位为十二个月大小月。
    private static readonly int[] LunarInfo =
    {
        0x04bd8, 0x04ae0, 0x0a570, 0x054d5, 0x0d260, 0x0d950, 0x16554, 0x056a0, 0x09ad0, 0x055d2,
        0x04ae0, 0x0a5b6, 0x0a4d0, 0x0d250, 0x1d255, 0x0b540, 0x0d6a0, 0x0ada2, 0x095b0, 0x14977,
        0x04970, 0x0a4b0, 0x0b4b5, 0x06a50, 0x06d40, 0x1ab54, 0x02b60, 0x09570, 0x052f2, 0x04970,
        0x06566, 0x0d4a0, 0x0ea50, 0x06e95, 0x05ad0, 0x02b60, 0x186e3, 0x092e0, 0x1c8d7, 0x0c950,
        0x0d4a0, 0x1d8a6, 0x0b550, 0x056a0, 0x1a5b4, 0x025d0, 0x092d0, 0x0d2b2, 0x0a950, 0x0b557,
        0x06ca0, 0x0b550, 0x15355, 0x04da0, 0x0a5b0, 0x14573, 0x052b0, 0x0a9a8, 0x0e950, 0x06aa0,
        0x0aea6, 0x0ab50, 0x04b60, 0x0aae4, 0x0a570, 0x05260, 0x0f263, 0x0d950, 0x05b57, 0x056a0,
        0x096d0, 0x04dd5, 0x04ad0, 0x0a4d0, 0x0d4d4, 0x0d250, 0x0d558, 0x0b540, 0x0b6a0, 0x195a6,
        0x095b0, 0x049b0, 0x0a974, 0x0a4b0, 0x0b27a, 0x06a50, 0x06d40, 0x0af46, 0x0ab60, 0x09570,
        0x04af5, 0x04970, 0x064b0, 0x074a3, 0x0ea50, 0x06b58, 0x05ac0, 0x0ab60, 0x096d5, 0x092e0,
        0x0c960, 0x0d954, 0x0d4a0, 0x0da50, 0x07552, 0x056a0, 0x0abb7, 0x025d0, 0x092d0, 0x0cab5,
        0x0a950, 0x0b4a0, 0x0baa4, 0x0ad50, 0x055d9, 0x04ba0, 0x0a5b0, 0x15176, 0x052b0, 0x0a930,
        0x07954, 0x06aa0, 0x0ad50, 0x05b52, 0x04b60, 0x0a6e6, 0x0a4e0, 0x0d260, 0x0ea65, 0x0d530,
        0x05aa0, 0x076a3, 0x096d0, 0x04afb, 0x04ad0, 0x0a4d0, 0x1d0b6, 0x0d250, 0x0d520, 0x0dd45,
        0x0b5a0, 0x056d0, 0x055b2, 0x049b0, 0x0a577, 0x0a4b0, 0x0aa50, 0x1b255, 0x06d20, 0x0ada0,
        0x14b63, 0x09370, 0x049f8, 0x04970, 0x064b0, 0x168a6, 0x0ea50, 0x06b20, 0x1a6c4, 0x0aae0,
        0x092e0, 0x0d2e3, 0x0c960, 0x0d557, 0x0d4a0, 0x0da50, 0x05d55, 0x056a0, 0x0a6d0, 0x055d4,
        0x052d0, 0x0a9b8, 0x0a950, 0x0b4a0, 0x0b6a6, 0x0ad50, 0x055a0, 0x0aba4, 0x0a5b0, 0x052b0,
        0x0b273, 0x06930, 0x07337, 0x06aa0, 0x0ad50, 0x14b55, 0x04b60, 0x0a570, 0x054e4, 0x0d160,
        0x0e968, 0x0d520, 0x0daa0, 0x16aa6, 0x056d0, 0x04ae0, 0x0a9d4, 0x0a4d0, 0x0d150, 0x0f252,
        0x0d520,
    };

    // 1900–2100 年清明所在公历日（4 月 4/5/6 日）。
    private static readonly byte[] QingmingDays =
    {
        5, 5, 6, 6, 5, 5, 6, 6, 5, 5, 6, 6, 5, 5, 5, 6, 5, 5, 5, 6,
        5, 5, 5, 6, 5, 5, 5, 6, 5, 5, 5, 6, 5, 5, 5, 6, 5, 5, 5, 6,
        5, 5, 5, 6, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5,
        5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 4, 5, 5, 5,
        4, 5, 5, 5, 4, 5, 5, 5, 4, 5, 5, 5, 4, 5, 5, 5, 4, 5, 5, 5,
        4, 5, 5, 5, 4, 5, 5, 5, 4, 4, 5, 5, 4, 4, 5, 5, 4, 4, 5, 5,
        4, 4, 5, 5, 4, 4, 5, 5, 4, 4, 5, 5, 4, 4, 5, 5, 4, 4, 5, 5,
        4, 4, 4, 5, 4, 4, 4, 5, 4, 4, 4, 5, 4, 4, 4, 5, 4, 4, 4, 5,
        4, 4, 4, 5, 4, 4, 4, 5, 4, 4, 4, 5, 4, 4, 4, 4, 4, 4, 4, 4,
        4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4,
        5,
    };

    // 农历节日（按"节日当天不是闰月"的规则命中）。
    private static readonly (int Month, int Day, string Name)[] LunarFestivals =
    {
        (1, 1, "春节"), (1, 15, "元宵"), (2, 2, "龙抬头"), (3, 3, "上巳"), (5, 5, "端午"),
        (7, 7, "七夕"), (7, 15, "中元"), (8, 15, "中秋"), (9, 9, "重阳"), (12, 8, "腊八"), (12, 23, "小年"),
    };

    // 公历节日。
    private static readonly (int Month, int Day, string Name)[] SolarFestivals =
    {
        (1, 1, "元旦"), (2, 14, "情人节"), (4, 1, "愚人节"), (5, 1, "五一"), (5, 4, "青年节"),
        (6, 1, "六一"), (7, 1, "建党节"), (8, 1, "建军节"), (9, 10, "教师节"), (10, 1, "国庆"),
        (10, 31, "万圣夜"), (11, 11, "光棍节"), (12, 24, "平安夜"), (12, 25, "圣诞节"),
        (8, 14, "MD3纪念日"),
    };

    // 同一天命中多个节日时的优先级（靠前的优先），未列出的按命中顺序排在其后。
    private static readonly string[] FestivalPriority =
    {
        "MD3纪念日", "春节", "除夕", "中秋", "端午", "清明", "国庆", "元宵", "七夕", "重阳", "腊八", "小年", "龙抬头", "上巳", "中元",
        "元旦", "情人节", "愚人节", "五一", "青年节", "六一", "建党节", "建军节", "教师节", "万圣夜", "光棍节", "平安夜", "圣诞节",
    };

    public static bool IsSupported(int year) => year >= MinYear && year <= MaxYear;

    private static int YearInfo(int year) => LunarInfo[year - MinYear];

    /// <summary>该农历年的闰月月份，0 表示无闰月。</summary>
    public static int LeapMonth(int year) => IsSupported(year) ? YearInfo(year) & 0xF : 0;

    private static int LeapDays(int year)
    {
        if (LeapMonth(year) == 0) return 0;
        return (YearInfo(year) & 0x10000) != 0 ? 30 : 29;
    }

    /// <summary>农历某年某月（1–12，不含闰月）的天数。</summary>
    public static int MonthDays(int year, int month)
    {
        if (!IsSupported(year) || month < 1 || month > 12) return 0;
        return (YearInfo(year) & (0x10000 >> month)) != 0 ? 30 : 29;
    }

    /// <summary>农历某年的总天数（含闰月）。</summary>
    public static int YearDays(int year)
    {
        if (!IsSupported(year)) return 0;
        var info = YearInfo(year);
        var sum = 348;
        for (var mask = 0x8000; mask > 0x8; mask >>= 1)
            if ((info & mask) != 0) sum++;
        return sum + LeapDays(year);
    }

    /// <summary>公历转农历。农历年份范围为 1900–2100（公历 1900-01-31 起）。</summary>
    public static LunarDate SolarToLunar(int year, int month, int day)
    {
        if (!IsSupported(year))
            throw new ArgumentOutOfRangeException(nameof(year), "农历仅支持 1900–2100 年。");
        var solar = new DateOnly(year, month, day);
        var offset = solar.DayNumber - new DateOnly(MinYear, 1, 31).DayNumber;
        if (offset < 0)
            throw new ArgumentOutOfRangeException(nameof(year), "农历仅支持 1900–2100 年。");

        int lunarYear;
        var temp = 0;
        for (lunarYear = MinYear; lunarYear <= MaxYear && offset > 0; lunarYear++)
        {
            temp = YearDays(lunarYear);
            offset -= temp;
        }
        if (offset < 0)
        {
            offset += temp;
            lunarYear--;
        }

        var leap = LeapMonth(lunarYear);
        var isLeap = false;
        int lunarMonth;
        for (lunarMonth = 1; lunarMonth < 13 && offset > 0; lunarMonth++)
        {
            if (leap > 0 && lunarMonth == leap + 1 && !isLeap)
            {
                lunarMonth--;
                isLeap = true;
                temp = LeapDays(lunarYear);
            }
            else
            {
                temp = MonthDays(lunarYear, lunarMonth);
            }
            if (isLeap && lunarMonth == leap + 1) isLeap = false;
            offset -= temp;
        }
        if (offset == 0 && leap > 0 && lunarMonth == leap + 1)
        {
            if (isLeap)
            {
                isLeap = false;
            }
            else
            {
                isLeap = true;
                lunarMonth--;
            }
        }
        if (offset < 0)
        {
            offset += temp;
            lunarMonth--;
        }

        return new LunarDate(lunarYear, lunarMonth, offset + 1, isLeap);
    }

    /// <summary>农历转公历（isLeapMonth 为 true 时表示闰月）。超出 1900–2100 范围抛异常。</summary>
    public static DateOnly LunarToSolar(int lunarYear, int lunarMonth, int lunarDay, bool isLeapMonth = false)
    {
        if (!IsSupported(lunarYear)) throw new ArgumentOutOfRangeException(nameof(lunarYear), "农历仅支持 1900–2100 年。");
        if (lunarMonth < 1 || lunarMonth > 12) throw new ArgumentOutOfRangeException(nameof(lunarMonth), "农历月份必须在 1–12 之间。");
        var leap = LeapMonth(lunarYear);
        if (isLeapMonth && leap != lunarMonth) throw new ArgumentOutOfRangeException(nameof(lunarMonth), "该年没有对应的闰月。");
        var days = isLeapMonth ? LeapDays(lunarYear) : MonthDays(lunarYear, lunarMonth);
        if (lunarDay < 1 || lunarDay > days) throw new ArgumentOutOfRangeException(nameof(lunarDay), "农历日期超出该月天数。");

        var offset = 0;
        for (var i = MinYear; i < lunarYear; i++) offset += YearDays(i);
        for (var i = 1; i < lunarMonth; i++) offset += MonthDays(lunarYear, i);
        // 闰月排在正常月之后：目标月份在闰月之后才计入闰月天数；目标是闰月本身则先过完正常月。
        if (leap > 0 && leap < lunarMonth) offset += LeapDays(lunarYear);
        if (isLeapMonth) offset += MonthDays(lunarYear, lunarMonth);
        offset += lunarDay - 1;
        return new DateOnly(MinYear, 1, 31).AddDays(offset);
    }

    /// <summary>该公历日期命中的全部节日（可能多个，如 2020-10-01 同时命中"中秋"与"国庆"）。</summary>
    public static IReadOnlyList<string> GetFestivals(int year, int month, int day)
    {
        var hits = new List<string>();
        if (!IsSupported(year)) return hits;
        var date = new DateOnly(year, month, day);

        if (month == 4 && day == QingmingDays[year - MinYear]) hits.Add("清明");
        foreach (var (m, d, name) in SolarFestivals)
            if (m == month && d == day) hits.Add(name);

        // 农历 1900 年自 1900-01-31 开始，这之前只有公历节日。
        if (date.DayNumber < new DateOnly(MinYear, 1, 31).DayNumber) return hits;

        var lunar = SolarToLunar(year, month, day);
        if (!lunar.IsLeapMonth)
        {
            foreach (var (m, d, name) in LunarFestivals)
                if (m == lunar.Month && d == lunar.Day) hits.Add(name);
        }
        // 除夕 = 下一个农历年的春节（正月初一）前一天。农历 2100 年的除夕在 2101 年，超出范围不判定。
        if (lunar.Year < MaxYear && date.DayNumber == LunarToSolar(lunar.Year + 1, 1, 1).DayNumber - 1) hits.Add("除夕");

        return hits;
    }

    /// <summary>返回该公历日期的主节日名（按优先级取一个），无节日返回 null。</summary>
    public static string? GetPrimaryFestival(int year, int month, int day)
    {
        var hits = GetFestivals(year, month, day);
        if (hits.Count == 0) return null;
        foreach (var name in FestivalPriority)
            if (hits.Contains(name)) return name;
        return hits[0];
    }

    /// <summary>解析 "yyyy-MM-dd"，非法返回 null。</summary>
    public static DateOnly? ParseDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        return DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
    }
}

/// <summary>农历日期。</summary>
public sealed record LunarDate(int Year, int Month, int Day, bool IsLeapMonth);

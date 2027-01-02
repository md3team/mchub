using Microsoft.EntityFrameworkCore;

namespace MChub.Server.Data;

/// <summary>标语种子数据（Term 表为空时写入，来自 v6 契约 C.8）。</summary>
public static class TermSeeder
{
    public static void SeedIfEmpty(AppDbContext db)
    {
        if (db.Terms.Any())
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var terms = new List<Term>();

        void Add(string text, string category, string? festivalName = null, int weight = 1)
            => terms.Add(new Term
            {
                Text = text,
                Category = category,
                FestivalName = festivalName,
                Weight = weight,
                Active = true,
                Official = true,
                CreatedAt = now,
            });

        // 节日官方标语
        Add("老师们新年快乐呀！", "festival", "春节");
        Add("劳动光荣", "festival", "五一");
        Add("端午安康", "festival", "端午");
        Add("清明时节雨纷纷，路上行人欲断魂。", "festival", "清明");
        Add("中秋快乐！团团圆圆！", "festival", "中秋");
        Add("给二傻子买两个瓜子去", "festival", "愚人节");
        Add("国庆快乐", "festival", "国庆");
        Add("童真是世界给我们的第二份礼物。", "festival", "六一");
        Add("你知道么？今天 MD3 成立啦！！", "festival", "MD3纪念日", 2);

        // 日常标语（契约中的 7 条 + 补充 4 条，共 11 条）
        Add("核电站，轻而易举", "daily");
        Add("朋友是游戏的最高配置", "daily");
        Add("小知识：末地烛可以合成", "daily");
        Add("君临天下", "daily");
        Add("饮食均衡", "daily");
        Add("今天的红石也在发光", "daily");
        Add("愿你今天挖到钻石", "daily");
        Add("红石不亮，心也不慌", "daily");
        Add("这世界很大，先去挖点矿吧", "daily");
        Add("今天的你比昨天更强了一点", "daily");
        Add("没有坏天气，只有没穿好的装备", "daily");

        db.Terms.AddRange(terms);
        db.SaveChanges();
    }

    /// <summary>已存在的库补充后加的种子标语（按文本判重，幂等）。</summary>
    public static void EnsureExtraTerms(AppDbContext db)
    {
        var extra = new (string Text, string Category, string FestivalName, int Weight)[]
        {
            ("你知道么？今天 MD3 成立啦！！", "festival", "MD3纪念日", 2),
        };

        var texts = db.Terms.AsNoTracking().Select(t => t.Text).ToList();
        var now = DateTimeOffset.UtcNow;
        var added = false;
        foreach (var (text, category, festival, weight) in extra)
        {
            if (texts.Contains(text))
            {
                continue;
            }

            db.Terms.Add(new Term
            {
                Text = text,
                Category = category,
                FestivalName = festival,
                Weight = weight,
                Active = true,
                Official = true,
                CreatedAt = now,
            });
            added = true;
        }

        if (added)
        {
            db.SaveChanges();
        }
    }
}

using System;
using System.Collections.Generic;

/// <summary>
/// 生活账本：章节流水 + 玩家盖过的「记一笔」标签。
/// 流水在 data/phone/life_ledger.json；标签和看过的条目挂进存档 lifeLedger。
/// 老档没有这个字段时按空账处理，不升存档版本。
/// </summary>
public static class LifeLedgerData
{
    public class Entry
    {
        public string Id { get; set; } = "";
        public int Chapter { get; set; }
        public string DateLabel { get; set; } = "";
        public string Merchant { get; set; } = "";
        public string Category { get; set; } = "";
        public double Amount { get; set; }
        public string WryNote { get; set; } = "";
        public string ConditionFlag { get; set; } = "";
        public bool IsHighlight { get; set; }
        public bool SpentOnHer { get; set; }
        public bool SavedOnSelf { get; set; }
    }

    public class LedgerFile
    {
        public string Title { get; set; } = "账本";
        public string Subtitle { get; set; } = "零钱明细";
        public List<string> MemoryTags { get; set; } = new();
        public List<Entry> Entries { get; set; } = new();
    }

    public class LifeLedgerSave
    {
        public Dictionary<string, string> tags { get; set; }
        public List<string> viewed { get; set; }
        public List<Entry> live { get; set; }
    }

    private static LedgerFile data;
    private static readonly Dictionary<string, string> tags = new();
    private static readonly HashSet<string> viewed = new();
    private static readonly List<Entry> live = new();
    private static int liveSerial;

    public static LedgerFile Data =>
        data ??= DataStore.LoadJson<LedgerFile>("res://data/phone/life_ledger.json") ?? new LedgerFile();

    public static IReadOnlyList<string> MemoryTags =>
        Data.MemoryTags != null && Data.MemoryTags.Count > 0
            ? Data.MemoryTags
            : new List<string> { "值了", "当时好穷", "想起来还是会笑" };

    public static void Reset()
    {
        tags.Clear();
        viewed.Clear();
        live.Clear();
        liveSerial = 0;
    }

    public static LifeLedgerSave Export()
    {
        return new LifeLedgerSave
        {
            tags = new Dictionary<string, string>(tags),
            viewed = new List<string>(viewed),
            live = new List<Entry>(live),
        };
    }

    public static void Import(LifeLedgerSave save)
    {
        tags.Clear();
        viewed.Clear();
        if (save == null)
            return;
        if (save.tags != null)
        {
            foreach (var pair in save.tags)
            {
                if (!string.IsNullOrEmpty(pair.Key) && !string.IsNullOrEmpty(pair.Value))
                    tags[pair.Key] = pair.Value;
            }
        }
        if (save.viewed != null)
        {
            foreach (var id in save.viewed)
            {
                if (!string.IsNullOrEmpty(id))
                    viewed.Add(id);
            }
        }
        live.Clear();
        liveSerial = 0;
        if (save.live != null)
        {
            foreach (var entry in save.live)
            {
                if (entry == null || string.IsNullOrEmpty(entry.Id))
                    continue;
                live.Add(entry);
                liveSerial++;
            }
        }
    }

    /// <summary>自由活动日当场记下的流水。老档没有 live 字段时按空账。</summary>
    public static void RecordLive(string merchant, string category, double amount, string wryNote,
        bool spentOnHer = false, bool savedOnSelf = false, bool highlight = false)
    {
        if (string.IsNullOrEmpty(merchant))
            return;
        liveSerial++;
        var gm = GameManager.Instance;
        int chapter = gm?.StoryChapter ?? gm?.CurrentChapter ?? 1;
        if (chapter <= 0 || chapter >= 99)
            chapter = Math.Max(1, gm?.FurthestChapter ?? 1);
        live.Add(new Entry
        {
            Id = $"live_{liveSerial}_{merchant}",
            Chapter = chapter,
            DateLabel = $"自由活动日 · 第 {CityFreeDayState.Day} 天",
            Merchant = merchant,
            Category = string.IsNullOrEmpty(category) ? "其他" : category,
            Amount = amount,
            WryNote = wryNote ?? "",
            IsHighlight = highlight,
            SpentOnHer = spentOnHer,
            SavedOnSelf = savedOnSelf,
        });
    }

    public static IReadOnlyList<Entry> LiveEntries => live;

    public static string TagOf(string id) =>
        !string.IsNullOrEmpty(id) && tags.TryGetValue(id, out var tag) ? tag : "";

    public static bool IsViewed(string id) =>
        !string.IsNullOrEmpty(id) && viewed.Contains(id);

    public static void MarkViewed(string id)
    {
        if (string.IsNullOrEmpty(id) || !viewed.Add(id))
            return;
        GameManager.Instance?.SaveGame();
    }

    public static void Stamp(string id, string tag)
    {
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(tag))
            return;
        tags[id] = tag;
        viewed.Add(id);
        GameManager.Instance?.SaveGame();
    }

    /// <summary>当前进度下能看见的流水。约会章按故事顺序解锁，避免第十三章提前看见玻璃房账单。</summary>
    public static List<Entry> VisibleEntries()
    {
        var list = new List<Entry>();
        var gm = GameManager.Instance;
        int reached = gm?.FurthestChapter ?? gm?.StoryChapter ?? 0;
        if (gm != null && (gm.Cleared || gm.CurrentChapter >= 99))
            reached = 21;
        if (gm != null && gm.CurrentChapter == ChapterJump.DateChapter
            && ChapterJump.StoryRank(reached) < ChapterJump.StoryRank(ChapterJump.DateChapter))
            reached = ChapterJump.DateChapter;

        int reachedRank = ChapterJump.StoryRank(reached);
        foreach (var entry in Data.Entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Id))
                continue;
            int entryRank = ChapterJump.StoryRank(entry.Chapter);
            if (entryRank < 0 || reachedRank < entryRank)
                continue;
            if (!string.IsNullOrEmpty(entry.ConditionFlag) && gm?.HasChoice(entry.ConditionFlag) != true)
                continue;
            list.Add(entry);
        }
        foreach (var entry in live)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Id))
                continue;
            list.Add(entry);
        }
        return list;
    }

    public static void Totals(List<Entry> entries, out double income, out double expense, out double balance,
        out double spentOnHer, out double savedOnSelf)
    {
        income = 0;
        expense = 0;
        spentOnHer = 0;
        savedOnSelf = 0;
        if (entries == null)
        {
            balance = 0;
            return;
        }
        foreach (var entry in entries)
        {
            if (entry.Amount >= 0)
                income += entry.Amount;
            else
                expense += -entry.Amount;
            if (entry.SpentOnHer && entry.Amount < 0)
                spentOnHer += -entry.Amount;
            if (entry.SavedOnSelf && entry.Amount < 0)
                savedOnSelf += -entry.Amount;
        }
        balance = income - expense;
    }
}

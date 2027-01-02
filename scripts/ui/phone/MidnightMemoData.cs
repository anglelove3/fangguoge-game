using System.Collections.Generic;

/// <summary>
/// 深夜备忘录的数据与存档。
/// json 管条目；玩家读过哪些、补了哪一句、划掉重想，记在 midnightMemos。
/// 老存档没有这个键时按空账导入，不影响旧档。
/// </summary>
public static class MidnightMemoData
{
    public class MemoEntry
    {
        public string Id { get; set; } = "";
        public int Chapter { get; set; }
        public string DateLabel { get; set; } = "";
        public string EditCount { get; set; } = "";
        public string Title { get; set; } = "";
        public List<string> CrossedOutLines { get; set; } = new();
        public List<string> FinalLines { get; set; } = new();
        public List<string> PlayerAppendChoices { get; set; } = new();
    }

    public class MemoFile
    {
        public List<MemoEntry> Memos { get; set; } = new();
    }

    /// <summary>挂在主存档 midnightMemos 下。缺字段按空处理。</summary>
    public class MidnightMemoSave
    {
        public List<string> readIds { get; set; } = new();
        public Dictionary<string, int> footnotes { get; set; } = new();
        public List<string> crossedHidden { get; set; } = new();
    }

    private static MemoFile data;
    private static readonly HashSet<string> readIdSet = new();
    private static readonly Dictionary<string, int> footnoteMap = new();
    private static readonly HashSet<string> crossedHiddenSet = new();

    public static MemoFile Data =>
        data ??= DataStore.LoadJson<MemoFile>("res://data/phone/midnight_memos.json") ?? new MemoFile();

    public static void Reset()
    {
        readIdSet.Clear();
        footnoteMap.Clear();
        crossedHiddenSet.Clear();
    }

    public static MidnightMemoSave Export() => new()
    {
        readIds = new List<string>(readIdSet),
        footnotes = new Dictionary<string, int>(footnoteMap),
        crossedHidden = new List<string>(crossedHiddenSet),
    };

    public static void Import(MidnightMemoSave save)
    {
        Reset();
        if (save == null)
            return;
        foreach (var id in save.readIds ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                readIdSet.Add(id);
        foreach (var pair in save.footnotes ?? new Dictionary<string, int>())
            if (!string.IsNullOrEmpty(pair.Key))
                footnoteMap[pair.Key] = pair.Value;
        foreach (var id in save.crossedHidden ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                crossedHiddenSet.Add(id);
    }

    /// <summary>走到过的故事进度。约会章按第十三章之后算，旅行篇按最远章。</summary>
    public static int ReachedRank()
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return ChapterJump.StoryRank(0);
        if (gm.Cleared || gm.CurrentChapter >= 99 || gm.FurthestChapter >= 99)
            return ChapterJump.StoryRank(21);
        int chapter = gm.FurthestChapter;
        if (gm.CurrentChapter == ChapterJump.DateChapter)
            chapter = ChapterJump.DateChapter;
        if (gm.FurthestChapter == 17 && gm.StoryChapter >= 19)
            chapter = gm.StoryChapter;
        return ChapterJump.StoryRank(chapter);
    }

    public static bool IsUnlocked(MemoEntry memo)
    {
        if (memo == null)
            return false;
        return ReachedRank() >= ChapterJump.StoryRank(memo.Chapter);
    }

    public static List<MemoEntry> UnlockedMemos()
    {
        var list = new List<MemoEntry>();
        foreach (var memo in Data.Memos)
            if (IsUnlocked(memo))
                list.Add(memo);
        list.Sort((a, b) => ChapterJump.StoryRank(b.Chapter).CompareTo(ChapterJump.StoryRank(a.Chapter)));
        return list;
    }

    public static MemoEntry Find(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;
        foreach (var memo in Data.Memos)
            if (memo.Id == id)
                return memo;
        return null;
    }

    public static bool IsRead(string id) => !string.IsNullOrEmpty(id) && readIdSet.Contains(id);

    public static void MarkRead(string id)
    {
        if (string.IsNullOrEmpty(id) || !readIdSet.Add(id))
            return;
        GameManager.Instance?.SaveGame();
    }

    public static int UnreadCount()
    {
        int n = 0;
        foreach (var memo in UnlockedMemos())
            if (!IsRead(memo.Id))
                n++;
        return n;
    }

    /// <summary>玩家补写的选项下标。-1 = 空着。</summary>
    public static int FootnoteIndex(string id)
    {
        if (string.IsNullOrEmpty(id) || !footnoteMap.TryGetValue(id, out int idx))
            return -1;
        return idx;
    }

    public static string FootnoteText(MemoEntry memo)
    {
        if (memo?.PlayerAppendChoices == null)
            return "";
        int idx = FootnoteIndex(memo.Id);
        if (idx < 0 || idx >= memo.PlayerAppendChoices.Count)
            return "";
        return memo.PlayerAppendChoices[idx] ?? "";
    }

    public static void SetFootnote(string id, int index)
    {
        if (string.IsNullOrEmpty(id))
            return;
        if (index < 0)
            footnoteMap.Remove(id);
        else
            footnoteMap[id] = index;
        GameManager.Instance?.SaveGame();
    }

    public static bool CrossedHidden(string id) =>
        !string.IsNullOrEmpty(id) && crossedHiddenSet.Contains(id);

    public static void SetCrossedHidden(string id, bool hidden)
    {
        if (string.IsNullOrEmpty(id))
            return;
        if (hidden)
            crossedHiddenSet.Add(id);
        else
            crossedHiddenSet.Remove(id);
        GameManager.Instance?.SaveGame();
    }

    public static void ToggleCrossedHidden(string id) =>
        SetCrossedHidden(id, !CrossedHidden(id));
}

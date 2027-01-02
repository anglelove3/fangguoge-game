using Godot;
using System.Collections.Generic;

/// <summary>
/// 叙事账本：她那边 / 未发送草稿 / 回复时机 / 书桌拼贴。
/// 全部挂在主存档可选字段上；老档缺字段按空账。不改好感与勇气。
/// </summary>
public static class NarrativeLedger
{
    public class PerspectiveMoment
    {
        public string Id { get; set; } = "";
        public int Chapter { get; set; }
        public string Title { get; set; } = "";
        public string TriggerChoiceOrChapter { get; set; } = "";
        public int EnergyCost { get; set; } = 1;
        public List<string> HerLines { get; set; } = new();
        public string AfterNote { get; set; } = "";
    }

    public class PerspectiveFile
    {
        public string Title { get; set; } = "她那边";
        public int EnergyCost { get; set; } = 1;
        public string UnlockHint { get; set; } = "";
        public string LockedHint { get; set; } = "";
        public string RereadHint { get; set; } = "";
        public List<PerspectiveMoment> Moments { get; set; } = new();
    }

    public class DraftEcho
    {
        public int AfterChapter { get; set; }
        public string Kind { get; set; } = "";
        public string Text { get; set; } = "";
        public string PostId { get; set; } = "";
        public string CommentAuthor { get; set; } = "";
        public string Comment { get; set; } = "";
    }

    public class DraftDef
    {
        public string Id { get; set; } = "";
        public int Chapter { get; set; }
        public string TriggerChoice { get; set; } = "";
        public int TriggerValue { get; set; } = -1;
        public string Date { get; set; } = "";
        public string Title { get; set; } = "";
        public string Text { get; set; } = "";
        public bool FromRainLetter { get; set; }
        public List<DraftEcho> Echoes { get; set; } = new();
    }

    public class DraftsFile
    {
        public string Title { get; set; } = "未发送草稿箱";
        public string EmptyHint { get; set; } = "";
        public string ComposeHint { get; set; } = "";
        public string SaveLabel { get; set; } = "留在草稿箱";
        public List<string> Presets { get; set; } = new();
        public List<DraftDef> Entries { get; set; } = new();
    }

    public class DraftSave
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Text { get; set; } = "";
        public string Date { get; set; } = "";
        public string Source { get; set; } = "";
    }

    public class TimingPill
    {
        public string Id { get; set; } = "";
        public string Label { get; set; } = "";
    }

    public class TimingFallback
    {
        public string LaterDivider { get; set; } = "过了一会儿";
        public string ReadDivider { get; set; } = "已读";
        public string LaterReply { get; set; } = "";
        public string ReadReply { get; set; } = "";
    }

    public class TimingReply
    {
        public string Text { get; set; } = "";
        public string Now { get; set; } = "";
        public string Later { get; set; } = "";
        public string Read { get; set; } = "";
    }

    public class TimingChat
    {
        public string ContactId { get; set; } = "";
        public List<TimingReply> Replies { get; set; } = new();
    }

    public class TimingFile
    {
        public string DefaultTiming { get; set; } = "now";
        public List<TimingPill> Pills { get; set; } = new();
        public TimingFallback Fallback { get; set; } = new();
        public Dictionary<string, TimingChat> Chats { get; set; } = new();
    }

    public class CollagePair
    {
        public string Id { get; set; } = "";
        public string A { get; set; } = "";
        public string B { get; set; } = "";
        public string Title { get; set; } = "";
        public string Vignette { get; set; } = "";
    }

    public class CollageFile
    {
        public string Title { get; set; } = "拼贴回忆";
        public string Counter { get; set; } = "拼贴回忆 {0}/{1}";
        public string Hint { get; set; } = "";
        public string NeedTwo { get; set; } = "";
        public string Fallback { get; set; } = "";
        public List<CollagePair> Pairs { get; set; } = new();
    }

    public class NarrativeSave
    {
        public List<string> HerPerspectiveUnlocked { get; set; }
        public List<DraftSave> UnsentDrafts { get; set; }
        public Dictionary<string, string> ReplyTimings { get; set; }
        public List<string> DeskCollages { get; set; }
    }

    private static PerspectiveFile perspective;
    private static DraftsFile drafts;
    private static TimingFile timing;
    private static CollageFile collages;

    private static readonly HashSet<string> perspectiveUnlocked = new();
    private static readonly List<DraftSave> unsentDrafts = new();
    private static readonly Dictionary<string, string> replyTimings = new();
    private static readonly HashSet<string> deskCollages = new();

    public static PerspectiveFile Perspective =>
        perspective ??= DataStore.LoadJson<PerspectiveFile>("res://data/perspective/her_perspective.json") ?? new PerspectiveFile();

    public static DraftsFile Drafts =>
        drafts ??= DataStore.LoadJson<DraftsFile>("res://data/notes/unsent_drafts.json") ?? new DraftsFile();

    public static TimingFile Timing =>
        timing ??= DataStore.LoadJson<TimingFile>("res://data/chat/reply_timing.json") ?? new TimingFile();

    public static CollageFile Collages =>
        collages ??= DataStore.LoadJson<CollageFile>("res://data/economy/desk_collages.json") ?? new CollageFile();

    public static void Reload()
    {
        perspective = null;
        drafts = null;
        timing = null;
        collages = null;
    }

    public static void Reset()
    {
        perspectiveUnlocked.Clear();
        unsentDrafts.Clear();
        replyTimings.Clear();
        deskCollages.Clear();
    }

    public static NarrativeSave Export() => new()
    {
        HerPerspectiveUnlocked = new List<string>(perspectiveUnlocked),
        UnsentDrafts = new List<DraftSave>(unsentDrafts),
        ReplyTimings = new Dictionary<string, string>(replyTimings),
        DeskCollages = new List<string>(deskCollages),
    };

    public static void Import(NarrativeSave data)
    {
        Reset();
        if (data == null)
            return;
        foreach (var id in data.HerPerspectiveUnlocked ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                perspectiveUnlocked.Add(id);
        foreach (var d in data.UnsentDrafts ?? new List<DraftSave>())
        {
            if (d != null && !string.IsNullOrEmpty(d.Text))
                unsentDrafts.Add(d);
        }
        if (data.ReplyTimings != null)
        {
            foreach (var kv in data.ReplyTimings)
                if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                    replyTimings[kv.Key] = kv.Value;
        }
        foreach (var id in data.DeskCollages ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                deskCollages.Add(id);
        HarvestCuratedDrafts();
    }

    public static bool PerspectiveEligible(PerspectiveMoment m)
    {
        var gm = GameManager.Instance;
        if (gm == null || m == null)
            return false;
        if (!string.IsNullOrEmpty(m.TriggerChoiceOrChapter) && gm.HasChoice(m.TriggerChoiceOrChapter))
            return true;
        int story = gm.StoryChapter;
        return m.Chapter > 0 && story >= m.Chapter;
    }

    public static bool PerspectiveUnlocked(string id) =>
        !string.IsNullOrEmpty(id) && perspectiveUnlocked.Contains(id);

    public static int PerspectiveUnlockedCount => perspectiveUnlocked.Count;

    public static bool TryUnlockPerspective(string id, out string fail)
    {
        fail = "";
        var gm = GameManager.Instance;
        var moment = Perspective.Moments?.Find(x => x.Id == id);
        if (gm == null || moment == null)
        {
            fail = "现在还翻不开。";
            return false;
        }
        if (perspectiveUnlocked.Contains(id))
            return true;
        if (!PerspectiveEligible(moment))
        {
            fail = string.IsNullOrEmpty(Perspective.LockedHint) ? "还没走到那一处。" : Perspective.LockedHint;
            return false;
        }
        int cost = moment.EnergyCost > 0 ? moment.EnergyCost : Perspective.EnergyCost;
        if (!Cultivate.TrySpend(gm, cost, out fail))
            return false;
        perspectiveUnlocked.Add(id);
        gm.SaveGame();
        return true;
    }

    public static IReadOnlyList<DraftSave> SavedDrafts => unsentDrafts;

    public static bool HasDraft(string id)
    {
        if (string.IsNullOrEmpty(id))
            return false;
        foreach (var d in unsentDrafts)
            if (d.Id == id)
                return true;
        return false;
    }

    public static void HarvestCuratedDrafts()
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return;
        foreach (var def in Drafts.Entries ?? new List<DraftDef>())
        {
            if (def == null || string.IsNullOrEmpty(def.Id) || HasDraft(def.Id))
                continue;
            if (def.FromRainLetter)
            {
                if (SidePlay.HasLetter)
                    KeepDraft(def.Id, def.Title, SidePlay.LatestLetter?.Body ?? def.Text, def.Date, "rain_letter", save: false);
                continue;
            }
            if (!string.IsNullOrEmpty(def.TriggerChoice))
            {
                int picked = gm.GetChoice(def.TriggerChoice);
                if (picked < 0)
                    continue;
                if (def.TriggerValue >= 0 && picked != def.TriggerValue)
                    continue;
            }
            else if (def.Chapter > 0 && gm.StoryChapter < def.Chapter)
            {
                continue;
            }
            KeepDraft(def.Id, def.Title, def.Text, def.Date, "chapter", save: false);
        }
    }

    public static DraftSave KeepDraft(string id, string title, string text, string date, string source, bool save = true)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        string key = string.IsNullOrEmpty(id) ? $"custom_{unsentDrafts.Count + 1}" : id;
        foreach (var existing in unsentDrafts)
        {
            if (existing.Id == key)
            {
                existing.Text = text.Trim();
                existing.Title = string.IsNullOrEmpty(title) ? existing.Title : title;
                if (save)
                    GameManager.Instance?.SaveGame();
                return existing;
            }
        }
        var rec = new DraftSave
        {
            Id = key,
            Title = string.IsNullOrEmpty(title) ? "未发送" : title,
            Text = text.Trim(),
            Date = string.IsNullOrEmpty(date) ? Cultivate.TodayKey() : date,
            Source = source ?? "",
        };
        unsentDrafts.Add(rec);
        if (save)
            GameManager.Instance?.SaveGame();
        return rec;
    }

    public static void KeepRainLetter(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return;
        KeepDraft("draft_rain_keep", "雨夜里折好的信", body, "雨夜", "rain_letter");
    }

    public static List<string> EchoNotesFor(DraftSave draft)
    {
        var lines = new List<string>();
        var gm = GameManager.Instance;
        if (draft == null || gm == null)
            return lines;
        var def = Drafts.Entries?.Find(e => e.Id == draft.Id);
        if (def?.Echoes == null)
            return lines;
        int story = gm.StoryChapter;
        foreach (var echo in def.Echoes)
        {
            if (echo == null || echo.AfterChapter > story)
                continue;
            if (echo.Kind == "notes" && !string.IsNullOrEmpty(echo.Text))
                lines.Add(echo.Text);
            else if (echo.Kind == "moments" && !string.IsNullOrEmpty(echo.Comment))
                lines.Add($"后来朋友圈里有人接了一句：{echo.Comment}");
        }
        return lines;
    }

    public static void ApplyMomentEchoes(MomentsData data)
    {
        if (data?.Posts == null)
            return;
        HarvestCuratedDrafts();
        var gm = GameManager.Instance;
        int story = gm?.StoryChapter ?? 0;
        foreach (var draft in unsentDrafts)
        {
            var def = Drafts.Entries?.Find(e => e.Id == draft.Id);
            if (def?.Echoes == null)
                continue;
            foreach (var echo in def.Echoes)
            {
                if (echo == null || echo.Kind != "moments" || echo.AfterChapter > story)
                    continue;
                if (string.IsNullOrEmpty(echo.PostId) || string.IsNullOrEmpty(echo.Comment))
                    continue;
                var post = data.Posts.Find(p => p.Id == echo.PostId);
                if (post == null)
                    continue;
                post.Comments ??= new List<MomentComment>();
                bool already = false;
                foreach (var c in post.Comments)
                {
                    if (c != null && c.Text == echo.Comment)
                    {
                        already = true;
                        break;
                    }
                }
                if (!already)
                    post.Comments.Add(new MomentComment { Author = echo.CommentAuthor ?? "", Text = echo.Comment });
            }
        }
    }

    public static string GetTiming(string chatId) =>
        !string.IsNullOrEmpty(chatId) && replyTimings.TryGetValue(chatId, out var t) ? t : "";

    public static void RecordTiming(string chatId, string timingId)
    {
        if (string.IsNullOrEmpty(chatId) || string.IsNullOrEmpty(timingId))
            return;
        replyTimings[chatId] = timingId;
        GameManager.Instance?.SaveGame();
    }

    public static string ResolveFollowup(string chatFile, string replyText, string timingId, string originalReply)
    {
        string mode = string.IsNullOrEmpty(timingId) ? "now" : timingId;
        if (mode == "now" && string.IsNullOrEmpty(originalReply) == false)
        {
            var hitNow = FindTimingReply(chatFile, replyText);
            if (hitNow != null && !string.IsNullOrEmpty(hitNow.Now))
                return hitNow.Now;
            return originalReply ?? "";
        }
        var hit = FindTimingReply(chatFile, replyText);
        if (hit != null)
        {
            if (mode == "later" && !string.IsNullOrEmpty(hit.Later))
                return hit.Later;
            if (mode == "read" && !string.IsNullOrEmpty(hit.Read))
                return hit.Read;
            if (mode == "now" && !string.IsNullOrEmpty(hit.Now))
                return hit.Now;
        }
        var fb = Timing.Fallback ?? new TimingFallback();
        if (mode == "later")
            return string.IsNullOrEmpty(originalReply) ? fb.LaterReply : originalReply;
        if (mode == "read")
            return string.IsNullOrEmpty(fb.ReadReply) ? originalReply : fb.ReadReply;
        return originalReply ?? "";
    }

    public static string TimingDivider(string timingId)
    {
        var fb = Timing.Fallback ?? new TimingFallback();
        if (timingId == "later")
            return fb.LaterDivider;
        if (timingId == "read")
            return fb.ReadDivider;
        return "";
    }

    private static TimingReply FindTimingReply(string chatFile, string replyText)
    {
        if (string.IsNullOrEmpty(chatFile) || Timing.Chats == null)
            return null;
        if (!Timing.Chats.TryGetValue(chatFile, out var chat) || chat?.Replies == null)
            return null;
        foreach (var r in chat.Replies)
        {
            if (r != null && r.Text == replyText)
                return r;
        }
        return null;
    }

    public static bool TimingPostVisible(MomentPost post)
    {
        if (post == null)
            return false;
        if (string.IsNullOrEmpty(post.RequiresTimingChat))
            return true;
        string got = GetTiming(post.RequiresTimingChat);
        if (string.IsNullOrEmpty(got))
            return false;
        return string.IsNullOrEmpty(post.RequiresTiming) || got == post.RequiresTiming;
    }

    public static bool DraftPostVisible(MomentPost post)
    {
        if (post == null || string.IsNullOrEmpty(post.RequiresDraft))
            return true;
        HarvestCuratedDrafts();
        return HasDraft(post.RequiresDraft);
    }

    public static string PairKey(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
            return "";
        return string.CompareOrdinal(a, b) <= 0 ? a + "+" + b : b + "+" + a;
    }

    public static CollagePair FindPair(string a, string b)
    {
        foreach (var p in Collages.Pairs ?? new List<CollagePair>())
        {
            if (p == null)
                continue;
            if ((p.A == a && p.B == b) || (p.A == b && p.B == a))
                return p;
        }
        return null;
    }

    public static string DiscoverCollage(string a, string b)
    {
        var pair = FindPair(a, b);
        if (pair == null)
            return string.IsNullOrEmpty(Collages.Fallback)
                ? "这两样东西摆在一起，好像各自记着不同的那一天。"
                : Collages.Fallback;
        if (deskCollages.Add(pair.Id))
            GameManager.Instance?.SaveGame();
        return pair.Vignette;
    }

    public static int CollageDiscoveredCount => deskCollages.Count;
    public static int CollageTotal => Collages.Pairs?.Count ?? 0;
    public static bool CollageFound(string id) => !string.IsNullOrEmpty(id) && deskCollages.Contains(id);
}

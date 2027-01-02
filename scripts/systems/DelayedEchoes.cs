using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

/// <summary>
/// 延迟回声：礼物和自由日小事过几天再轻轻回来。
/// 挂在存档可选字段 emotionalEchoes 下；老档缺字段按空账。
/// </summary>
public static class DelayedEchoes
{
    public class GiftEchoDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("deed")] public string Deed { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("bio")] public string Bio { get; set; } = "";
        [JsonPropertyName("echo")] public string Echo { get; set; } = "";
        [JsonPropertyName("diary")] public string Diary { get; set; } = "";
    }

    public class DeedEchoDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("diary")] public string Diary { get; set; } = "";
    }

    public class DateEchoDef
    {
        [JsonPropertyName("need")] public string Need { get; set; } = "";
        [JsonPropertyName("locations")] public List<string> Locations { get; set; } = new();
        [JsonPropertyName("slots")] public List<string> Slots { get; set; } = new();
        [JsonPropertyName("line")] public string Line { get; set; } = "";
    }

    public class LivingCopy
    {
        [JsonPropertyName("spark")] public string Spark { get; set; } = "";
        [JsonPropertyName("trust")] public string Trust { get; set; } = "";
        [JsonPropertyName("chemistry")] public string Chemistry { get; set; } = "";
        [JsonPropertyName("bond")] public string Bond { get; set; } = "";
        [JsonPropertyName("mood")] public string Mood { get; set; } = "";
        [JsonPropertyName("moneyGain")] public string MoneyGain { get; set; } = "";
        [JsonPropertyName("moneySpend")] public string MoneySpend { get; set; } = "";
        [JsonPropertyName("moneySpendCold")] public string MoneySpendCold { get; set; } = "";
        [JsonPropertyName("energy")] public string Energy { get; set; } = "";
        [JsonPropertyName("singing")] public string Singing { get; set; } = "";
        [JsonPropertyName("replyFast")] public string ReplyFast { get; set; } = "";
        [JsonPropertyName("quiet")] public string Quiet { get; set; } = "";
    }

    public class WeChatStageDef
    {
        [JsonPropertyName("lv")] public int Lv { get; set; } = 1;
        [JsonPropertyName("address")] public string Address { get; set; } = "陆洵";
        [JsonPropertyName("typing")] public string Typing { get; set; } = "对方正在输入…";
        [JsonPropertyName("delayScale")] public float DelayScale { get; set; } = 1f;
        [JsonPropertyName("fallback")] public List<string> Fallback { get; set; } = new();
    }

    public class WeChatCopy
    {
        [JsonPropertyName("bioLabel")] public string BioLabel { get; set; } = "签名";
        [JsonPropertyName("stages")] public List<WeChatStageDef> Stages { get; set; } = new();
    }

    public class EchoFile
    {
        [JsonPropertyName("defaultBio")] public string DefaultBio { get; set; } = "把今天过完，再说明天。";
        [JsonPropertyName("gifts")] public List<GiftEchoDef> Gifts { get; set; } = new();
        [JsonPropertyName("deeds")] public List<DeedEchoDef> Deeds { get; set; } = new();
        [JsonPropertyName("dateEchoes")] public List<DateEchoDef> DateEchoes { get; set; } = new();
        [JsonPropertyName("living")] public LivingCopy Living { get; set; } = new();
        [JsonPropertyName("wechat")] public WeChatCopy Wechat { get; set; } = new();
    }

    public class WeChatNote
    {
        public string Id { get; set; } = "";
        public string Contact { get; set; } = "";
        public string SenderName { get; set; } = "";
        public string Text { get; set; } = "";
        public int Day { get; set; }
    }

    public class GiftRecord
    {
        public string ItemId { get; set; } = "";
        public string Deed { get; set; } = "";
        public int Day { get; set; }
    }

    public class EmotionalEchoSave
    {
        public List<GiftRecord> Gifts { get; set; }
        public List<string> Deeds { get; set; }
        public List<WeChatNote> Notes { get; set; }
        public List<string> ResolvedDilemmas { get; set; }
        public List<string> ShownDateEchoes { get; set; }
        public string LastLivingCue { get; set; } = "";
        public string LastFollowUp { get; set; } = "";
    }

    private static EchoFile cache;
    private static readonly List<GiftRecord> gifts = new();
    private static readonly HashSet<string> deeds = new();
    private static readonly List<WeChatNote> notes = new();
    private static readonly HashSet<string> resolvedDilemmas = new();
    private static readonly HashSet<string> shownDateEchoes = new();
    private static string lastLivingCue = "";
    private static string lastFollowUp = "";
    private static bool loaded;

    public static EchoFile Data =>
        cache ??= DataStore.LoadJson<EchoFile>("res://data/world/delayed_echoes.json") ?? new EchoFile();

    public static string LastLivingCue => lastLivingCue;
    public static string LastFollowUp => lastFollowUp;
    public static IReadOnlyList<WeChatNote> Notes => notes;

    public static void EnsureLoaded()
    {
        if (loaded)
            return;
        loaded = true;
    }

    public static void Reset()
    {
        gifts.Clear();
        deeds.Clear();
        notes.Clear();
        resolvedDilemmas.Clear();
        shownDateEchoes.Clear();
        lastLivingCue = "";
        lastFollowUp = "";
        loaded = true;
    }

    public static EmotionalEchoSave Export()
    {
        EnsureLoaded();
        return new EmotionalEchoSave
        {
            Gifts = new List<GiftRecord>(gifts),
            Deeds = new List<string>(deeds),
            Notes = new List<WeChatNote>(notes),
            ResolvedDilemmas = new List<string>(resolvedDilemmas),
            ShownDateEchoes = new List<string>(shownDateEchoes),
            LastLivingCue = lastLivingCue ?? "",
            LastFollowUp = lastFollowUp ?? "",
        };
    }

    public static void Import(EmotionalEchoSave data)
    {
        Reset();
        if (data == null)
            return;
        foreach (var gift in data.Gifts ?? new List<GiftRecord>())
        {
            if (gift == null || string.IsNullOrEmpty(gift.ItemId))
                continue;
            gifts.Add(gift);
            if (!string.IsNullOrEmpty(gift.Deed))
                deeds.Add(gift.Deed);
        }
        foreach (var id in data.Deeds ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                deeds.Add(id);
        foreach (var note in data.Notes ?? new List<WeChatNote>())
            if (note != null && !string.IsNullOrEmpty(note.Text))
                notes.Add(note);
        foreach (var id in data.ResolvedDilemmas ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                resolvedDilemmas.Add(id);
        foreach (var id in data.ShownDateEchoes ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                shownDateEchoes.Add(id);
        lastLivingCue = data.LastLivingCue ?? "";
        lastFollowUp = data.LastFollowUp ?? "";
        ReinjectNotes();
    }

    public static bool HasDeed(string id) => !string.IsNullOrEmpty(id) && deeds.Contains(id);

    public static void RecordDeed(string id)
    {
        EnsureLoaded();
        if (string.IsNullOrEmpty(id))
            return;
        deeds.Add(id);
    }

    public static void RecordGift(string itemId, int day)
    {
        EnsureLoaded();
        var def = Gift(itemId);
        if (def == null)
            return;
        foreach (var gift in gifts)
            if (gift.ItemId == itemId)
                return;
        gifts.Add(new GiftRecord { ItemId = itemId, Deed = def.Deed, Day = Math.Max(1, day) });
        if (!string.IsNullOrEmpty(def.Deed))
            deeds.Add(def.Deed);
        lastLivingCue = "她把东西收下了。有些记得，要过几天才看得出来。";
    }

    public static string CurrentBio()
    {
        EnsureLoaded();
        int today = CityFreeDayState.Day;
        GiftEchoDef latest = null;
        int latestDay = -1;
        foreach (var gift in gifts)
        {
            if (gift.Day >= today)
                continue;
            var def = Gift(gift.ItemId);
            if (def == null || string.IsNullOrEmpty(def.Bio))
                continue;
            if (gift.Day >= latestDay)
            {
                latest = def;
                latestDay = gift.Day;
            }
        }
        return latest?.Bio ?? Data.DefaultBio;
    }

    public static bool BioChanged()
    {
        return CurrentBio() != Data.DefaultBio;
    }

    public static string DateEchoLine(string locationId, string slot)
    {
        EnsureLoaded();
        int today = CityFreeDayState.Day;
        foreach (var echo in Data.DateEchoes)
        {
            if (echo == null || string.IsNullOrEmpty(echo.Need) || !HasDeed(echo.Need))
                continue;
            if (echo.Locations != null && echo.Locations.Count > 0 && !echo.Locations.Contains(locationId))
                continue;
            if (echo.Slots != null && echo.Slots.Count > 0 && !echo.Slots.Contains(slot))
                continue;
            bool giftReady = true;
            foreach (var gift in gifts)
            {
                if (gift.Deed == echo.Need && gift.Day >= today)
                    giftReady = false;
            }
            if (!giftReady && echo.Need.StartsWith("gift_"))
                continue;
            string key = $"{today}:{locationId}:{echo.Need}";
            shownDateEchoes.Add(key);
            return echo.Line;
        }
        return "";
    }

    public static List<string> RememberedLines()
    {
        EnsureLoaded();
        var lines = new List<string>();
        int today = Math.Max(CityFreeDayState.Day, 1);
        foreach (var gift in gifts)
        {
            var def = Gift(gift.ItemId);
            if (def == null)
                continue;
            if (gift.Day < today && !string.IsNullOrEmpty(def.Diary))
                lines.Add(def.Diary);
            else if (!string.IsNullOrEmpty(def.Echo))
                lines.Add("她收下了" + def.Name + "。回声还在路上。");
        }
        foreach (var deed in Data.Deeds)
        {
            if (deed != null && HasDeed(deed.Id) && !string.IsNullOrEmpty(deed.Diary))
                lines.Add(deed.Diary);
        }
        foreach (var note in notes)
        {
            if (note == null || string.IsNullOrEmpty(note.Text))
                continue;
            string who = string.IsNullOrEmpty(note.SenderName) ? "一条消息" : note.SenderName;
            lines.Add($"第 {note.Day} 天 · {who}：{note.Text}");
        }
        if (lines.Count == 0)
            lines.Add("她还没有悄悄记下新的小事。");
        return lines;
    }

    public static string LivingCue(CityFreeDayState.ActionResult result)
    {
        var copy = Data.Living ?? new LivingCopy();
        if (result == null)
            return copy.Quiet;
        var parts = new List<string>();
        if (result.Trust > 0)
            parts.Add(copy.Trust);
        else if (result.Chemistry > 0)
            parts.Add(copy.Chemistry);
        else if (result.Spark > 0)
            parts.Add(copy.Spark);
        else if (result.Bond > 0)
            parts.Add(copy.Bond);
        if (result.Mood > 0 && parts.Count < 2)
            parts.Add(copy.Mood);
        if (result.Money > 0)
            parts.Add(copy.MoneyGain);
        else if (result.Money < 0)
            parts.Add(result.Spark > 0 || result.Trust > 0 || result.Chemistry > 0 ? copy.MoneySpend : copy.MoneySpendCold);
        if (result.Energy > 0 && parts.Count < 2)
            parts.Add(copy.Energy);
        if (result.Singing > 0 && parts.Count < 2)
            parts.Add(copy.Singing);
        if (HasDeed("reconciled_honestly") && result.Trust > 0)
            parts.Add(copy.ReplyFast);
        if (parts.Count == 0)
        {
            if (result.Trust < 0 || result.Spark < 0 || result.Mood < 0)
                parts.Add("有些话没有说完。空气薄了一点。");
            else
                parts.Add(copy.Quiet);
        }
        lastLivingCue = string.Join("", parts);
        return lastLivingCue;
    }

    public static string LivingCueForGift(string giftText)
    {
        lastLivingCue = string.IsNullOrEmpty(giftText)
            ? "她把东西收下了。有些记得，要过几天才看得出来。"
            : giftText;
        return lastLivingCue;
    }

    public static WeChatStageDef StageTone()
    {
        int lv = Math.Clamp(CityFreeDayState.Stage, 1, 5);
        foreach (var stage in Data.Wechat?.Stages ?? new List<WeChatStageDef>())
            if (stage.Lv == lv)
                return stage;
        return new WeChatStageDef { Lv = lv };
    }

    public static string AddressName() => StageTone().Address ?? "陆洵";

    public static string TypingHint() => StageTone().Typing ?? "对方正在输入…";

    public static string WarmReply(string contactId, string original)
    {
        if (contactId != "jie")
            return original;
        var tone = StageTone();
        if (tone.Fallback == null || tone.Fallback.Count == 0)
            return original;
        if (CityFreeDayState.Stage <= 1)
            return original;
        int idx = Math.Abs((original ?? "").GetHashCode() + CityFreeDayState.Day + CityFreeDayState.Stage) % tone.Fallback.Count;
        string warm = tone.Fallback[idx];
        if (CityFreeDayState.Stage >= 5 && !warm.Contains(tone.Address) && !string.IsNullOrEmpty(tone.Address))
            return tone.Address + "，" + warm.TrimStart('阿', '洵', '，');
        return warm;
    }

    public static float ReplyDelayScale(string contactId)
    {
        if (contactId != "jie")
            return 1f;
        return Math.Clamp(StageTone().DelayScale, 0.4f, 1.2f);
    }

    public static void RememberNote(string id, string contact, string senderName, string text, int day)
    {
        EnsureLoaded();
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(text))
            return;
        foreach (var note in notes)
            if (note.Id == id)
                return;
        var stored = new WeChatNote
        {
            Id = id,
            Contact = string.IsNullOrEmpty(contact) ? "jie" : contact,
            SenderName = senderName ?? "",
            Text = text,
            Day = Math.Max(1, day),
        };
        notes.Add(stored);
        lastFollowUp = text;
        InjectNote(stored);
    }

    public static bool DilemmaResolved(string id) =>
        !string.IsNullOrEmpty(id) && resolvedDilemmas.Contains(id);

    public static void MarkDilemmaResolved(string id)
    {
        EnsureLoaded();
        if (!string.IsNullOrEmpty(id))
            resolvedDilemmas.Add(id);
    }

    public static void ReinjectNotes()
    {
        foreach (var note in notes)
            InjectNote(note);
    }

    public static GiftEchoDef Gift(string itemId)
    {
        foreach (var gift in Data.Gifts)
            if (gift.Id == itemId)
                return gift;
        return null;
    }

    public static string DebugBio() => CurrentBio();
    public static int DebugNoteCount() => notes.Count;
    public static int DebugGiftCount() => gifts.Count;
    public static bool DebugHasDeed(string id) => HasDeed(id);

    private static void InjectNote(WeChatNote note)
    {
        if (note == null || string.IsNullOrEmpty(note.Contact) || string.IsNullOrEmpty(note.Text))
            return;
        if (note.Contact is not ("jie" or "jingen" or "deskmate" or "sanjin" or "junjie"))
            return;
        ChatOverlay.StoreIncoming(note.Contact, new ChatMessageData
        {
            Sender = "other",
            Type = "text",
            Text = note.Text,
            SenderName = note.SenderName ?? "",
            LiveEventId = "echo:" + note.Id,
            IsEcho = true,
        });
    }

}

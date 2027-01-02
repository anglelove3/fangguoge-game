using Godot;
using System.Collections.Generic;
using System.Text.Json.Serialization;

/// <summary>
/// 酒吧驻唱 / 深夜写信的存档与 JSON。
/// 挂在主存档 minigames 下；老档缺字段按空账。不改主线好感与勇气。
/// </summary>
public static class SidePlay
{
    public class BarNote
    {
        [JsonPropertyName("t")] public float T { get; set; }
        [JsonPropertyName("lane")] public int Lane { get; set; }
        [JsonPropertyName("lyric")] public string Lyric { get; set; } = "";
    }

    public class BarChart
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("bpm")] public int Bpm { get; set; } = 72;
        [JsonPropertyName("bars")] public List<BarNote> Bars { get; set; } = new();
    }

    public class BarFile
    {
        [JsonPropertyName("title")] public string Title { get; set; } = "酒吧驻唱 · 跟拍";
        [JsonPropertyName("subtitle")] public string Subtitle { get; set; } = "";
        [JsonPropertyName("fromChapter")] public int FromChapter { get; set; } = 5;
        [JsonPropertyName("energy")] public int Energy { get; set; } = 1;
        [JsonPropertyName("basePay")] public int BasePay { get; set; } = 18;
        [JsonPropertyName("perfectBonus")] public int PerfectBonus { get; set; } = 10;
        [JsonPropertyName("goodBonus")] public int GoodBonus { get; set; } = 4;
        [JsonPropertyName("dailyOnce")] public bool DailyOnce { get; set; } = true;
        [JsonPropertyName("hitWindow")] public float HitWindow { get; set; } = 0.16f;
        [JsonPropertyName("perfectWindow")] public float PerfectWindow { get; set; } = 0.07f;
        [JsonPropertyName("approach")] public float Approach { get; set; } = 1.35f;
        [JsonPropertyName("keysHint")] public string KeysHint { get; set; } = "";
        [JsonPropertyName("unlockItem")] public string UnlockItem { get; set; } = "bar_setlist";
        [JsonPropertyName("unlockToast")] public string UnlockToast { get; set; } = "";
        [JsonPropertyName("resultPerfect")] public string ResultPerfect { get; set; } = "";
        [JsonPropertyName("resultGood")] public string ResultGood { get; set; } = "";
        [JsonPropertyName("resultSoft")] public string ResultSoft { get; set; } = "";
        [JsonPropertyName("alreadyPaid")] public string AlreadyPaid { get; set; } = "";
        [JsonPropertyName("charts")] public List<BarChart> Charts { get; set; } = new();
    }

    public class LetterOption
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("text")] public string Text { get; set; } = "";
    }

    public class LetterPrompt
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("ask")] public string Ask { get; set; } = "";
        [JsonPropertyName("options")] public List<LetterOption> Options { get; set; } = new();
    }

    public class LetterFile
    {
        [JsonPropertyName("title")] public string Title { get; set; } = "深夜听雨写信";
        [JsonPropertyName("subtitle")] public string Subtitle { get; set; } = "";
        [JsonPropertyName("fromChapter")] public int FromChapter { get; set; } = 4;
        [JsonPropertyName("unlockItem")] public string UnlockItem { get; set; } = "rain_letter";
        [JsonPropertyName("finishToast")] public string FinishToast { get; set; } = "";
        [JsonPropertyName("emptyHint")] public string EmptyHint { get; set; } = "";
        [JsonPropertyName("closeHint")] public string CloseHint { get; set; } = "";
        [JsonPropertyName("prompts")] public List<LetterPrompt> Prompts { get; set; } = new();
    }

    public class LetterRecord
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Body { get; set; } = "";
        public string Day { get; set; } = "";
    }

    public class SidePlaySave
    {
        public int BarBest { get; set; }
        public int BarClears { get; set; }
        public string BarDay { get; set; }
        public bool BarPaidToday { get; set; }
        public List<LetterRecord> Letters { get; set; }
    }

    private static BarFile bar;
    private static LetterFile letter;
    private static int barBest;
    private static int barClears;
    private static string barDay = "";
    private static bool barPaidToday;
    private static readonly List<LetterRecord> letters = new();

    public static BarFile Bar =>
        bar ??= DataStore.LoadJson<BarFile>("res://data/minigames/bar_sing.json") ?? new BarFile();

    public static LetterFile Letter =>
        letter ??= DataStore.LoadJson<LetterFile>("res://data/minigames/rain_letter.json") ?? new LetterFile();

    public static int BarBest => barBest;
    public static int BarClears => barClears;
    public static IReadOnlyList<LetterRecord> Letters => letters;
    public static bool HasLetter => letters.Count > 0;
    public static LetterRecord LatestLetter => letters.Count > 0 ? letters[letters.Count - 1] : null;

    public static bool BarOpen => EconomyData.StoryGateChapter() >= Bar.FromChapter;
    public static bool LetterOpen => EconomyData.StoryGateChapter() >= Letter.FromChapter;

    public static void Reset()
    {
        barBest = 0;
        barClears = 0;
        barDay = "";
        barPaidToday = false;
        letters.Clear();
    }

    public static SidePlaySave Export() => new()
    {
        BarBest = barBest,
        BarClears = barClears,
        BarDay = barDay ?? "",
        BarPaidToday = barPaidToday,
        Letters = new List<LetterRecord>(letters),
    };

    public static void Import(SidePlaySave data)
    {
        barBest = data?.BarBest ?? 0;
        barClears = data?.BarClears ?? 0;
        barDay = data?.BarDay ?? "";
        barPaidToday = data?.BarPaidToday ?? false;
        letters.Clear();
        foreach (var rec in data?.Letters ?? new List<LetterRecord>())
        {
            if (rec != null && !string.IsNullOrEmpty(rec.Body))
                letters.Add(rec);
        }
        EnsureBarDay();
    }

    public static bool BarPaidToday()
    {
        EnsureBarDay();
        return barPaidToday;
    }

    public static string SettleBar(GameManager gm, int hits, int total, int perfects)
    {
        if (gm == null)
            return "现在还不能上台。";
        EnsureBarDay();
        Economy.EnsureWallet(gm);
        int score = total <= 0 ? 0 : Mathf.RoundToInt(100f * hits / total);
        if (score > barBest)
            barBest = score;
        barClears++;

        bool firstKeepsake = !gm.HasItem(Bar.UnlockItem);
        if (firstKeepsake && !string.IsNullOrEmpty(Bar.UnlockItem))
            gm.AddItem(Bar.UnlockItem);

        string line = perfects >= Mathf.Max(1, total * 3 / 4)
            ? Bar.ResultPerfect
            : hits >= Mathf.Max(1, total / 2)
                ? Bar.ResultGood
                : Bar.ResultSoft;

        int pay = 0;
        if (!Bar.DailyOnce || !barPaidToday)
        {
            if (Cultivate.TrySpend(gm, Mathf.Max(0, Bar.Energy), out _))
            {
                pay = Bar.BasePay;
                if (perfects >= Mathf.Max(1, total * 3 / 4))
                    pay += Bar.PerfectBonus;
                else if (hits >= Mathf.Max(1, total / 2))
                    pay += Bar.GoodBonus;
                Economy.AddLivingAllowance(pay);
                barPaidToday = true;
            }
        }

        gm.SaveGame();
        string money = pay > 0 ? $"\n{Economy.CurrencyName} +{pay}" : $"\n{Bar.AlreadyPaid}";
        string keep = firstKeepsake ? $"\n{Bar.UnlockToast}" : "";
        return $"{line}{money}{keep}\n今晚跟拍 {hits}/{total} · 最好 {barBest}";
    }

    public static LetterRecord SaveLetter(GameManager gm, string body)
    {
        var rec = new LetterRecord
        {
            Id = $"letter_{letters.Count + 1}",
            Title = Letter.Title,
            Body = body ?? "",
            Day = Cultivate.TodayKey(),
        };
        letters.Add(rec);
        if (gm != null && !string.IsNullOrEmpty(Letter.UnlockItem) && !gm.HasItem(Letter.UnlockItem))
            gm.AddItem(Letter.UnlockItem);
        NarrativeLedger.KeepRainLetter(body);
        gm?.SaveGame();
        return rec;
    }

    private static void EnsureBarDay()
    {
        string today = Cultivate.TodayKey();
        if (barDay == today)
            return;
        barDay = today;
        barPaidToday = false;
    }
}

using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 章节季节天气日历（data/world/seasonal_weather.json）。
/// 手机天气卡、场景氛围层、存档里的氛围开关与已回复关心条都走这里。
/// 老存档没有 seasonalWeather 字段时：氛围默认开，关心条都还没回。
/// </summary>
public static class SeasonalWeatherData
{
    public class CareNote
    {
        public string Id { get; set; } = "";
        public string From { get; set; } = "";
        public string FromId { get; set; } = "";
        public string Text { get; set; } = "";
        public List<string> Replies { get; set; } = new();
    }

    public class ChapterWeather
    {
        public int Chapter { get; set; }
        public string Date { get; set; } = "";
        public string Season { get; set; } = "";
        public string Place { get; set; } = "";
        public string Weather { get; set; } = "";
        public int TempMin { get; set; }
        public int TempMax { get; set; }
        public string Note { get; set; } = "";
        public string Preset { get; set; } = "ClearDusk";
        public List<CareNote> Care { get; set; } = new();
    }

    public class UiCopy
    {
        public string AppName { get; set; } = "天气";
        public string CareTitle { get; set; } = "今日关心";
        public string ReplyHint { get; set; } = "回复一句";
        public string Replied { get; set; } = "已回复";
        public string Atmosphere { get; set; } = "场景天气氛围";
        public string AtmosphereOn { get; set; } = "开着";
        public string AtmosphereOff { get; set; } = "关上";
        public string EmptyCare { get; set; } = "今天没有新的天气提醒。";
        public string TempUnit { get; set; } = "℃";
    }

    public class WeatherFile
    {
        public UiCopy Ui { get; set; } = new();
        public Dictionary<string, ChapterWeather> Chapters { get; set; } = new();
    }

    /// <summary>写入存档的可选字段。缺字段的老档按默认值导入。</summary>
    public class SeasonalWeatherSave
    {
        public bool atmosphereOn { get; set; } = true;
        public List<string> repliedCareIds { get; set; } = new();
        public Dictionary<string, string> repliedCareTexts { get; set; } = new();
    }

    public static event Action AtmosphereChanged;

    private static WeatherFile data;
    private static bool atmosphereOn = true;
    private static readonly HashSet<string> repliedCareIds = new();
    private static readonly Dictionary<string, string> repliedCareTexts = new();

    private static WeatherFile Data =>
        data ??= DataStore.LoadJson<WeatherFile>("res://data/world/seasonal_weather.json") ?? new WeatherFile();

    public static UiCopy Ui => Data.Ui ?? new UiCopy();

    public static bool AtmosphereOn => atmosphereOn;

    public static string ChapterKey(int chapter)
    {
        if (chapter <= 0)
            return "prologue";
        if (chapter >= 99)
            return "ch17";
        return $"ch{chapter:00}";
    }

    public static ChapterWeather ForChapter(int chapter)
    {
        string key = ChapterKey(chapter);
        if (Data.Chapters != null && Data.Chapters.TryGetValue(key, out var entry) && entry != null)
            return entry;
        return Fallback(chapter);
    }

    public static ChapterWeather Current()
    {
        int chapter = GameManager.Instance?.CurrentChapter ?? 0;
        return ForChapter(chapter);
    }

    public static bool HasReplied(string careId) =>
        !string.IsNullOrEmpty(careId) && repliedCareIds.Contains(careId);

    public static string ReplyText(string careId)
    {
        if (string.IsNullOrEmpty(careId))
            return "";
        return repliedCareTexts.TryGetValue(careId, out var text) ? text : "";
    }

    public static void SetAtmosphereOn(bool on, bool persist = true)
    {
        if (atmosphereOn == on)
            return;
        atmosphereOn = on;
        AtmosphereChanged?.Invoke();
        if (persist)
            GameManager.Instance?.SaveGame();
    }

    public static void RecordReply(string careId, string reply, bool persist = true)
    {
        if (string.IsNullOrEmpty(careId) || string.IsNullOrEmpty(reply))
            return;
        repliedCareIds.Add(careId);
        repliedCareTexts[careId] = reply;
        if (persist)
            GameManager.Instance?.SaveGame();
    }

    public static SeasonalWeatherSave Export()
    {
        return new SeasonalWeatherSave
        {
            atmosphereOn = atmosphereOn,
            repliedCareIds = new List<string>(repliedCareIds),
            repliedCareTexts = new Dictionary<string, string>(repliedCareTexts),
        };
    }

    public static void Import(SeasonalWeatherSave save)
    {
        atmosphereOn = save?.atmosphereOn ?? true;
        repliedCareIds.Clear();
        repliedCareTexts.Clear();
        if (save?.repliedCareIds != null)
        {
            foreach (var id in save.repliedCareIds)
            {
                if (!string.IsNullOrEmpty(id))
                    repliedCareIds.Add(id);
            }
        }
        if (save?.repliedCareTexts != null)
        {
            foreach (var pair in save.repliedCareTexts)
            {
                if (!string.IsNullOrEmpty(pair.Key) && !string.IsNullOrEmpty(pair.Value))
                    repliedCareTexts[pair.Key] = pair.Value;
            }
        }
        AtmosphereChanged?.Invoke();
    }

    public static void Reset()
    {
        atmosphereOn = true;
        repliedCareIds.Clear();
        repliedCareTexts.Clear();
        AtmosphereChanged?.Invoke();
    }

    private static ChapterWeather Fallback(int chapter)
    {
        return new ChapterWeather
        {
            Chapter = chapter,
            Date = StoryClock.DateText(),
            Season = "",
            Place = "校园",
            Weather = "晴",
            TempMin = 16,
            TempMax = 22,
            Note = "风从窗边过去，今天也还在往前走。",
            Preset = "ClearDusk",
        };
    }
}

using System.Collections.Generic;
using System.Text.Json.Serialization;

/// <summary>
/// 自由活动日数据：地点、时段、偶遇与选项。全部来自 data/world/city_free_day.json。
/// </summary>
public static class CityFreeDayData
{
    public class StartStats
    {
        [JsonPropertyName("money")] public int Money { get; set; } = 86;
        [JsonPropertyName("energy")] public int Energy { get; set; } = 78;
        [JsonPropertyName("singing")] public int Singing { get; set; } = 18;
        [JsonPropertyName("mood")] public int Mood { get; set; } = 52;
        [JsonPropertyName("bond")] public int Bond { get; set; } = 8;
        [JsonPropertyName("spark")] public int Spark { get; set; } = 12;
        [JsonPropertyName("trust")] public int Trust { get; set; } = 14;
        [JsonPropertyName("chemistry")] public int Chemistry { get; set; } = 16;
        [JsonPropertyName("stage")] public int Stage { get; set; } = 1;
    }

    public class StageDef
    {
        [JsonPropertyName("lv")] public int Lv { get; set; } = 1;
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("needSpark")] public int NeedSpark { get; set; }
        [JsonPropertyName("needTrust")] public int NeedTrust { get; set; }
        [JsonPropertyName("needChemistry")] public int NeedChemistry { get; set; }
        [JsonPropertyName("milestone")] public string Milestone { get; set; } = "";
    }

    public class SlotDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("hint")] public string Hint { get; set; } = "";
    }

    public class ChoiceDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("text")] public string Text { get; set; } = "";
        [JsonPropertyName("hint")] public string Hint { get; set; } = "";
        [JsonPropertyName("money")] public int Money { get; set; }
        [JsonPropertyName("energy")] public int Energy { get; set; }
        [JsonPropertyName("singing")] public int Singing { get; set; }
        [JsonPropertyName("mood")] public int Mood { get; set; }
        [JsonPropertyName("bond")] public int Bond { get; set; }
        [JsonPropertyName("spark")] public int Spark { get; set; }
        [JsonPropertyName("trust")] public int Trust { get; set; }
        [JsonPropertyName("chemistry")] public int Chemistry { get; set; }
        [JsonPropertyName("calendarKind")] public string CalendarKind { get; set; } = "";
        [JsonPropertyName("calendarTitle")] public string CalendarTitle { get; set; } = "";
        [JsonPropertyName("moneyFromSinging")] public bool MoneyFromSinging { get; set; }
        [JsonPropertyName("requireNpc")] public bool RequireNpc { get; set; }
        [JsonPropertyName("requireNpcName")] public string RequireNpcName { get; set; } = "";
        [JsonPropertyName("memory")] public string Memory { get; set; } = "";
        [JsonPropertyName("result")] public string Result { get; set; } = "";
        [JsonPropertyName("resultMorning")] public string ResultMorning { get; set; } = "";
        [JsonPropertyName("resultEvening")] public string ResultEvening { get; set; } = "";
        [JsonPropertyName("resultAfternoon")] public string ResultAfternoon { get; set; } = "";
        [JsonPropertyName("moment")] public string Moment { get; set; } = "";
        [JsonPropertyName("deed")] public string Deed { get; set; } = "";
    }

    public class EventDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("kind")] public string Kind { get; set; } = "";
        [JsonPropertyName("milestoneId")] public string MilestoneId { get; set; } = "";
        [JsonPropertyName("milestoneLevel")] public int MilestoneLevel { get; set; }
        [JsonPropertyName("slots")] public List<string> Slots { get; set; } = new();
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
        [JsonPropertyName("choices")] public List<ChoiceDef> Choices { get; set; } = new();
        [JsonPropertyName("moment")] public string Moment { get; set; } = "";
    }

    public class DilemmaSide
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("text")] public string Text { get; set; } = "";
        [JsonPropertyName("hint")] public string Hint { get; set; } = "";
        [JsonPropertyName("result")] public string Result { get; set; } = "";
        [JsonPropertyName("followUp")] public string FollowUp { get; set; } = "";
        [JsonPropertyName("followContact")] public string FollowContact { get; set; } = "jie";
        [JsonPropertyName("followName")] public string FollowName { get; set; } = "江晚萤";
        [JsonPropertyName("moment")] public string Moment { get; set; } = "";
        [JsonPropertyName("deed")] public string Deed { get; set; } = "";
        [JsonPropertyName("money")] public int Money { get; set; }
        [JsonPropertyName("energy")] public int Energy { get; set; }
        [JsonPropertyName("mood")] public int Mood { get; set; }
        [JsonPropertyName("spark")] public int Spark { get; set; }
        [JsonPropertyName("trust")] public int Trust { get; set; }
        [JsonPropertyName("chemistry")] public int Chemistry { get; set; }
        [JsonPropertyName("memory")] public string Memory { get; set; } = "";
        [JsonPropertyName("calendarTitle")] public string CalendarTitle { get; set; } = "";
    }

    public class DilemmaDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("slot")] public string Slot { get; set; } = "";
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
        [JsonPropertyName("left")] public DilemmaSide Left { get; set; } = new();
        [JsonPropertyName("right")] public DilemmaSide Right { get; set; } = new();
    }

    public class LocationDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("shortName")] public string ShortName { get; set; } = "";
        [JsonPropertyName("pinX")] public float PinX { get; set; }
        [JsonPropertyName("pinY")] public float PinY { get; set; }
        [JsonPropertyName("slots")] public List<string> Slots { get; set; } = new();
        [JsonPropertyName("closedHint")] public string ClosedHint { get; set; } = "";
        [JsonPropertyName("scene")] public Dictionary<string, string> Scene { get; set; } = new();
        [JsonPropertyName("npcBySlot")] public Dictionary<string, List<string>> NpcBySlot { get; set; } = new();
        [JsonPropertyName("events")] public List<EventDef> Events { get; set; } = new();
    }

    public class WorldFile
    {
        [JsonPropertyName("title")] public string Title { get; set; } = "自由活动日";
        [JsonPropertyName("mapTitle")] public string MapTitle { get; set; } = "秀山校区 · 东区";
        [JsonPropertyName("start")] public StartStats Start { get; set; } = new();
        [JsonPropertyName("slots")] public List<SlotDef> Slots { get; set; } = new();
        [JsonPropertyName("stages")] public List<StageDef> Stages { get; set; } = new();
        [JsonPropertyName("locations")] public List<LocationDef> Locations { get; set; } = new();
        [JsonPropertyName("dilemmas")] public List<DilemmaDef> Dilemmas { get; set; } = new();
    }

    public static StageDef Stage(int lv)
    {
        foreach (var stage in World.Stages)
            if (stage.Lv == lv)
                return stage;
        return World.Stages.Count > 0 ? World.Stages[0] : new StageDef { Lv = 1, Name = "初牵手" };
    }

    private static WorldFile cache;

    public static WorldFile World =>
        cache ??= DataStore.LoadJson<WorldFile>("res://data/world/city_free_day.json") ?? new WorldFile();

    public static LocationDef Location(string id)
    {
        foreach (var loc in World.Locations)
            if (loc.Id == id)
                return loc;
        return null;
    }

    public static SlotDef Slot(string id)
    {
        foreach (var slot in World.Slots)
            if (slot.Id == id)
                return slot;
        return World.Slots.Count > 0 ? World.Slots[0] : new SlotDef { Id = "morning", Name = "上午" };
    }

    public static DilemmaDef PendingDilemma(string slot)
    {
        foreach (var dilemma in World.Dilemmas ?? new List<DilemmaDef>())
        {
            if (dilemma == null || dilemma.Slot != slot)
                continue;
            if (!DelayedEchoes.DilemmaResolved(dilemma.Id))
                return dilemma;
        }
        return null;
    }

    public static string SceneOf(LocationDef loc, string slot)
    {
        if (loc?.Scene != null && loc.Scene.TryGetValue(slot, out var text) && !string.IsNullOrEmpty(text))
            return text;
        return loc?.Name ?? "";
    }
}

using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 自由活动日进度：天数、时段、零花钱/精力/唱功/心境/陪伴，以及今日手账。
/// 独立挂在存档 cityFreeDay 下；老档缺字段按新开一局处理。不改主线好感与勇气。
/// </summary>
public static class CityFreeDayState
{
    public class SlotLog
    {
        public string Slot { get; set; } = "";
        public string SlotName { get; set; } = "";
        public string LocationId { get; set; } = "";
        public string LocationName { get; set; } = "";
        public string ChoiceText { get; set; } = "";
        public string Result { get; set; } = "";
        public int Money { get; set; }
        public int Energy { get; set; }
        public int Singing { get; set; }
        public int Mood { get; set; }
        public int Bond { get; set; }
    }

    public class DayRecord
    {
        public int Day { get; set; }
        public List<SlotLog> Slots { get; set; } = new();
        public int MoneyDelta { get; set; }
        public int EnergyDelta { get; set; }
        public int SingingDelta { get; set; }
        public int MoodDelta { get; set; }
        public int BondDelta { get; set; }
    }

    public class CityFreeDaySave
    {
        public int Day { get; set; } = 1;
        public string Slot { get; set; } = "morning";
        public int Money { get; set; }
        public int Energy { get; set; }
        public int Singing { get; set; }
        public int Mood { get; set; }
        public int Bond { get; set; }
        public bool Inited { get; set; }
        public bool AwaitingDiary { get; set; }
        public List<string> VisitedEvents { get; set; }
        public List<string> Memories { get; set; }
        public List<SlotLog> TodayLogs { get; set; }
        public List<DayRecord> History { get; set; }
        public int DayStartMoney { get; set; }
        public int DayStartEnergy { get; set; }
        public int DayStartSinging { get; set; }
        public int DayStartMood { get; set; }
        public int DayStartBond { get; set; }
    }

    public class ActionResult
    {
        public bool Ok;
        public string Message = "";
        public string ResultText = "";
        public int Money;
        public int Energy;
        public int Singing;
        public int Mood;
        public int Bond;
        public string Memory = "";
        public bool DayFinished;
    }

    private static int day = 1;
    private static string slot = "morning";
    private static int money;
    private static int energy;
    private static int singing;
    private static int mood;
    private static int bond;
    private static bool inited;
    private static bool awaitingDiary;
    private static readonly HashSet<string> visitedEvents = new();
    private static readonly List<string> memories = new();
    private static readonly List<SlotLog> todayLogs = new();
    private static readonly List<DayRecord> history = new();
    private static int dayStartMoney;
    private static int dayStartEnergy;
    private static int dayStartSinging;
    private static int dayStartMood;
    private static int dayStartBond;

    public static int Day => day;
    public static string Slot => slot;
    public static int Money => money;
    public static int Energy => energy;
    public static int Singing => singing;
    public static int Mood => mood;
    public static int Bond => bond;
    public static bool AwaitingDiary => awaitingDiary;
    public static IReadOnlyList<SlotLog> TodayLogs => todayLogs;
    public static IReadOnlyList<string> Memories => memories;
    public static IReadOnlyList<DayRecord> History => history;

    public static string SlotName => CityFreeDayData.Slot(slot).Name;

    public static void EnsureInited()
    {
        if (inited)
            return;
        var start = CityFreeDayData.World.Start ?? new CityFreeDayData.StartStats();
        day = 1;
        slot = "morning";
        money = start.Money;
        energy = start.Energy;
        singing = start.Singing;
        mood = start.Mood;
        bond = start.Bond;
        awaitingDiary = false;
        visitedEvents.Clear();
        memories.Clear();
        todayLogs.Clear();
        history.Clear();
        SnapshotDayStart();
        inited = true;
    }

    public static void Reset()
    {
        inited = false;
        EnsureInited();
    }

    public static CityFreeDaySave Export()
    {
        EnsureInited();
        return new CityFreeDaySave
        {
            Day = day,
            Slot = slot ?? "morning",
            Money = money,
            Energy = energy,
            Singing = singing,
            Mood = mood,
            Bond = bond,
            Inited = inited,
            AwaitingDiary = awaitingDiary,
            VisitedEvents = new List<string>(visitedEvents),
            Memories = new List<string>(memories),
            TodayLogs = new List<SlotLog>(todayLogs),
            History = new List<DayRecord>(history),
            DayStartMoney = dayStartMoney,
            DayStartEnergy = dayStartEnergy,
            DayStartSinging = dayStartSinging,
            DayStartMood = dayStartMood,
            DayStartBond = dayStartBond,
        };
    }

    public static void Import(CityFreeDaySave data)
    {
        if (data == null || !data.Inited)
        {
            inited = false;
            EnsureInited();
            return;
        }

        day = Math.Max(1, data.Day);
        slot = string.IsNullOrEmpty(data.Slot) ? "morning" : data.Slot;
        money = Math.Max(0, data.Money);
        energy = Mathf.Clamp(data.Energy, 0, 100);
        singing = Mathf.Clamp(data.Singing, 0, 100);
        mood = Mathf.Clamp(data.Mood, 0, 100);
        bond = Mathf.Clamp(data.Bond, 0, 100);
        awaitingDiary = data.AwaitingDiary;
        visitedEvents.Clear();
        foreach (var id in data.VisitedEvents ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                visitedEvents.Add(id);
        memories.Clear();
        foreach (var line in data.Memories ?? new List<string>())
            if (!string.IsNullOrEmpty(line))
                memories.Add(line);
        todayLogs.Clear();
        foreach (var log in data.TodayLogs ?? new List<SlotLog>())
            if (log != null)
                todayLogs.Add(log);
        history.Clear();
        foreach (var rec in data.History ?? new List<DayRecord>())
            if (rec != null)
                history.Add(rec);
        dayStartMoney = data.DayStartMoney;
        dayStartEnergy = data.DayStartEnergy;
        dayStartSinging = data.DayStartSinging;
        dayStartMood = data.DayStartMood;
        dayStartBond = data.DayStartBond;
        inited = true;
    }

    public static bool LocationOpen(CityFreeDayData.LocationDef loc)
    {
        if (loc?.Slots == null)
            return false;
        return loc.Slots.Contains(slot);
    }

    public static string NpcAt(CityFreeDayData.LocationDef loc)
    {
        if (loc?.NpcBySlot == null)
            return "";
        if (!loc.NpcBySlot.TryGetValue(slot, out var names) || names == null || names.Count == 0)
            return "";
        // 按天数轮换，保证同一天同一时段稳定，方便偶遇与验收。
        int idx = Math.Abs(day + StableHash(slot)) % names.Count;
        return names[idx] ?? "";
    }

    public static string NpcBadge(CityFreeDayData.LocationDef loc)
    {
        string npc = NpcAt(loc);
        if (string.IsNullOrEmpty(npc))
            return "";
        if (npc == "驻唱招人")
            return "驻唱招人";
        return npc + "在";
    }

    public static List<CityFreeDayData.EventDef> EventsAt(CityFreeDayData.LocationDef loc)
    {
        var list = new List<CityFreeDayData.EventDef>();
        if (loc?.Events == null)
            return list;
        foreach (var ev in loc.Events)
        {
            if (ev?.Slots == null || ev.Slots.Count == 0 || ev.Slots.Contains(slot))
                list.Add(ev);
        }
        return list;
    }

    public static CityFreeDayData.EventDef PickEvent(CityFreeDayData.LocationDef loc)
    {
        var events = EventsAt(loc);
        if (events.Count == 0)
            return null;
        // 同一地点同一天按时段轮换事件，避免每次都撞上同一张卡。
        int idx = Math.Abs(day * 3 + SlotIndex(slot) + StableHash(loc.Id)) % events.Count;
        return events[idx];
    }

    public static bool ChoiceAvailable(CityFreeDayData.ChoiceDef choice, CityFreeDayData.LocationDef loc, out string reason)
    {
        reason = "";
        if (choice == null)
        {
            reason = "这个选项现在走不通。";
            return false;
        }
        if (choice.Money < 0 && money < -choice.Money)
        {
            reason = "零花钱不够。";
            return false;
        }
        if (choice.Energy < 0 && energy < -choice.Energy)
        {
            reason = "精力不够，先歇一歇。";
            return false;
        }
        string npc = NpcAt(loc);
        if (choice.RequireNpc && string.IsNullOrEmpty(npc))
        {
            reason = "这会儿没有人可以一起。";
            return false;
        }
        if (!string.IsNullOrEmpty(choice.RequireNpcName) && npc != choice.RequireNpcName)
        {
            reason = $"这会儿不是{choice.RequireNpcName}在。";
            return false;
        }
        return true;
    }

    public static ActionResult ApplyChoice(CityFreeDayData.LocationDef loc, CityFreeDayData.EventDef ev, CityFreeDayData.ChoiceDef choice)
    {
        EnsureInited();
        var result = new ActionResult();
        if (awaitingDiary)
        {
            result.Message = "今天已经过完了，先看手账。";
            return result;
        }
        if (loc == null || ev == null || choice == null)
        {
            result.Message = "这一处现在走不过去。";
            return result;
        }
        if (!LocationOpen(loc))
        {
            result.Message = string.IsNullOrEmpty(loc.ClosedHint) ? "这里现在没开门。" : loc.ClosedHint;
            return result;
        }
        if (!ChoiceAvailable(choice, loc, out string reason))
        {
            result.Message = reason;
            return result;
        }

        int moneyDelta = choice.Money;
        if (choice.MoneyFromSinging)
            moneyDelta += singing / 4;
        int energyDelta = choice.Energy;
        int singingDelta = choice.Singing;
        int moodDelta = choice.Mood;
        int bondDelta = choice.Bond;

        money = Math.Max(0, money + moneyDelta);
        energy = Mathf.Clamp(energy + energyDelta, 0, 100);
        singing = Mathf.Clamp(singing + singingDelta, 0, 100);
        mood = Mathf.Clamp(mood + moodDelta, 0, 100);
        bond = Mathf.Clamp(bond + bondDelta, 0, 100);

        string text = ResolveResult(choice);
        if (!string.IsNullOrEmpty(choice.Memory) && !memories.Contains(choice.Memory))
            memories.Add(choice.Memory);
        if (!string.IsNullOrEmpty(ev.Id))
            visitedEvents.Add($"{day}:{slot}:{ev.Id}:{choice.Id}");

        todayLogs.Add(new SlotLog
        {
            Slot = slot,
            SlotName = SlotName,
            LocationId = loc.Id,
            LocationName = loc.Name,
            ChoiceText = choice.Text,
            Result = text,
            Money = moneyDelta,
            Energy = energyDelta,
            Singing = singingDelta,
            Mood = moodDelta,
            Bond = bondDelta,
        });

        result.Ok = true;
        result.ResultText = text;
        result.Money = moneyDelta;
        result.Energy = energyDelta;
        result.Singing = singingDelta;
        result.Mood = moodDelta;
        result.Bond = bondDelta;
        result.Memory = choice.Memory ?? "";
        AdvanceSlot();
        result.DayFinished = awaitingDiary;
        Persist();
        return result;
    }

    public static void BeginNextDay()
    {
        EnsureInited();
        if (!awaitingDiary && todayLogs.Count > 0)
            CloseDayRecord();
        day += 1;
        slot = "morning";
        awaitingDiary = false;
        todayLogs.Clear();
        energy = Mathf.Clamp(energy + 18, 0, 100);
        mood = Mathf.Clamp(mood + 2, 0, 100);
        SnapshotDayStart();
        Persist();
    }

    public static DayRecord CurrentDaySummary()
    {
        return new DayRecord
        {
            Day = day,
            Slots = new List<SlotLog>(todayLogs),
            MoneyDelta = money - dayStartMoney,
            EnergyDelta = energy - dayStartEnergy,
            SingingDelta = singing - dayStartSinging,
            MoodDelta = mood - dayStartMood,
            BondDelta = bond - dayStartBond,
        };
    }

    /// <summary>验收用：直接跳到指定时段，不改数值。</summary>
    public static void DebugSetSlot(string slotId)
    {
        EnsureInited();
        slot = string.IsNullOrEmpty(slotId) ? "morning" : slotId;
        awaitingDiary = false;
    }

    /// <summary>验收用：走完剩余时段并打开手账。</summary>
    public static void DebugFinishDay()
    {
        EnsureInited();
        while (!awaitingDiary)
        {
            todayLogs.Add(new SlotLog
            {
                Slot = slot,
                SlotName = SlotName,
                LocationId = "",
                LocationName = "（这一段空着）",
                ChoiceText = "没有出门",
                Result = "这一段你留给了自己。",
            });
            AdvanceSlot();
        }
        Persist();
    }

    private static void AdvanceSlot()
    {
        if (slot == "morning")
            slot = "evening";
        else if (slot == "evening")
            slot = "night";
        else
        {
            CloseDayRecord();
            awaitingDiary = true;
        }
    }

    private static void CloseDayRecord()
    {
        history.Add(CurrentDaySummary());
    }

    private static void SnapshotDayStart()
    {
        dayStartMoney = money;
        dayStartEnergy = energy;
        dayStartSinging = singing;
        dayStartMood = mood;
        dayStartBond = bond;
    }

    private static string ResolveResult(CityFreeDayData.ChoiceDef choice)
    {
        if (slot == "morning" && !string.IsNullOrEmpty(choice.ResultMorning))
            return choice.ResultMorning;
        if (slot == "evening" && !string.IsNullOrEmpty(choice.ResultEvening))
            return choice.ResultEvening;
        return choice.Result ?? "";
    }

    private static int SlotIndex(string id) => id switch
    {
        "evening" => 1,
        "night" => 2,
        _ => 0,
    };

    private static int StableHash(string text)
    {
        unchecked
        {
            int hash = 23;
            foreach (char c in text ?? "")
                hash = hash * 31 + c;
            return hash;
        }
    }

    private static void Persist()
    {
        GameManager.Instance?.SaveGame();
    }
}

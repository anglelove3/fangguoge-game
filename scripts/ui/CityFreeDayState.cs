using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 自由活动日进度：四时段、生活数值、江晚萤三轴恋爱与纪念日历。
/// 独立挂在存档 cityFreeDay 下；老档缺字段按新开一局或从陪伴值回填。不改主线好感与勇气。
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
        public int Spark { get; set; }
        public int Trust { get; set; }
        public int Chemistry { get; set; }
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

    public class CalendarEntry
    {
        public int Day { get; set; }
        public string Slot { get; set; } = "";
        public string SlotName { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Title { get; set; } = "";
        public string Detail { get; set; } = "";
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
        public bool RomanceInited { get; set; }
        public int Spark { get; set; }
        public int Trust { get; set; }
        public int Chemistry { get; set; }
        public int Stage { get; set; }
        public List<string> Milestones { get; set; }
        public List<CalendarEntry> Calendar { get; set; }
        public bool FrictionSeen { get; set; }
        public bool LateBarUnreplied { get; set; }
        public Dictionary<string, int> Pocket { get; set; }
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
        public int Spark;
        public int Trust;
        public int Chemistry;
        public string Memory = "";
        public string MilestoneId = "";
        public bool DayFinished;
        public bool StageUp;
        public int Stage;
    }

    private static readonly string[] SlotOrder = { "morning", "afternoon", "evening", "night" };

    private static int day = 1;
    private static string slot = "morning";
    private static int money;
    private static int energy;
    private static int singing;
    private static int mood;
    private static int bond;
    private static int spark;
    private static int trust;
    private static int chemistry;
    private static int stage = 1;
    private static bool inited;
    private static bool romanceInited;
    private static bool awaitingDiary;
    private static bool frictionSeen;
    private static bool lateBarUnreplied;
    private static readonly HashSet<string> visitedEvents = new();
    private static readonly HashSet<string> milestones = new();
    private static readonly List<string> memories = new();
    private static readonly List<SlotLog> todayLogs = new();
    private static readonly List<DayRecord> history = new();
    private static readonly List<CalendarEntry> calendar = new();
    private static int dayStartMoney;
    private static int dayStartEnergy;
    private static int dayStartSinging;
    private static int dayStartMood;
    private static int dayStartBond;
    private static readonly Dictionary<string, int> pocket = new();
    private static FreeDayMiniResult pendingMini;

    public static int Day => day;
    public static string Slot => slot;
    public static int Money => money;
    public static int Energy => energy;
    public static int Singing => singing;
    public static int Mood => mood;
    public static int Bond => bond;
    public static int Spark => spark;
    public static int Trust => trust;
    public static int Chemistry => chemistry;
    public static int Stage => stage;
    public static bool AwaitingDiary => awaitingDiary;
    public static bool FrictionSeen => frictionSeen;
    public static IReadOnlyList<SlotLog> TodayLogs => todayLogs;
    public static IReadOnlyList<string> Memories => memories;
    public static IReadOnlyList<DayRecord> History => history;
    public static IReadOnlyList<CalendarEntry> Calendar => calendar;
    public static IReadOnlyCollection<string> Milestones => milestones;

    public static string SlotName => CityFreeDayData.Slot(slot).Name;
    public static string StageName => CityFreeDayData.Stage(stage).Name;
    public static string StageLabel => $"江晚萤 · Lv.{stage} {StageName}";

    public static void EnsureInited()
    {
        if (inited)
        {
            EnsureRomance();
            return;
        }
        var start = CityFreeDayData.World.Start ?? new CityFreeDayData.StartStats();
        day = 1;
        slot = "morning";
        money = start.Money;
        energy = start.Energy;
        singing = start.Singing;
        mood = start.Mood;
        bond = start.Bond;
        spark = start.Spark;
        trust = start.Trust;
        chemistry = start.Chemistry;
        stage = Math.Max(1, start.Stage);
        awaitingDiary = false;
        frictionSeen = false;
        lateBarUnreplied = false;
        visitedEvents.Clear();
        milestones.Clear();
        memories.Clear();
        todayLogs.Clear();
        history.Clear();
        calendar.Clear();
        pocket.Clear();
        pendingMini = null;
        SnapshotDayStart();
        inited = true;
        romanceInited = true;
        SyncStoryFlags();
    }

    public static void Reset()
    {
        inited = false;
        romanceInited = false;
        DelayedEchoes.Reset();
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
            RomanceInited = romanceInited,
            Spark = spark,
            Trust = trust,
            Chemistry = chemistry,
            Stage = stage,
            Milestones = new List<string>(milestones),
            Calendar = new List<CalendarEntry>(calendar),
            FrictionSeen = frictionSeen,
            LateBarUnreplied = lateBarUnreplied,
            Pocket = new Dictionary<string, int>(pocket),
        };
    }

    public static void Import(CityFreeDaySave data)
    {
        if (data == null || !data.Inited)
        {
            inited = false;
            romanceInited = false;
            EnsureInited();
            return;
        }

        day = Math.Max(1, data.Day);
        slot = NormalizeSlot(data.Slot);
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
        romanceInited = data.RomanceInited;
        spark = data.Spark;
        trust = data.Trust;
        chemistry = data.Chemistry;
        stage = data.Stage;
        milestones.Clear();
        foreach (var id in data.Milestones ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                milestones.Add(id);
        calendar.Clear();
        foreach (var entry in data.Calendar ?? new List<CalendarEntry>())
            if (entry != null)
                calendar.Add(entry);
        frictionSeen = data.FrictionSeen;
        lateBarUnreplied = data.LateBarUnreplied;
        pocket.Clear();
        if (data.Pocket != null)
        {
            foreach (var pair in data.Pocket)
            {
                if (!string.IsNullOrEmpty(pair.Key) && pair.Value > 0)
                    pocket[pair.Key] = pair.Value;
            }
        }
        inited = true;
        EnsureRomance();
        SyncStoryFlags();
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

    public static bool HasOpenMilestone(CityFreeDayData.LocationDef loc)
    {
        foreach (var ev in EventsAt(loc))
            if (ev.Kind == "milestone" && MilestoneReady(ev))
                return true;
        return false;
    }

    public static bool FrictionHot()
    {
        return spark > trust + 12 || money < 30 || lateBarUnreplied;
    }

    public static List<CityFreeDayData.EventDef> EventsAt(CityFreeDayData.LocationDef loc)
    {
        var list = new List<CityFreeDayData.EventDef>();
        if (loc?.Events == null)
            return list;
        foreach (var ev in loc.Events)
        {
            if (ev == null)
                continue;
            if (ev.Slots != null && ev.Slots.Count > 0 && !ev.Slots.Contains(slot))
                continue;
            if (ev.Kind == "milestone" && !MilestoneReady(ev))
                continue;
            if (ev.Kind == "friction" && !FrictionHot() && ev.Id != "dorm_ex_shadow")
                continue;
            list.Add(ev);
        }
        return list;
    }

    public static CityFreeDayData.EventDef PickEvent(CityFreeDayData.LocationDef loc)
    {
        var events = EventsAt(loc);
        if (events.Count == 0)
            return null;
        foreach (var ev in events)
            if (ev.Kind == "milestone")
                return ev;
        if (FrictionHot())
        {
            foreach (var ev in events)
                if (ev.Kind == "friction")
                    return ev;
        }
        string npc = NpcAt(loc);
        if (!string.IsNullOrEmpty(npc) && npc.Contains("江晚萤"))
        {
            foreach (var ev in events)
                if (ev.Kind == "date")
                    return ev;
        }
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
        int sparkDelta = choice.Spark;
        int trustDelta = choice.Trust;
        int chemistryDelta = choice.Chemistry;
        if (pendingMini != null)
        {
            moneyDelta += pendingMini.MoneyBonus;
            singingDelta += pendingMini.SingingBonus;
            moodDelta += pendingMini.MoodBonus;
            chemistryDelta += pendingMini.ChemistryBonus;
        }
        if (bondDelta == 0 && (sparkDelta != 0 || trustDelta != 0 || chemistryDelta != 0))
            bondDelta = Math.Sign(sparkDelta + trustDelta + chemistryDelta);

        money = Math.Max(0, money + moneyDelta);
        energy = Mathf.Clamp(energy + energyDelta, 0, 100);
        singing = Mathf.Clamp(singing + singingDelta, 0, 100);
        mood = Mathf.Clamp(mood + moodDelta, 0, 100);
        bond = Mathf.Clamp(bond + bondDelta, 0, 100);
        spark = Mathf.Clamp(spark + sparkDelta, 0, 100);
        trust = Mathf.Clamp(trust + trustDelta, 0, 100);
        chemistry = Mathf.Clamp(chemistry + chemistryDelta, 0, 100);

        string text = ResolveResult(choice);
        if (pendingMini != null && !string.IsNullOrEmpty(pendingMini.Grade))
            text = $"{text} 〔{pendingMini.Grade}〕{pendingMini.Note}";
        pendingMini = null;
        if (!string.IsNullOrEmpty(choice.Memory) && !memories.Contains(choice.Memory))
            memories.Add(choice.Memory);
        if (!string.IsNullOrEmpty(ev.Id))
            visitedEvents.Add($"{day}:{slot}:{ev.Id}:{choice.Id}");
        if (!string.IsNullOrEmpty(choice.Deed))
            DelayedEchoes.RecordDeed(choice.Deed);
        if (!string.IsNullOrEmpty(choice.Moment) && choice.Moment == "umbrella")
            DelayedEchoes.RecordDeed("umbrella_shared");
        if (!string.IsNullOrEmpty(choice.Moment) && choice.Moment == "rewrite")
            DelayedEchoes.RecordDeed("rewrote_honestly");
        if (!string.IsNullOrEmpty(choice.Moment) && choice.Moment == "reconcile")
            DelayedEchoes.RecordDeed("reconciled_honestly");

        if (ev.Kind == "friction")
            frictionSeen = true;
        if (ev.Id == "bar_sing" || ev.Id == "bar_late_reply")
            lateBarUnreplied = choice.Id == "bar_late_reply_later" || (ev.Id == "bar_sing" && slot == "night");
        if (choice.Id == "bar_late_reply_now")
            lateBarUnreplied = false;

        string milestoneId = "";
        if (ev.Kind == "milestone" && IsMilestoneClearChoice(ev, choice))
        {
            milestones.Add(ev.MilestoneId);
            milestoneId = ev.MilestoneId;
        }

        if (!string.IsNullOrEmpty(choice.CalendarKind) || ev.Kind == "date" || ev.Kind == "friction" || !string.IsNullOrEmpty(milestoneId))
        {
            calendar.Add(new CalendarEntry
            {
                Day = day,
                Slot = slot,
                SlotName = SlotName,
                Kind = string.IsNullOrEmpty(choice.CalendarKind) ? ev.Kind : choice.CalendarKind,
                Title = string.IsNullOrEmpty(choice.CalendarTitle) ? ev.Title : choice.CalendarTitle,
                Detail = text,
            });
        }

        int beforeStage = stage;
        TryAdvanceStage();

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
            Spark = sparkDelta,
            Trust = trustDelta,
            Chemistry = chemistryDelta,
        });

        result.Ok = true;
        result.ResultText = text;
        result.Money = moneyDelta;
        result.Energy = energyDelta;
        result.Singing = singingDelta;
        result.Mood = moodDelta;
        result.Bond = bondDelta;
        result.Spark = sparkDelta;
        result.Trust = trustDelta;
        result.Chemistry = chemistryDelta;
        result.Memory = choice.Memory ?? "";
        result.MilestoneId = milestoneId;
        result.Stage = stage;
        result.StageUp = stage > beforeStage;
        AdvanceSlot();
        result.DayFinished = awaitingDiary;
        RecordChoiceLedger(loc, choice, moneyDelta);
        Persist();
        return result;
    }

    public static void QueueMiniResult(FreeDayMiniResult mini) => pendingMini = mini;

    public static void ClearPendingMini() => pendingMini = null;

    public static int PocketCount(string id) =>
        !string.IsNullOrEmpty(id) && pocket.TryGetValue(id, out int n) ? n : 0;

    public static string PocketSummary()
    {
        EnsureInited();
        if (pocket.Count == 0)
            return "还是空的。";
        var parts = new List<string>();
        foreach (var pair in pocket)
        {
            var item = FreeDayShopData.Item(pair.Key);
            parts.Add($"{item?.Name ?? pair.Key}×{pair.Value}");
        }
        return string.Join("、", parts);
    }

    public static ActionResult BuyItem(string id)
    {
        EnsureInited();
        var result = new ActionResult();
        var item = FreeDayShopData.Item(id);
        if (item == null)
        {
            result.Message = "货架上没有这样东西。";
            return result;
        }
        if (money < item.Price)
        {
            result.Message = "零花钱不够。";
            return result;
        }
        money = Math.Max(0, money - item.Price);
        pocket[id] = PocketCount(id) + 1;
        LifeLedgerData.RecordLive(item.Merchant, item.Kind == "gift" ? "心意" : "其他", -item.Price,
            item.WryNote, spentOnHer: false, savedOnSelf: item.Kind == "self");
        result.Ok = true;
        result.Money = -item.Price;
        result.Message = $"买下了{item.Name}。";
        Persist();
        return result;
    }

    public static ActionResult UseItem(string id)
    {
        EnsureInited();
        var result = new ActionResult();
        var item = FreeDayShopData.Item(id);
        if (item == null || item.Kind != "self" || PocketCount(id) <= 0)
        {
            result.Message = "包里没有能自己用的这样东西。";
            return result;
        }
        pocket[id] = PocketCount(id) - 1;
        if (pocket[id] <= 0)
            pocket.Remove(id);
        singing = Mathf.Clamp(singing + item.Singing, 0, 100);
        energy = Mathf.Clamp(energy + item.Energy, 0, 100);
        result.Ok = true;
        result.Singing = item.Singing;
        result.Energy = item.Energy;
        result.Message = string.IsNullOrEmpty(item.UseText) ? $"你用了{item.Name}。" : item.UseText;
        Persist();
        return result;
    }

    public static ActionResult GiftItem(string id)
    {
        EnsureInited();
        var result = new ActionResult();
        var item = FreeDayShopData.Item(id);
        if (item == null || item.Kind != "gift" || PocketCount(id) <= 0)
        {
            result.Message = "包里没有能送给她的这样东西。";
            return result;
        }
        pocket[id] = PocketCount(id) - 1;
        if (pocket[id] <= 0)
            pocket.Remove(id);
        spark = Mathf.Clamp(spark + item.Spark, 0, 100);
        trust = Mathf.Clamp(trust + item.Trust, 0, 100);
        chemistry = Mathf.Clamp(chemistry + item.Chemistry, 0, 100);
        int bondDelta = Math.Sign(item.Spark + item.Trust + item.Chemistry);
        bond = Mathf.Clamp(bond + bondDelta, 0, 100);
        TryAdvanceStage();
        calendar.Add(new CalendarEntry
        {
            Day = day,
            Slot = slot,
            SlotName = SlotName,
            Kind = "gift",
            Title = "送给江晚萤 · " + item.Name,
            Detail = item.GiftText,
        });
        LifeLedgerData.RecordLive("送给江晚萤", "心意", 0, $"把{item.Name}交到她手里。钱已经在买的时候花过了。",
            spentOnHer: true, highlight: true);
        DelayedEchoes.RecordGift(id, day);
        result.Ok = true;
        result.Spark = item.Spark;
        result.Trust = item.Trust;
        result.Chemistry = item.Chemistry;
        result.Bond = bondDelta;
        result.Message = DelayedEchoes.LivingCueForGift(string.IsNullOrEmpty(item.GiftText) ? $"你把{item.Name}送给了江晚萤。" : item.GiftText);
        Persist();
        return result;
    }

    public static CityFreeDayData.DilemmaDef PendingDilemma()
    {
        EnsureInited();
        if (awaitingDiary)
            return null;
        return CityFreeDayData.PendingDilemma(slot);
    }

    public static ActionResult ApplyDilemma(CityFreeDayData.DilemmaDef dilemma, CityFreeDayData.DilemmaSide side, CityFreeDayData.DilemmaSide other)
    {
        EnsureInited();
        var result = new ActionResult();
        if (dilemma == null || side == null)
        {
            result.Message = "这一晚的两难已经过去了。";
            return result;
        }
        if (awaitingDiary)
        {
            result.Message = "今天已经过完了，先看手账。";
            return result;
        }

        int moneyDelta = side.Money;
        int energyDelta = side.Energy;
        int moodDelta = side.Mood;
        int sparkDelta = side.Spark;
        int trustDelta = side.Trust;
        int chemistryDelta = side.Chemistry;
        int bondDelta = Math.Sign(sparkDelta + trustDelta + chemistryDelta);

        money = Math.Max(0, money + moneyDelta);
        energy = Mathf.Clamp(energy + energyDelta, 0, 100);
        mood = Mathf.Clamp(mood + moodDelta, 0, 100);
        bond = Mathf.Clamp(bond + bondDelta, 0, 100);
        spark = Mathf.Clamp(spark + sparkDelta, 0, 100);
        trust = Mathf.Clamp(trust + trustDelta, 0, 100);
        chemistry = Mathf.Clamp(chemistry + chemistryDelta, 0, 100);

        if (!string.IsNullOrEmpty(side.Memory) && !memories.Contains(side.Memory))
            memories.Add(side.Memory);
        if (!string.IsNullOrEmpty(side.Deed))
            DelayedEchoes.RecordDeed(side.Deed);
        if (side.Moment == "umbrella")
            DelayedEchoes.RecordDeed("umbrella_shared");
        if (side.Moment == "rewrite")
            DelayedEchoes.RecordDeed("rewrote_honestly");
        DelayedEchoes.MarkDilemmaResolved(dilemma.Id);

        string follow = side.FollowUp ?? "";
        if (!string.IsNullOrEmpty(follow))
        {
            DelayedEchoes.RememberNote(
                dilemma.Id + ":" + (side.Id ?? "side"),
                side.FollowContact,
                side.FollowName,
                follow,
                day);
        }

        calendar.Add(new CalendarEntry
        {
            Day = day,
            Slot = slot,
            SlotName = SlotName,
            Kind = "dilemma",
            Title = string.IsNullOrEmpty(side.CalendarTitle) ? dilemma.Title : side.CalendarTitle,
            Detail = side.Result + (string.IsNullOrEmpty(follow) ? "" : "\n后来：" + follow),
        });

        todayLogs.Add(new SlotLog
        {
            Slot = slot,
            SlotName = SlotName,
            LocationId = "dilemma",
            LocationName = dilemma.Title,
            ChoiceText = side.Text,
            Result = side.Result,
            Money = moneyDelta,
            Energy = energyDelta,
            Mood = moodDelta,
            Bond = bondDelta,
            Spark = sparkDelta,
            Trust = trustDelta,
            Chemistry = chemistryDelta,
        });

        TryAdvanceStage();
        result.Ok = true;
        result.ResultText = side.Result;
        result.Money = moneyDelta;
        result.Energy = energyDelta;
        result.Mood = moodDelta;
        result.Bond = bondDelta;
        result.Spark = sparkDelta;
        result.Trust = trustDelta;
        result.Chemistry = chemistryDelta;
        result.Memory = side.Memory ?? "";
        result.Stage = stage;
        AdvanceSlot();
        result.DayFinished = awaitingDiary;
        Persist();
        return result;
    }

    public static string StorySummary()
    {
        EnsureInited();
        var lines = new List<string>
        {
            $"自由活动日过了 {Math.Max(0, history.Count)} 天 · 零花钱 ¥{money} · 唱功 {singing} · 心境 {mood}",
            StageLabel + " · " + NextStageHint(),
        };
        int shown = 0;
        for (int i = history.Count - 1; i >= 0 && shown < 3; i--)
        {
            var rec = history[i];
            if (rec?.Slots == null)
                continue;
            foreach (var log in rec.Slots)
            {
                if (log == null || string.IsNullOrEmpty(log.ChoiceText))
                    continue;
                lines.Add($"第 {rec.Day} 天 {log.SlotName} · {log.LocationName} · {log.ChoiceText}");
                shown++;
                if (shown >= 4)
                    break;
            }
        }
        foreach (var entry in calendar)
        {
            if (entry != null && entry.Kind == "gift")
                lines.Add($"纪念日历 · {entry.Title}");
        }
        lines.Add("被她悄悄记住的小事");
        foreach (var line in DelayedEchoes.RememberedLines())
            lines.Add(line);
        return string.Join("\n", lines);
    }

    public static bool HasLivedFreeDay => history.Count > 0 || todayLogs.Count > 0 || calendar.Count > 0;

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

    public static string NextStageHint()
    {
        if (stage >= 5)
            return milestones.Contains("ms_future") ? "约定未来已经写下。日子还可以继续过。" : "把毕业和以后的城市说清楚，就能把约定写下。";
        var next = CityFreeDayData.Stage(stage + 1);
        var current = CityFreeDayData.Stage(stage);
        string mile = milestones.Contains(current.Milestone) ? "这一阶的里程碑已经走过" : $"还差里程碑：{MilestoneTitle(current.Milestone)}";
        return $"下一阶 Lv.{next.Lv} {next.Name} · 心动 {spark}/{next.NeedSpark} · 信任 {trust}/{next.NeedTrust} · 默契 {chemistry}/{next.NeedChemistry} · {mile}";
    }

    public static void DebugSetSlot(string slotId)
    {
        EnsureInited();
        slot = NormalizeSlot(slotId);
        awaitingDiary = false;
    }

    public static void DebugSetRomance(int sparkValue, int trustValue, int chemistryValue, int stageValue)
    {
        EnsureInited();
        spark = Mathf.Clamp(sparkValue, 0, 100);
        trust = Mathf.Clamp(trustValue, 0, 100);
        chemistry = Mathf.Clamp(chemistryValue, 0, 100);
        stage = Mathf.Clamp(stageValue, 1, 5);
        romanceInited = true;
    }

    public static void DebugAddMilestone(string id)
    {
        EnsureInited();
        if (!string.IsNullOrEmpty(id))
            milestones.Add(id);
        TryAdvanceStage();
    }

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

    private static void EnsureRomance()
    {
        if (romanceInited && stage >= 1)
            return;
        var start = CityFreeDayData.World.Start ?? new CityFreeDayData.StartStats();
        spark = start.Spark > 0 ? start.Spark : Math.Max(8, bond);
        trust = start.Trust > 0 ? start.Trust : Math.Max(10, bond);
        chemistry = start.Chemistry > 0 ? start.Chemistry : Math.Max(10, bond);
        stage = 1;
        romanceInited = true;
    }

    private static bool MilestoneReady(CityFreeDayData.EventDef ev)
    {
        if (ev == null || string.IsNullOrEmpty(ev.MilestoneId) || milestones.Contains(ev.MilestoneId))
            return false;
        if (ev.MilestoneLevel != stage)
            return false;
        if (ev.MilestoneId == "ms_makeup" && !frictionSeen)
            return false;
        return true;
    }

    private static bool IsMilestoneClearChoice(CityFreeDayData.EventDef ev, CityFreeDayData.ChoiceDef choice)
    {
        if (choice == null)
            return false;
        if (choice.CalendarKind == "milestone")
            return true;
        return !string.IsNullOrEmpty(choice.Memory) && ev.Kind == "milestone";
    }

    private static void TryAdvanceStage()
    {
        while (stage < 5)
        {
            var current = CityFreeDayData.Stage(stage);
            var next = CityFreeDayData.Stage(stage + 1);
            if (!milestones.Contains(current.Milestone))
                break;
            if (spark < next.NeedSpark || trust < next.NeedTrust || chemistry < next.NeedChemistry)
                break;
            stage += 1;
        }
    }

    private static string MilestoneTitle(string id) => id switch
    {
        "ms_hand" => "第一次牵手",
        "ms_friends" => "带她见金艮与三金师兄",
        "ms_makeup" => "熬过第一次冷战和好",
        "ms_festival" => "一起过生日或跨年",
        "ms_future" => "谈论毕业与未来城市",
        _ => id,
    };

    private static void AdvanceSlot()
    {
        int idx = SlotIndex(slot);
        if (idx < SlotOrder.Length - 1)
            slot = SlotOrder[idx + 1];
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
        if (slot == "afternoon" && !string.IsNullOrEmpty(choice.ResultAfternoon))
            return choice.ResultAfternoon;
        if (slot == "evening" && !string.IsNullOrEmpty(choice.ResultEvening))
            return choice.ResultEvening;
        return choice.Result ?? "";
    }

    private static string NormalizeSlot(string id)
    {
        foreach (var item in SlotOrder)
            if (item == id)
                return item;
        return "morning";
    }

    private static int SlotIndex(string id)
    {
        for (int i = 0; i < SlotOrder.Length; i++)
            if (SlotOrder[i] == id)
                return i;
        return 0;
    }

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

    private static void RecordChoiceLedger(CityFreeDayData.LocationDef loc, CityFreeDayData.ChoiceDef choice, int moneyDelta)
    {
        if (moneyDelta == 0 || loc == null)
            return;
        string merchant = loc.Id switch
        {
            "bar" => "晚风驻唱酒吧",
            "chuanyu" => "川渝小馆",
            "bookstore" => "旧书与音像店",
            "riverside" => "江边骑行绿道",
            "campus" => "秀山校园",
            "xuanwuhu" => "玄武湖",
            "station" => "火车站售票窗",
            _ => loc.Name,
        };
        string category = loc.Id switch
        {
            "bar" => "驻唱",
            "chuanyu" => "餐饮",
            "riverside" or "station" or "xuanwuhu" => "交通",
            "bookstore" => "心意",
            _ => "其他",
        };
        bool spentOnHer = moneyDelta < 0 && (choice?.RequireNpcName == "江晚萤" || (choice?.CalendarKind == "date"));
        string note = moneyDelta > 0
            ? "今晚的小费还带着一点酒气。先记下，别跟生活费混在一起。"
            : spentOnHer
                ? "这笔是花在她身上的。账可以丑，心意不能省。"
                : "自由活动日的零碎开销。数字不大，日子却是这样过的。";
        LifeLedgerData.RecordLive(merchant, category, moneyDelta, note, spentOnHer, savedOnSelf: moneyDelta < 0 && !spentOnHer);
    }

    private static void SyncStoryFlags()
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return;
        gm.RememberChoice("freeday_money", money);
        gm.RememberChoice("freeday_singing", singing);
        gm.RememberChoice("freeday_mood", mood);
        gm.RememberChoice("freeday_stage", stage);
        gm.RememberChoice("freeday_spark", spark);
        gm.RememberChoice("freeday_trust", trust);
        gm.RememberChoice("freeday_chemistry", chemistry);
        if (HasLivedFreeDay)
            gm.RememberChoice("freeday_lived", 1);
    }

    private static void Persist()
    {
        SyncStoryFlags();
        GameManager.Instance?.SaveGame();
    }
}

using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

/// <summary>
/// 一期养成中枢：精力、现女五档、前女两本账、今日任务、活动与压力卡。
/// 状态挂在 GameManager；配置在 data/cultivate/cultivate.json。
/// </summary>
public static class Cultivate
{
    public class StageDef
    {
        [JsonPropertyName("id")] public int Id { get; set; }
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("needAffection")] public int NeedAffection { get; set; }
        [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
    }

    public class ExRules
    {
        [JsonPropertyName("shortName")] public string ShortName { get; set; } = "今晚还好";
        [JsonPropertyName("longName")] public string LongName { get; set; } = "以后怎样";
        [JsonPropertyName("shortStart")] public int ShortStart { get; set; } = 28;
        [JsonPropertyName("longStart")] public int LongStart { get; set; } = 38;
        [JsonPropertyName("longCap")] public int LongCap { get; set; } = 55;
        [JsonPropertyName("fakeFullShort")] public int FakeFullShort { get; set; } = 90;
        [JsonPropertyName("fakeFullLongMax")] public int FakeFullLongMax { get; set; } = 40;
        [JsonPropertyName("ruleLines")] public List<string> RuleLines { get; set; } = new();
    }

    public class BitterTask
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
        [JsonPropertyName("energy")] public int Energy { get; set; } = 1;
        [JsonPropertyName("reward")] public string Reward { get; set; } = "";
        [JsonPropertyName("rewardValue")] public int RewardValue { get; set; }
        [JsonPropertyName("exShort")] public int ExShort { get; set; }
        [JsonPropertyName("exLong")] public int ExLong { get; set; }
    }

    public class DailyDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("line")] public string Line { get; set; } = "";
        [JsonPropertyName("energy")] public int Energy { get; set; } = 1;
        [JsonPropertyName("action")] public string Action { get; set; } = "";
    }

    public class ActivityDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("energy")] public int Energy { get; set; } = 2;
        [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
        [JsonPropertyName("jieShort")] public int JieShort { get; set; }
        [JsonPropertyName("social")] public int Social { get; set; }
        [JsonPropertyName("growth")] public int Growth { get; set; }
        [JsonPropertyName("courage")] public int Courage { get; set; }
        [JsonPropertyName("pressureId")] public string PressureId { get; set; } = "";
    }

    public class PressureChoice
    {
        [JsonPropertyName("text")] public string Text { get; set; } = "";
        [JsonPropertyName("jie")] public int Jie { get; set; }
        [JsonPropertyName("social")] public int Social { get; set; }
        [JsonPropertyName("courage")] public int Courage { get; set; }
        [JsonPropertyName("energy")] public int Energy { get; set; }
        [JsonPropertyName("exShort")] public int ExShort { get; set; }
    }

    public class PressureCard
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("body")] public string Body { get; set; } = "";
        [JsonPropertyName("choices")] public List<PressureChoice> Choices { get; set; } = new();
    }

    public class SocialContact
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
    }

    public class HabitDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("energy")] public int Energy { get; set; } = 1;
        [JsonPropertyName("growth")] public int Growth { get; set; }
        [JsonPropertyName("courage")] public int Courage { get; set; }
        [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
    }

    public class SkillDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("max")] public int Max { get; set; } = 3;
        [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
        [JsonPropertyName("costGrowth")] public int CostGrowth { get; set; } = 8;
    }

    public class SoftGateDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("chapter")] public int Chapter { get; set; }
        [JsonPropertyName("needJieStage")] public int NeedJieStage { get; set; }
        [JsonPropertyName("needFakeFull")] public bool NeedFakeFull { get; set; }
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("pass")] public string Pass { get; set; } = "";
        [JsonPropertyName("fail")] public string Fail { get; set; } = "";
    }

    /// <summary>G7：养成经济对照（改表不改代码）。</summary>
    public class EconomyDef
    {
        [JsonPropertyName("dateEnergy")] public int DateEnergy { get; set; } = 2;
        [JsonPropertyName("nudgeEnergy")] public int NudgeEnergy { get; set; } = 1;
        [JsonPropertyName("skillUpgradeEnergy")] public int SkillUpgradeEnergy { get; set; } = 1;
        [JsonPropertyName("attentionPenaltyEnergy")] public int AttentionPenaltyEnergy { get; set; } = 1;
        [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
    }

    public class FileRoot
    {
        [JsonPropertyName("energyMax")] public int EnergyMax { get; set; } = 6;
        [JsonPropertyName("economy")] public EconomyDef Economy { get; set; } = new();
        [JsonPropertyName("jieStages")] public List<StageDef> JieStages { get; set; } = new();
        [JsonPropertyName("exRules")] public ExRules Ex { get; set; } = new();
        [JsonPropertyName("bitterTasks")] public List<BitterTask> BitterTasks { get; set; } = new();
        [JsonPropertyName("dailyPool")] public List<DailyDef> DailyPool { get; set; } = new();
        [JsonPropertyName("activities")] public List<ActivityDef> Activities { get; set; } = new();
        [JsonPropertyName("pressureCards")] public List<PressureCard> PressureCards { get; set; } = new();
        [JsonPropertyName("habits")] public List<HabitDef> Habits { get; set; } = new();
        [JsonPropertyName("skills")] public List<SkillDef> Skills { get; set; } = new();
        [JsonPropertyName("softGates")] public List<SoftGateDef> SoftGates { get; set; } = new();
        [JsonPropertyName("socialContacts")] public List<SocialContact> SocialContacts { get; set; } = new();
        [JsonPropertyName("meterLabels")] public Dictionary<string, List<string>> MeterLabels { get; set; } = new();
    }

    private static FileRoot cache;

    public static FileRoot Data
    {
        get
        {
            cache ??= DataStore.LoadJson<FileRoot>("res://data/cultivate/cultivate.json") ?? new FileRoot();
            return cache;
        }
    }

    public static void Reload() => cache = null;

    public static void EnsureDay(GameManager gm)
    {
        if (gm == null)
            return;
        string today = TodayKey();
        if (gm.CultivateEnergyDay == today && gm.Energy >= 0)
        {
            Economy.GrantDailyStipend(gm);
            return;
        }
        bool fresh = gm.CultivateEnergyDay != today;
        gm.SetEnergy(Data.EnergyMax, today);
        RollDailyTasks(gm, today);
        Economy.GrantDailyStipend(gm);
        // 推送骨架：新的一天首次回满时提示今日任务
        if (fresh && !gm.HasChoice($"cultivate_push_{today}"))
        {
            gm.RecordChoice($"cultivate_push_{today}", 1);
            DialogueManager.Instance?.ShowMetaToast(
                "今日养成",
                "精力已回满。手机「关系」或主菜单「关系养成」里有今日可做。");
        }
    }

    public static string TodayKey()
    {
        // 精力、今日任务、兼职日切跟故事时钟走，避免现实跨夜把主线结局刷歪。
        return StoryClock.StoryDayKey();
    }

    public static bool TrySpend(GameManager gm, int cost, out string fail)
    {
        fail = "";
        EnsureDay(gm);
        if (gm == null)
        {
            fail = "没有存档。";
            return false;
        }
        if (cost <= 0)
            return true;
        if (gm.Energy < cost)
        {
            fail = $"精力不够（还剩 {gm.Energy}/{Data.EnergyMax}）。主线对白仍可走，养成活动先歇歇。";
            return false;
        }
        gm.SetEnergy(gm.Energy - cost, gm.CultivateEnergyDay);
        return true;
    }

    public static StageDef JieStageOf(GameManager gm)
    {
        EnsureJieStage(gm);
        int id = gm?.JieCultivateStage ?? 0;
        return Data.JieStages?.Find(s => s.Id == id) ?? Data.JieStages?[0] ?? new StageDef { Name = "相识" };
    }

    public static void EnsureJieStage(GameManager gm)
    {
        if (gm == null || Data.JieStages == null || Data.JieStages.Count == 0)
            return;
        int best = 0;
        foreach (var s in Data.JieStages)
            if (gm.Affection >= s.NeedAffection && s.Id >= best)
                best = s.Id;
        if (best > gm.JieCultivateStage)
            gm.JieCultivateStage = best;
    }

    public static string MeterWord(string key, int value0to100)
    {
        if (!Data.MeterLabels.TryGetValue(key, out var labels) || labels == null || labels.Count == 0)
            return value0to100.ToString();
        int idx = Mathf.Clamp(value0to100 * labels.Count / 101, 0, labels.Count - 1);
        return labels[idx];
    }

    public static void InitExIfNeeded(GameManager gm)
    {
        if (gm == null)
            return;
        if (!gm.HasChoice("cultivate_ex_inited"))
        {
            gm.ExShort = Data.Ex?.ShortStart ?? 28;
            gm.ExLong = Data.Ex?.LongStart ?? 38;
            gm.RecordChoice("cultivate_ex_inited", 1);
        }
    }

    public static void AddEx(GameManager gm, int shortDelta, int longDelta)
    {
        InitExIfNeeded(gm);
        int cap = Data.Ex?.LongCap ?? 55;
        gm.ExShort = Mathf.Clamp(gm.ExShort + shortDelta, 0, 100);
        gm.ExLong = Mathf.Clamp(gm.ExLong + longDelta, 0, cap);
    }

    public static bool CanFakeFull(GameManager gm)
    {
        InitExIfNeeded(gm);
        var ex = Data.Ex;
        if (ex == null || gm == null)
            return false;
        // T3：故事走到分手段（第 4 章及以后）+ 短高长低
        bool storyGate = gm.FurthestChapter >= 4 || gm.Cleared;
        bool meters = gm.ExShort >= ex.FakeFullShort && gm.ExLong <= ex.FakeFullLongMax;
        return storyGate && meters;
    }

    public static bool FarewellReady(GameManager gm)
    {
        if (gm == null || Data.BitterTasks == null)
            return false;
        int done = 0;
        foreach (var t in Data.BitterTasks)
            if (gm.HasCultivateDone(t.Id))
                done++;
        return done >= Mathf.Max(1, Data.BitterTasks.Count * 4 / 5);
    }

    public static void RollDailyTasks(GameManager gm, string day)
    {
        if (gm == null || Data.DailyPool == null || Data.DailyPool.Count == 0)
            return;
        var rng = new Random(day.GetHashCode());
        var pool = new List<DailyDef>(Data.DailyPool);
        var picked = new List<string>();
        for (int i = 0; i < 3 && pool.Count > 0; i++)
        {
            int idx = rng.Next(pool.Count);
            picked.Add(pool[idx].Id);
            pool.RemoveAt(idx);
        }
        gm.SetDailyTasks(day, picked);
    }

    public static List<DailyDef> TodayTasks(GameManager gm)
    {
        EnsureDay(gm);
        var list = new List<DailyDef>();
        if (gm?.DailyTaskIds == null)
            return list;
        foreach (var id in gm.DailyTaskIds)
        {
            var def = Data.DailyPool?.Find(d => d.Id == id);
            if (def != null)
                list.Add(def);
        }
        return list;
    }

    /// <summary>抢注意力：同一天先顾 A 再顾冲突线，可能多耗精力或掉一点好感。</summary>
    public static string NoteFocus(GameManager gm, string line)
    {
        if (gm == null || string.IsNullOrEmpty(line))
            return "";
        EnsureDay(gm);
        string focusId = $"focus_{TodayKey()}_{line}";
        string jieF = $"focus_{TodayKey()}_jie";
        string exF = $"focus_{TodayKey()}_ex";
        bool hadJie = gm.HasCultivateDone(jieF);
        bool hadEx = gm.HasCultivateDone(exF);
        gm.MarkCultivateDone(focusId);

        int boundary = gm.GetCultivateSkill("boundary");
        int attn = Data.Economy?.AttentionPenaltyEnergy ?? 1;
        if (line == "ex" && hadJie)
        {
            if (boundary >= 2)
                return "边界技能让你少付一点分心代价。";
            if (!TrySpend(gm, attn, out _))
                AddEx(gm, -2, 0);
            return "今天已先顾现女友，再碰前女友线——分心有代价。";
        }
        if (line == "jie" && hadEx)
        {
            if (boundary >= 2)
                return "边界技能压住了分心。";
            if (!TrySpend(gm, attn, out _))
            {
                gm.SetSocialAff("jie", Math.Max(0, gm.GetSocialAff("jie") - 2));
            }
            return "今天已先碰前女友线，再顾现女友——她可能感到被分心。";
        }
        return "";
    }

    public static string CompleteBitter(GameManager gm, string taskId)
    {
        var task = Data.BitterTasks?.Find(t => t.Id == taskId);
        if (task == null)
            return "没有这个任务。";
        if (gm.HasCultivateDone(taskId))
            return "这件已经做过了。";
        string focusMsg = NoteFocus(gm, "ex");
        if (!TrySpend(gm, task.Energy, out string fail))
            return fail;
        AddEx(gm, task.ExShort, task.ExLong);
        if (task.Reward == "courage")
            gm.AddGrowth(Math.Max(1, task.RewardValue)); // 养成勇气改记成长，不进主线结局轴
        else if (task.Reward == "growth")
            gm.AddGrowth(task.RewardValue);
        gm.MarkCultivateDone(taskId);
        gm.SaveGame();
        string msg = $"完成「{task.Title}」。{task.Blurb}";
        if (!string.IsNullOrEmpty(focusMsg))
            msg += " " + focusMsg;
        return msg;
    }

    public static string NudgeSocial(GameManager gm, string contactId)
    {
        NoteFocus(gm, "social");
        int nudgeCost = Data.Economy?.NudgeEnergy ?? 1;
        if (!TrySpend(gm, nudgeCost, out string fail))
            return fail;
        int v = gm.GetSocialAff(contactId) + 8;
        gm.SetSocialAff(contactId, Mathf.Clamp(v, 0, 100));
        gm.SaveGame();
        var name = Data.SocialContacts?.Find(c => c.Id == contactId)?.Name ?? contactId;
        return $"跟{name}刷了个存在感。";
    }

    public static string RunActivity(GameManager gm, string actId, out string pressureId)
    {
        pressureId = "";
        var act = Data.Activities?.Find(a => a.Id == actId);
        if (act == null)
            return "没有这个活动。";
        string line = act.JieShort > 0 ? "jie" : (act.Social > 0 ? "social" : "self");
        string focusMsg = NoteFocus(gm, line);
        if (!TrySpend(gm, act.Energy, out string fail))
            return fail;
        if (act.JieShort != 0)
        {
            // 约会/陪伴只推进养成阶段账，不改主线好感。
            EnsureJieStage(gm);
            if (act.JieShort > 0 && gm.JieCultivateStage < 4)
                gm.JieCultivateStage = Math.Min(4, gm.JieCultivateStage + (act.JieShort >= 3 ? 1 : 0));
        }
        if (act.Courage != 0)
            gm.AddGrowth(Math.Max(0, act.Courage));
        if (act.Growth != 0)
            gm.AddGrowth(act.Growth);
        if (act.Social != 0 && Data.SocialContacts is { Count: > 0 })
        {
            var c = Data.SocialContacts[0];
            gm.SetSocialAff(c.Id, Mathf.Clamp(gm.GetSocialAff(c.Id) + act.Social, 0, 100));
        }
        EnsureJieStage(gm);
        pressureId = act.PressureId ?? "";
        gm.SaveGame();
        string msg = $"完成活动「{act.Name}」。{act.Blurb}";
        if (!string.IsNullOrEmpty(focusMsg))
            msg += " " + focusMsg;
        return msg;
    }

    public static string DoHabit(GameManager gm, string habitId)
    {
        var h = Data.Habits?.Find(x => x.Id == habitId);
        if (h == null)
            return "没有这个习惯。";
        string dayKey = $"{habitId}_{TodayKey()}";
        if (gm.HasCultivateDone(dayKey))
            return "这项习惯今天做过了。";
        NoteFocus(gm, "self");
        if (!TrySpend(gm, h.Energy, out string fail))
            return fail;
        int bonus = gm.GetCultivateSkill("action") > 0 ? 1 : 0;
        if (h.Growth + bonus > 0)
            gm.AddGrowth(h.Growth + bonus);
        if (h.Courage != 0)
            gm.AddGrowth(Math.Max(0, h.Courage));
        gm.MarkCultivateDone(dayKey);
        gm.SaveGame();
        return $"习惯「{h.Name}」打卡。{h.Blurb}";
    }

    public static string UpgradeSkill(GameManager gm, string skillId)
    {
        var s = Data.Skills?.Find(x => x.Id == skillId);
        if (s == null)
            return "没有这个技能。";
        int cur = gm.GetCultivateSkill(skillId);
        if (cur >= s.Max)
            return "已满级。";
        // 升级耗精力；成长阶段越高越容易（门槛软）
        int needStage = cur; // 0→1 无门槛，1→2 需阶段≥1…
        if (NumericData.StageIndex(gm.Growth) < needStage)
            return $"再积一点成长阶段再升（当前《{gm.GrowthStageTitle}》）。";
        int skillCost = Data.Economy?.SkillUpgradeEnergy ?? 1;
        if (!TrySpend(gm, skillCost, out string fail))
            return fail;
        gm.SetCultivateSkill(skillId, cur + 1);
        gm.AddGrowth(1);
        gm.SaveGame();
        return $"《{s.Name}》升到 {cur + 1}/{s.Max}。{s.Blurb}";
    }

    public static string SoftGateToast(GameManager gm, int chapter)
    {
        if (gm == null || Data.SoftGates == null)
            return "";
        foreach (var g in Data.SoftGates)
        {
            if (g.Chapter != chapter)
                continue;
            bool ok = true;
            if (g.NeedJieStage > 0)
            {
                EnsureJieStage(gm);
                ok = gm.JieCultivateStage >= g.NeedJieStage;
            }
            if (g.NeedFakeFull)
                ok = CanFakeFull(gm);
            string key = $"softgate_{g.Id}";
            if (gm.HasChoice(key))
                continue;
            gm.RecordChoice(key, ok ? 1 : 0);
            return ok ? $"{g.Title}：{g.Pass}" : $"{g.Title}：{g.Fail}";
        }
        return "";
    }

    /// <summary>B2：软门结果进回顾——已触发过的门（过/未过）列出给「这一路」。</summary>
    public static List<(string Title, bool Passed, string Detail)> SoftGateHistory(GameManager gm)
    {
        var list = new List<(string, bool, string)>();
        if (gm == null || Data.SoftGates == null)
            return list;
        foreach (var g in Data.SoftGates)
        {
            string key = $"softgate_{g.Id}";
            if (!gm.HasChoice(key))
                continue;
            bool ok = gm.GetChoice(key) == 1;
            list.Add((g.Title, ok, ok ? g.Pass : g.Fail));
        }
        return list;
    }

    /// <summary>今日一屏摘要：精力 / 任务 / 饭局 / 习惯。</summary>
    public static string TodayDigest(GameManager gm)
    {
        if (gm == null)
            return "";
        EnsureDay(gm);
        int em = Data.EnergyMax;
        int ev = gm.Energy;
        var tasks = TodayTasks(gm);
        int taskDone = 0;
        foreach (var d in tasks)
            if (gm.HasCultivateDone($"daily_{TodayKey()}_{d.Id}"))
                taskDone++;
        int habitDone = 0, habitTotal = Data.Habits?.Count ?? 0;
        if (Data.Habits != null)
            foreach (var h in Data.Habits)
                if (gm.HasCultivateDone($"{h.Id}_{TodayKey()}"))
                    habitDone++;
        var today = Time.GetDateDictFromSystem();
        string day = $"{today["year"].AsInt32():D4}{today["month"].AsInt32():D2}{today["day"].AsInt32():D2}";
        string meal = gm.HasChoice($"daily_contract_{day}") ? "饭局双契约 ✓"
            : gm.HasChoice($"daily_done_{day}") ? "饭局已赴 · 旁契未成"
            : gm.HasChoice("ch18_cold") ? "饭局今天还没赴"
            : "饭局 · 走过约会章后解锁";
        return $"精力 {ev}/{em} · 今日任务 {taskDone}/{Math.Max(1, tasks.Count)} · 习惯 {habitDone}/{Math.Max(1, habitTotal)} · {meal}";
    }

    /// <summary>G7：数值对照页文案（面试口述 / 改表核对）。</summary>
    public static string EconomySheet()
    {
        var e = Data.Economy ?? new EconomyDef();
        var lines = new List<string>
        {
            e.Blurb,
            $"精力上限 {Data.EnergyMax} · 赴约/饭局 {e.DateEnergy} · 社交刷存在 {e.NudgeEnergy} · 技能升级 {e.SkillUpgradeEnergy}",
        };
        if (Data.Skills != null)
            foreach (var s in Data.Skills)
                lines.Add($"技能《{s.Name}》上限 {s.Max} · 表内 costGrowth={s.CostGrowth}（阶段门槛软）");
        if (Data.BitterTasks != null)
            foreach (var t in Data.BitterTasks)
                lines.Add($"苦任务「{t.Title}」精力 {t.Energy} → {t.Reward}+{t.RewardValue}");
        return string.Join("\n", lines);
    }

    public static string ApplyPressureChoice(GameManager gm, string cardId, int choiceIndex)
    {
        var card = Data.PressureCards?.Find(c => c.Id == cardId);
        if (card?.Choices == null || choiceIndex < 0 || choiceIndex >= card.Choices.Count)
            return "没有这个选项。";
        var ch = card.Choices[choiceIndex];
        if (ch.Energy < 0 && !TrySpend(gm, -ch.Energy, out string fail))
            return fail;
        if (ch.Jie != 0)
        {
            EnsureJieStage(gm);
                if (ch.Jie > 0 && gm.JieCultivateStage < 4)
                gm.JieCultivateStage = Math.Min(4, gm.JieCultivateStage + 1);
        }
        if (ch.Courage != 0)
            gm.AddGrowth(Math.Max(0, ch.Courage));
        if (ch.Social != 0 && Data.SocialContacts is { Count: > 0 })
        {
            var c = Data.SocialContacts[0];
            gm.SetSocialAff(c.Id, Mathf.Clamp(gm.GetSocialAff(c.Id) + ch.Social, 0, 100));
        }
        if (ch.ExShort != 0)
            AddEx(gm, ch.ExShort, 0);
        EnsureJieStage(gm);
        gm.SaveGame();
        return $"{card.Title} · 你选了「{ch.Text}」。";
    }
}

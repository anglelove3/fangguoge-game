using Godot;
using System;

/// <summary>
/// 冷场保卫战 · 菜单侧入口（自由挑战 / 今日饭局）
/// MainMenu 与「这一路」下一步共用，避免 Journey 只能弹 toast 死胡同。
/// </summary>
public static class ColdPlay
{
    private static string TodayKey()
    {
        var t = Time.GetDateDictFromSystem();
        return $"{t["year"].AsInt32():D4}{t["month"].AsInt32():D2}{t["day"].AsInt32():D2}";
    }

    private static ulong TodaySeed()
    {
        var t = Time.GetDateDictFromSystem();
        return (ulong)(t["year"].AsInt32() * 10000 + t["month"].AsInt32() * 100 + t["day"].AsInt32());
    }

    /// <summary>今日饭局：按日期种子开一桌，守满才记 daily_done</summary>
    public static void LaunchDaily(Control host)
    {
        if (host == null || !GodotObject.IsInstanceValid(host))
            return;
        DialogueManager.Instance?.SetUiSuppressed(true);
        DialogueManager.Instance?.SetCornerHudHidden(true);
        var cold = new ColdTable { DailyMode = true, DailySeed = TodaySeed() };
        cold.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(cold);
        cold.Finished += result =>
        {
            bool rematch = cold.WantRematch;
            if (GodotObject.IsInstanceValid(cold))
                cold.QueueFree();
            SettleDaily(result);
            DialogueManager.Instance?.SetCornerHudHidden(false);
            DialogueManager.Instance?.SetUiSuppressed(false);
            if (rematch && GodotObject.IsInstanceValid(host))
                LaunchDaily(host);
        };
    }

    /// <summary>自由挑战：无尽返场，最佳评级 / 卡册 / 成长补差额记账</summary>
    public static void LaunchFree(Control host)
    {
        if (host == null || !GodotObject.IsInstanceValid(host))
            return;
        DialogueManager.Instance?.SetUiSuppressed(true);
        DialogueManager.Instance?.SetCornerHudHidden(true);
        var cold = new ColdTable { Endless = true };
        cold.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(cold);
        cold.Finished += result =>
        {
            bool rematch = cold.WantRematch;
            if (GodotObject.IsInstanceValid(cold))
                cold.QueueFree();
            SettleFree(result);
            DialogueManager.Instance?.SetCornerHudHidden(false);
            DialogueManager.Instance?.SetUiSuppressed(false);
            if (rematch && GodotObject.IsInstanceValid(host))
                LaunchFree(host);
        };
    }

    /// <summary>时光机 / 练习：五波标准桌，不发剧情奖，可再练。</summary>
    public static void LaunchPractice(Control host, Action onClosed = null)
    {
        if (host == null || !GodotObject.IsInstanceValid(host))
            return;
        DialogueManager.Instance?.SetUiSuppressed(true);
        DialogueManager.Instance?.SetCornerHudHidden(true);
        var cold = new ColdTable { PracticeMode = true };
        cold.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(cold);
        cold.Finished += result =>
        {
            bool again = cold.WantPractice;
            if (GodotObject.IsInstanceValid(cold))
                cold.QueueFree();
            if (result.Waves > 0)
            {
                foreach (var cardId in result.CardsUsed)
                    GameManager.Instance?.RecordChoice($"ch18_card_{cardId}", 1);
                ColdTable.UnlockProgressFromResult(result, storyFirstClear: false);
                string gradeName = result.Grade switch { 0 => "S", 1 => "A", _ => "B" };
                DialogueManager.Instance?.ShowMetaToast("练习桌",
                    $"评级 {gradeName} · 守住 {result.Waves} 波。不推进约会。");
            }
            else
                DialogueManager.Instance?.ShowMetaToast("练习桌", "这桌先放这儿。");
            DialogueManager.Instance?.SetCornerHudHidden(false);
            DialogueManager.Instance?.SetUiSuppressed(false);
            if (again && GodotObject.IsInstanceValid(host))
                LaunchPractice(host, onClosed);
            else
                onClosed?.Invoke();
        };
    }

    private static void SettleDaily(ColdTable.Result result)
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return;
        if (result.Waves <= 0)
        {
            DialogueManager.Instance?.ShowMetaToast("今日饭局", "还没守住一波，这桌不记。");
            return;
        }
        foreach (var cardId in result.CardsUsed)
            gm.RecordChoice($"ch18_card_{cardId}", 1);
        ColdTable.UnlockProgressFromResult(result, storyFirstClear: false);

        string gradeName = result.Grade switch { 0 => "S", 1 => "A", _ => "B" };
        if (result.Waves >= 5)
        {
            if (result.Easy)
            {
                DialogueManager.Instance?.ShowMetaToast("今日饭局 · 轻松练习",
                    $"守住了 · 评级 {gradeName}。轻松局不计双契约，换标准再赴约。");
                return;
            }
            string key = $"daily_done_{TodayKey()}";
            int prev = gm.GetChoice(key);
            if (prev < 0 || result.Grade < prev)
                gm.RecordChoice(key, result.Grade);
            if (result.DailyGoalMet)
            {
                gm.RecordChoice($"daily_contract_{TodayKey()}", 1);
                DialogueManager.Instance?.ShowMetaToast("今日饭局 · 双契约完成",
                    $"守住了 · 评级 {gradeName}。旁契也轻轻接住了。");
            }
            else
            {
                DialogueManager.Instance?.ShowMetaToast("今日饭局 · 已赴约",
                    $"守住了 · 评级 {gradeName}。旁契还差一点：{result.DailyGoalProgress}。");
            }
        }
        else
        {
            DialogueManager.Instance?.ShowMetaToast("今日饭局",
                $"守到第 {result.Waves} 波。今天还能再坐一桌。");
        }
    }

    private static void SettleFree(ColdTable.Result result)
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return;
        if (result.Waves <= 0)
        {
            DialogueManager.Instance?.ShowMetaToast("自由挑战", "还没守住一波，这桌不记成绩。");
            return;
        }

        string bestKey = result.Easy ? "cold_free_best_easy" : "cold_free_best";
        int prevBest = gm.GetChoice(bestKey);
        if (prevBest < 0 || result.Grade < prevBest)
            gm.RecordChoice(bestKey, result.Grade);
        foreach (var cardId in result.CardsUsed)
            gm.RecordChoice($"ch18_card_{cardId}", 1);
        ColdTable.UnlockProgressFromResult(result, storyFirstClear: false);

        if (result.Waves > Math.Max(0, gm.GetChoice("cold_endless_best_wave")))
            gm.RecordChoice("cold_endless_best_wave", result.Waves);

        string efficiencyKey = result.Easy ? "cold_free_efficiency_best_easy" : "cold_free_efficiency_best";
        int previousEfficiency = gm.GetChoice(efficiencyKey);
        if (previousEfficiency < 0 || result.EfficiencyScore > previousEfficiency)
            gm.RecordChoice(efficiencyKey, result.EfficiencyScore);

        if (!result.Easy)
        {
            int want = NumericData.BattleAward(result.Grade);
            int already = Math.Max(0, gm.GetChoice("cold_free_growth_awarded"));
            if (want > already)
            {
                gm.AddGrowth(want - already);
                gm.RecordChoice("cold_free_growth_awarded", want);
            }
        }

        string gradeName = result.Grade switch { 0 => "S", 1 => "A", _ => "B" };
        DialogueManager.Instance?.ShowMetaToast("自由挑战战报",
            $"评级 {gradeName} · 效率 {result.EfficiencyScore} · 守住了 {result.Waves} 波{(result.Easy ? "（轻松）" : "")}");
    }
}

using System;
using System.Collections.Generic;

/// <summary>
/// 成就系统（元进度，跨周目保留）
///
/// 【口径】
/// 成就是"这一路你做过什么"的墙，不报好感/勇气数字、不写结局条件。
/// 解锁判定全是读 GameManager 现有账本（选择记录 / 成长 / 背包 / 隐藏物品 / 结局图鉴），
/// 不新增第二份状态；存档里只存已解锁 id 清单。
/// 触发点：RecordChoice / AddGrowth / AddItem / FoundHiddenItem 之后统一 Check。
/// </summary>
public static class Achievements
{
    public sealed class Def
    {
        public string Id = "";
        public string Name = "";
        public string Desc = "";
        public Func<GameManager, bool> When;
    }

    private static int CountPrefix(GameManager gm, string prefix)
    {
        int n = 0;
        foreach (var key in gm.ChoiceHistory.Keys)
            if (key.StartsWith(prefix))
                n++;
        return n;
    }

    public static readonly List<Def> All = new()
    {
        new() { Id = "first_choice", Name = "第一次开口", Desc = "做出了你的第一个选择。",
            When = gm => gm.ChoiceCount >= 1 },
        new() { Id = "prologue_done", Name = "那首歌", Desc = "把序章听完了。",
            When = gm => gm.HasChoice("growth_done_0") },
        new() { Id = "farewell_done", Name = "晚安说出口", Desc = "走过了《晚安》那一夜。",
            When = gm => gm.HasChoice("growth_done_5") },
        new() { Id = "halfway_done", Name = "还想再见", Desc = "走到了第十章。",
            When = gm => gm.HasChoice("growth_done_10") },
        new() { Id = "cleared", Name = "后来", Desc = "把这一路走完了。",
            When = gm => gm.Cleared },
        new() { Id = "travel_done", Name = "去一趟旅行", Desc = "旅行篇三章都走完了。",
            When = gm => gm.HasChoice("growth_done_21") },
        new() { Id = "stage_hear", Name = "开始听", Desc = "成长走到了《开始听》。",
            When = gm => gm.GrowthStage >= 1 },
        new() { Id = "stage_understand", Name = "开始懂了", Desc = "成长走到了最后一格。",
            When = gm => gm.GrowthStage >= 4 },
        new() { Id = "cold_s", Name = "守住饭桌的人", Desc = "冷场保卫战打出了 S。",
            When = gm => gm.HasChoice("ch18_cold_s") || gm.GetChoice("cold_free_best") == 0 },
        new() { Id = "cold_cards", Name = "卡册成册", Desc = "冷场卡册收齐了三分之二。",
            When = gm => CountPrefix(gm, "ch18_card_") >= 10 },
        new() { Id = "hidden_3", Name = "眼尖", Desc = "找到了三件藏起来的东西。",
            When = gm => gm.HiddenItemsFound >= 3 },
        new() { Id = "hidden_all", Name = "全都找到了", Desc = "隐藏物品一件不落。",
            When = gm => GameManager.TotalHiddenItems > 0 && gm.HiddenItemsFound >= GameManager.TotalHiddenItems },
        new() { Id = "bag_8", Name = "口袋渐满", Desc = "背包里攒下了八件东西。",
            When = gm => gm.InventoryItems.Count >= 8 },
        new() { Id = "endings_2", Name = "不止一种后来", Desc = "走到过两种不同的后来。",
            When = gm => CountPrefix(gm, "ending_seen_") >= 2 },
        new() { Id = "endings_all", Name = "每一种后来", Desc = "四种后来都走到过了。",
            When = gm => CountPrefix(gm, "ending_seen_") >= 4 },
        new() { Id = "replay_1", Name = "重写一句", Desc = "回到某一处抉择，选了另一条路。",
            When = gm => gm.HasChoice("replay_done") },
        new() { Id = "jukebox_all", Name = "都听一遍", Desc = "留声机里的九首，都点过一遍。",
            When = gm => CountPrefix(gm, "jukebox_heard_") >= Jukebox.TrackCount },
        new() { Id = "night_owl", Name = "夜里来的", Desc = "在深夜里打开过这个游戏。",
            When = gm => gm.HasChoice("opened_late_night") },
        new() { Id = "billiard_pro", Name = "常胜的杆法", Desc = "自由局赢下三局。",
            When = gm => gm.GetChoice("billiard_free_wins") >= 3 },
        new() { Id = "endless_8", Name = "饭局常客", Desc = "无尽饭局熬到第八波。",
            When = gm => gm.GetChoice("cold_endless_best_wave") >= 8 },
        new() { Id = "daily_first", Name = "今日有局", Desc = "赴过一场今日饭局。",
            When = gm => CountPrefix(gm, "daily_done_") >= 1 },
        new() { Id = "share_3", Name = "发给一个人看", Desc = "保存过三张分享卡。",
            When = gm => gm.GetChoice("share_saved") >= 3 },
        new() { Id = "time_machine", Name = "回去坐一会儿", Desc = "时光机里的三样，都再玩过一遍。",
            When = gm => gm.GetChoice("tm_stone_best") >= 0 && gm.GetChoice("tm_tug_count") >= 1 && gm.GetChoice("tm_fog_count") >= 1 },
        new() { Id = "combo_all", Name = "六味成席", Desc = "冷场桌上的六对连携，都尝过一遍。",
            When = gm => CountPrefix(gm, "ch18_combo_") >= 6 },
        new() { Id = "shared_pause", Name = "同框停顿", Desc = "愿意和她一起先不说话。",
            When = gm => gm.GetChoice("shared_pause_18") == 1
                || gm.GetChoice("shared_pause_19") == 1
                || gm.GetChoice("shared_pause_21") == 1 },
        new() { Id = "scrapbook", Name = "合订手账", Desc = "把三程路翻成了一本。",
            When = gm => gm.HasChoice("travel_scrapbook_opened") },
        new() { Id = "he_notes", Name = "他也记得", Desc = "自己的便签里，至少写下三件小事。",
            When = gm => DemoAppPage.CountUnlockedHeRemembers() >= 3 },
        new() { Id = "ride_south", Name = "九十九公里", Desc = "把向南那一程骑完了。",
            When = gm => gm.HasChoice("growth_done_12") || gm.HasChoice("ch12_charge1") },
        new() { Id = "shop_once", Name = "小卖部的灯", Desc = "在晚风小卖部买过东西。",
            When = gm => Economy.ShopOwnedCount() >= 1 },
        new() { Id = "desk_half", Name = "桌上渐渐满了", Desc = "书桌陈列柜收了一半。",
            When = gm =>
            {
                var (owned, total) = Economy.DeskProgress();
                return total > 0 && owned * 2 >= total;
            } },
        new() { Id = "wallpaper_on", Name = "换一张桌面", Desc = "给手机换过一张壁纸。",
            When = gm => !string.IsNullOrEmpty(Economy.EquippedWallpaperId) },
        new() { Id = "bar_stage", Name = "上台唱过", Desc = "酒吧驻唱跟拍过一回。",
            When = gm => SidePlay.BarClears >= 1 },
        new() { Id = "rain_letter", Name = "雨里写下的信", Desc = "深夜听雨，把一封信写完了。",
            When = gm => SidePlay.HasLetter },
    };

    public static Def ById(string id) => All.Find(d => d.Id == id);

    /// <summary>运行时检查：新达成的当场解锁（弹提示）</summary>
    public static void Check(GameManager gm)
    {
        if (gm == null)
            return;
        foreach (var def in All)
        {
            if (gm.HasAchievement(def.Id))
                continue;
            bool hit = false;
            try { hit = def.When(gm); } catch { /* 判定异常不挡游戏 */ }
            if (hit)
            {
                gm.UnlockAchievement(def.Id, def.Name, def.Desc);
                SteamManager.NotifyUnlock(def.Id);
            }
        }
    }

    /// <summary>读档时静默补齐：老玩家按现有进度该有的成就直接记上，不弹提示</summary>
    public static void SyncSilent(GameManager gm)
    {
        if (gm == null)
            return;
        foreach (var def in All)
        {
            if (gm.HasAchievement(def.Id))
                continue;
            bool hit = false;
            try { hit = def.When(gm); } catch { }
            if (hit)
            {
                gm.GrantAchievementSilent(def.Id);
                SteamManager.NotifyUnlock(def.Id, silent: true);
            }
        }
    }
}

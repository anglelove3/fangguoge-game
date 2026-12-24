using Godot;
using System.Collections.Generic;

/// <summary>
/// 生活费经济账：兼职、购买、送礼、壁纸装备。
/// 状态独立成 EconomySave，挂进主存档；老档缺字段时按空账处理再补开局生活费。
/// 送礼与兼职不改主线好感/勇气，四结局与隐藏结局判定保持原样。
/// </summary>
public static class Economy
{
    public class EconomySave
    {
        public int livingAllowance { get; set; }
        public List<string> ownedShop { get; set; }
        public string equippedWallpaper { get; set; }
        public Dictionary<string, int> jobLevels { get; set; }
        public Dictionary<string, int> jobXp { get; set; }
        public string jobDay { get; set; }
        public List<string> jobsDoneToday { get; set; }
        public List<string> giftedKeys { get; set; }
        public string stipendDay { get; set; }
        public int giftBond { get; set; }
        public bool walletInited { get; set; }
    }

    private static int livingAllowance;
    private static readonly HashSet<string> ownedShop = new();
    private static string equippedWallpaper = "";
    private static readonly Dictionary<string, int> jobLevels = new();
    private static readonly Dictionary<string, int> jobXp = new();
    private static string jobDay = "";
    private static readonly HashSet<string> jobsDoneToday = new();
    private static readonly HashSet<string> giftedKeys = new();
    private static string stipendDay = "";
    private static int giftBond;
    private static bool walletInited;

    public static int LivingAllowance => livingAllowance;

    /// <summary>小游戏/驻唱结算加生活费。不改主线好感与勇气。</summary>
    public static void AddLivingAllowance(int amount)
    {
        if (amount == 0)
            return;
        livingAllowance = Mathf.Max(0, livingAllowance + amount);
    }
    public static string EquippedWallpaperId => equippedWallpaper ?? "";
    public static int GiftBond => giftBond;
    public static string CurrencyName => EconomyData.Jobs.CurrencyName ?? "生活费";

    public static void Reset()
    {
        livingAllowance = 0;
        ownedShop.Clear();
        equippedWallpaper = "";
        jobLevels.Clear();
        jobXp.Clear();
        jobDay = "";
        jobsDoneToday.Clear();
        giftedKeys.Clear();
        stipendDay = "";
        giftBond = 0;
        walletInited = false;
        EnsureWallet(GameManager.Instance);
    }

    public static EconomySave Export()
    {
        return new EconomySave
        {
            livingAllowance = livingAllowance,
            ownedShop = new List<string>(ownedShop),
            equippedWallpaper = equippedWallpaper ?? "",
            jobLevels = new Dictionary<string, int>(jobLevels),
            jobXp = new Dictionary<string, int>(jobXp),
            jobDay = jobDay ?? "",
            jobsDoneToday = new List<string>(jobsDoneToday),
            giftedKeys = new List<string>(giftedKeys),
            stipendDay = stipendDay ?? "",
            giftBond = giftBond,
            walletInited = walletInited,
        };
    }

    public static void Import(EconomySave data)
    {
        livingAllowance = data?.livingAllowance ?? 0;
        ownedShop.Clear();
        foreach (var id in data?.ownedShop ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                ownedShop.Add(id);
        equippedWallpaper = data?.equippedWallpaper ?? "";
        jobLevels.Clear();
        if (data?.jobLevels != null)
            foreach (var kv in data.jobLevels)
                jobLevels[kv.Key] = kv.Value;
        jobXp.Clear();
        if (data?.jobXp != null)
            foreach (var kv in data.jobXp)
                jobXp[kv.Key] = kv.Value;
        jobDay = data?.jobDay ?? "";
        jobsDoneToday.Clear();
        foreach (var id in data?.jobsDoneToday ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                jobsDoneToday.Add(id);
        giftedKeys.Clear();
        foreach (var id in data?.giftedKeys ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                giftedKeys.Add(id);
        stipendDay = data?.stipendDay ?? "";
        giftBond = data?.giftBond ?? 0;
        walletInited = data?.walletInited ?? false;
        EnsureWallet(GameManager.Instance);
        EnsureJobDay();
    }

    public static void EnsureWallet(GameManager gm)
    {
        if (walletInited)
            return;
        livingAllowance += Mathf.Max(0, EconomyData.Jobs.StartAllowance);
        walletInited = true;
    }

    public static void GrantDailyStipend(GameManager gm)
    {
        if (gm == null)
            return;
        EnsureWallet(gm);
        string today = Cultivate.TodayKey();
        if (stipendDay == today)
            return;
        stipendDay = today;
        int add = Mathf.Max(0, EconomyData.Jobs.DailyStipend);
        if (add > 0)
            livingAllowance += add;
        gm.SaveGame();
    }

    public static bool Owns(string itemId) =>
        !string.IsNullOrEmpty(itemId) && ownedShop.Contains(itemId);

    public static bool OwnsCard(string cardId)
    {
        var item = EconomyData.ShopItemForCard(cardId);
        return item != null && Owns(item.Id);
    }

    public static int JobLevel(string jobId) =>
        jobLevels.TryGetValue(jobId, out int lv) ? Mathf.Max(1, lv) : 1;

    public static int JobXp(string jobId) =>
        jobXp.TryGetValue(jobId, out int xp) ? xp : 0;

    public static int PayOf(EconomyData.JobDef job)
    {
        if (job == null)
            return 0;
        int lv = JobLevel(job.Id);
        return job.BasePay + job.PayPerLevel * (lv - 1);
    }

    public static bool JobOpen(EconomyData.JobDef job) =>
        job != null && EconomyData.StoryGateChapter() >= job.FromChapter;

    public static bool ItemOpen(EconomyData.ShopItem item) =>
        item != null && EconomyData.StoryGateChapter() >= item.FromChapter;

    public static bool JobDoneToday(string jobId)
    {
        EnsureJobDay();
        return jobsDoneToday.Contains(jobId);
    }

    public static string EquippedWallpaperPath()
    {
        if (string.IsNullOrEmpty(equippedWallpaper))
            return "";
        var item = EconomyData.Item(equippedWallpaper);
        if (item == null || string.IsNullOrEmpty(item.WallpaperPath) || !Owns(item.Id))
            return "";
        return item.WallpaperPath;
    }

    public static string DoJob(GameManager gm, string jobId)
    {
        var job = EconomyData.Job(jobId);
        if (gm == null || job == null)
            return "没有这份兼职。";
        if (!JobOpen(job))
            return "这份兼职还没到能上手的时候。";
        EnsureWallet(gm);
        EnsureJobDay();
        if (jobsDoneToday.Contains(job.Id))
            return "今天这份已经做过了。明天再来。";
        if (!Cultivate.TrySpend(gm, job.Energy, out string fail))
            return fail;

        int pay = PayOf(job);
        livingAllowance += pay;
        jobsDoneToday.Add(job.Id);

        int lv = JobLevel(job.Id);
        int xp = JobXp(job.Id) + Mathf.Max(1, job.XpPerShift);
        int need = Mathf.Max(1, job.XpToLevel);
        if (lv < job.MaxLevel && xp >= need)
        {
            lv += 1;
            xp = 0;
        }
        else if (lv >= job.MaxLevel)
        {
            xp = 0;
        }
        jobLevels[job.Id] = lv;
        jobXp[job.Id] = xp;

        if (job.Growth > 0)
            gm.AddGrowth(job.Growth);

        gm.SaveGame();
        string line = PickLine(job);
        string levelNote = lv > 1 ? $" · 熟练 {lv}/{job.MaxLevel}" : "";
        return $"{line}\n{CurrencyName} +{pay}{levelNote}";
    }

    public static string Buy(GameManager gm, string itemId)
    {
        var item = EconomyData.Item(itemId);
        if (gm == null || item == null)
            return "货架上没有这件。";
        if (!ItemOpen(item))
            return "这件东西还没进货。";
        EnsureWallet(gm);
        if (Owns(item.Id))
            return "已经买过了。";
        if (livingAllowance < item.Price)
            return $"{CurrencyName}不够（还差 {item.Price - livingAllowance}）。先去兼职攒一攒。";

        livingAllowance -= item.Price;
        ownedShop.Add(item.Id);

        if (item.Category == "card" && !string.IsNullOrEmpty(item.CardId))
            ColdTable.UnlockCard(item.CardId, "小卖部的新牌，下次开桌会进牌库。");

        gm.SaveGame();
        return $"买下了「{item.Name}」。{CurrencyName} −{item.Price}，还剩 {livingAllowance}。";
    }

    public static string EquipWallpaper(GameManager gm, string itemId)
    {
        if (string.IsNullOrEmpty(itemId))
        {
            equippedWallpaper = "";
            gm?.SaveGame();
            return "壁纸改回跟着故事走。";
        }
        var item = EconomyData.Item(itemId);
        if (item == null || item.Category != "wallpaper")
            return "这不是一张能换上的壁纸。";
        if (!Owns(item.Id))
            return "还没买下这张壁纸。";
        equippedWallpaper = item.Id;
        gm?.SaveGame();
        return $"已换上「{item.Name}」。打开手机就能看见。";
    }

    public static bool HasGifted(string giftId, string recipientId) =>
        giftedKeys.Contains(GiftKey(giftId, recipientId));

    public static string GiveGift(GameManager gm, string giftId, string recipientId)
    {
        var item = EconomyData.Item(giftId);
        var who = EconomyData.Gifts.Recipients?.Find(r => r.Id == recipientId);
        if (gm == null || item == null || item.Category != "gift")
            return "这件不能拿去送人。";
        if (who == null)
            return "现在还想不到要送给谁。";
        if (!Owns(item.Id))
            return "你还没买下这件礼物。";
        if (EconomyData.StoryGateChapter() < who.FromChapter)
            return "这个人还没走到能收下东西的时候。";

        bool again = HasGifted(giftId, recipientId);
        var reaction = EconomyData.Reaction(giftId, recipientId);
        string line = again
            ? (reaction?.Again ?? EconomyData.Gifts.FallbackAgain)
            : (reaction?.First ?? EconomyData.Gifts.FallbackFirst);

        if (!again)
        {
            giftedKeys.Add(GiftKey(giftId, recipientId));
            if (reaction != null)
            {
                if (reaction.Growth > 0)
                    gm.AddGrowth(reaction.Growth);
                if (reaction.Social > 0 && !string.IsNullOrEmpty(who.SocialId))
                    gm.SetSocialAff(who.SocialId, gm.GetSocialAff(who.SocialId) + reaction.Social);
                if (reaction.JieHint > 0)
                    giftBond += reaction.JieHint;
            }
            gm.SaveGame();
        }

        return $"{who.Name}：{line}";
    }

    public static bool DeskUnlocked(EconomyData.DeskItem item)
    {
        if (item == null)
            return false;
        var gm = GameManager.Instance;
        if (item.Unlock == "shop" || item.Kind == "shop")
            return Owns(item.Id);
        return gm != null && gm.HasItem(item.Id);
    }

    public static (int Owned, int Total) DeskProgress()
    {
        int total = EconomyData.Desk.Items?.Count ?? 0;
        int owned = 0;
        foreach (var item in EconomyData.Desk.Items ?? new List<EconomyData.DeskItem>())
            if (DeskUnlocked(item))
                owned++;
        return (owned, total);
    }

    public static int ShopOwnedCount() => ownedShop.Count;

    public static int ShopTotalCount() => EconomyData.Shop.Items?.Count ?? 0;

    private static void EnsureJobDay()
    {
        string today = Cultivate.TodayKey();
        if (jobDay == today)
            return;
        jobDay = today;
        jobsDoneToday.Clear();
    }

    private static string GiftKey(string giftId, string recipientId) =>
        $"{giftId}|{recipientId}";

    private static string PickLine(EconomyData.JobDef job)
    {
        if (job.Lines == null || job.Lines.Count == 0)
            return $"{job.Name}做完了。";
        int idx = (int)(GD.Randi() % (uint)job.Lines.Count);
        return job.Lines[idx];
    }
}

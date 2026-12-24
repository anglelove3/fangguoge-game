using System.Collections.Generic;
using System.Text.Json.Serialization;

/// <summary>
/// 生活费 / 兼职 / 小卖部 / 书桌陈列柜的 JSON 模型与读取。
/// 数据：data/economy/*.json 与 data/cards/shop_cold.json。
/// </summary>
public static class EconomyData
{
    public class JobDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
        [JsonPropertyName("energy")] public int Energy { get; set; } = 1;
        [JsonPropertyName("basePay")] public int BasePay { get; set; }
        [JsonPropertyName("payPerLevel")] public int PayPerLevel { get; set; }
        [JsonPropertyName("maxLevel")] public int MaxLevel { get; set; } = 5;
        [JsonPropertyName("xpPerShift")] public int XpPerShift { get; set; } = 1;
        [JsonPropertyName("xpToLevel")] public int XpToLevel { get; set; } = 3;
        [JsonPropertyName("fromChapter")] public int FromChapter { get; set; }
        [JsonPropertyName("growth")] public int Growth { get; set; }
        [JsonPropertyName("lines")] public List<string> Lines { get; set; } = new();
    }

    public class JobsFile
    {
        [JsonPropertyName("currencyName")] public string CurrencyName { get; set; } = "生活费";
        [JsonPropertyName("startAllowance")] public int StartAllowance { get; set; } = 48;
        [JsonPropertyName("dailyStipend")] public int DailyStipend { get; set; } = 12;
        [JsonPropertyName("walletInitKey")] public string WalletInitKey { get; set; } = "economy_wallet_inited";
        [JsonPropertyName("jobs")] public List<JobDef> Jobs { get; set; } = new();
    }

    public class ShopCategory
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
    }

    public class ShopItem
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("category")] public string Category { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
        [JsonPropertyName("price")] public int Price { get; set; }
        [JsonPropertyName("icon")] public string Icon { get; set; } = "";
        [JsonPropertyName("fromChapter")] public int FromChapter { get; set; }
        [JsonPropertyName("cardId")] public string CardId { get; set; } = "";
        [JsonPropertyName("wallpaperPath")] public string WallpaperPath { get; set; } = "";
    }

    public class ShopFile
    {
        [JsonPropertyName("shopName")] public string ShopName { get; set; } = "晚风小卖部";
        [JsonPropertyName("shopBlurb")] public string ShopBlurb { get; set; } = "";
        [JsonPropertyName("categories")] public List<ShopCategory> Categories { get; set; } = new();
        [JsonPropertyName("items")] public List<ShopItem> Items { get; set; } = new();
    }

    public class GiftRecipient
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("fromChapter")] public int FromChapter { get; set; }
        [JsonPropertyName("socialId")] public string SocialId { get; set; } = "";
    }

    public class GiftReaction
    {
        [JsonPropertyName("giftId")] public string GiftId { get; set; } = "";
        [JsonPropertyName("recipientId")] public string RecipientId { get; set; } = "";
        [JsonPropertyName("first")] public string First { get; set; } = "";
        [JsonPropertyName("again")] public string Again { get; set; } = "";
        [JsonPropertyName("growth")] public int Growth { get; set; }
        [JsonPropertyName("social")] public int Social { get; set; }
        [JsonPropertyName("jieHint")] public int JieHint { get; set; }
    }

    public class GiftsFile
    {
        [JsonPropertyName("recipients")] public List<GiftRecipient> Recipients { get; set; } = new();
        [JsonPropertyName("reactions")] public List<GiftReaction> Reactions { get; set; } = new();
        [JsonPropertyName("fallbackFirst")] public string FallbackFirst { get; set; } = "";
        [JsonPropertyName("fallbackAgain")] public string FallbackAgain { get; set; } = "";
    }

    public class DeskItem
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("kind")] public string Kind { get; set; } = "";
        [JsonPropertyName("unlock")] public string Unlock { get; set; } = "item";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("hint")] public string Hint { get; set; } = "";
        [JsonPropertyName("icon")] public string Icon { get; set; } = "";
        [JsonPropertyName("monologue")] public string Monologue { get; set; } = "";
    }

    public class DeskFile
    {
        [JsonPropertyName("title")] public string Title { get; set; } = "书桌陈列柜";
        [JsonPropertyName("counter")] public string Counter { get; set; } = "已收集 {0} / {1}";
        [JsonPropertyName("lockedName")] public string LockedName { get; set; } = "尚未放上桌";
        [JsonPropertyName("items")] public List<DeskItem> Items { get; set; } = new();
    }

    public class ShopColdFile
    {
        [JsonPropertyName("cards")] public List<ColdTable.CardDef> Cards { get; set; } = new();
    }

    private static JobsFile jobs;
    private static ShopFile shop;
    private static GiftsFile gifts;
    private static DeskFile desk;
    private static ShopColdFile shopCards;

    public static JobsFile Jobs =>
        jobs ??= DataStore.LoadJson<JobsFile>("res://data/economy/jobs.json") ?? new JobsFile();

    public static ShopFile Shop =>
        shop ??= DataStore.LoadJson<ShopFile>("res://data/economy/shop.json") ?? new ShopFile();

    public static GiftsFile Gifts =>
        gifts ??= DataStore.LoadJson<GiftsFile>("res://data/economy/gifts.json") ?? new GiftsFile();

    public static DeskFile Desk =>
        desk ??= DataStore.LoadJson<DeskFile>("res://data/economy/desk.json") ?? new DeskFile();

    public static List<ColdTable.CardDef> ShopCards =>
        (shopCards ??= DataStore.LoadJson<ShopColdFile>("res://data/cards/shop_cold.json") ?? new ShopColdFile())
        .Cards ?? new List<ColdTable.CardDef>();

    public static void Reload()
    {
        jobs = null;
        shop = null;
        gifts = null;
        desk = null;
        shopCards = null;
    }

    public static JobDef Job(string id) => Jobs.Jobs?.Find(j => j.Id == id);

    public static ShopItem Item(string id) => Shop.Items?.Find(i => i.Id == id);

    public static bool IsShopCard(string cardId)
    {
        if (string.IsNullOrEmpty(cardId))
            return false;
        foreach (var c in ShopCards)
            if (c.Id == cardId)
                return true;
        return false;
    }

    public static ShopItem ShopItemForCard(string cardId) =>
        Shop.Items?.Find(i => i.Category == "card" && i.CardId == cardId);

    public static GiftReaction Reaction(string giftId, string recipientId) =>
        Gifts.Reactions?.Find(r => r.GiftId == giftId && r.RecipientId == recipientId);

    public static int StoryGateChapter()
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return 0;
        if (gm.Cleared || gm.FurthestChapter >= 99)
            return 21;
        return gm.StoryChapter;
    }
}

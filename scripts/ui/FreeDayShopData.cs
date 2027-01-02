using System.Collections.Generic;
using System.Text.Json.Serialization;

/// <summary>自由活动日随身小包：货架与送礼反应，全部来自 data/world/free_day_shop.json。</summary>
public static class FreeDayShopData
{
    public class ItemDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("price")] public int Price { get; set; }
        [JsonPropertyName("kind")] public string Kind { get; set; } = "self";
        [JsonPropertyName("hint")] public string Hint { get; set; } = "";
        [JsonPropertyName("singing")] public int Singing { get; set; }
        [JsonPropertyName("energy")] public int Energy { get; set; }
        [JsonPropertyName("spark")] public int Spark { get; set; }
        [JsonPropertyName("trust")] public int Trust { get; set; }
        [JsonPropertyName("chemistry")] public int Chemistry { get; set; }
        [JsonPropertyName("merchant")] public string Merchant { get; set; } = "";
        [JsonPropertyName("wryNote")] public string WryNote { get; set; } = "";
        [JsonPropertyName("useText")] public string UseText { get; set; } = "";
        [JsonPropertyName("giftText")] public string GiftText { get; set; } = "";
    }

    public class ShopFile
    {
        [JsonPropertyName("title")] public string Title { get; set; } = "随身小包";
        [JsonPropertyName("subtitle")] public string Subtitle { get; set; } = "买点东西";
        [JsonPropertyName("items")] public List<ItemDef> Items { get; set; } = new();
    }

    private static ShopFile cache;

    public static ShopFile Shop =>
        cache ??= DataStore.LoadJson<ShopFile>("res://data/world/free_day_shop.json") ?? new ShopFile();

    public static ItemDef Item(string id)
    {
        foreach (var item in Shop.Items)
            if (item.Id == id)
                return item;
        return null;
    }
}

using Godot;
using System.Collections.Generic;
using System.Text.Json.Serialization;

/// <summary>
/// 外卖小馆：给自己点夜宵、悄悄给她点、订单小票。
/// 菜单在 data/phone/takeout.json。花生活费；自己那顿回一点精力，每天一次。
/// 给她点只走小票和一句克制的回音，不改主线好感与勇气。
/// </summary>
public static class TakeoutLedger
{
    public class TakeoutSave
    {
        public List<Receipt> receipts { get; set; }
        public string selfDay { get; set; }
        public int selfCountToday { get; set; }
        public Dictionary<string, int> herOrderCounts { get; set; }
    }

    public class Receipt
    {
        public string Id { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Name { get; set; } = "";
        public string Shop { get; set; } = "";
        public int Price { get; set; }
        public string Day { get; set; } = "";
        public string Note { get; set; } = "";
        public string Body { get; set; } = "";
        public string Reaction { get; set; } = "";
    }

    private static readonly List<Receipt> receipts = new();
    private static string selfDay = "";
    private static int selfCountToday;
    private static readonly Dictionary<string, int> herOrderCounts = new();

    public static IReadOnlyList<Receipt> Receipts => receipts;

    public static void Reset()
    {
        receipts.Clear();
        selfDay = "";
        selfCountToday = 0;
        herOrderCounts.Clear();
    }

    public static TakeoutSave Export() => new()
    {
        receipts = new List<Receipt>(receipts),
        selfDay = selfDay ?? "",
        selfCountToday = selfCountToday,
        herOrderCounts = new Dictionary<string, int>(herOrderCounts),
    };

    public static void Import(TakeoutSave data)
    {
        receipts.Clear();
        foreach (var rec in data?.receipts ?? new List<Receipt>())
        {
            if (rec == null || string.IsNullOrEmpty(rec.Id))
                continue;
            receipts.Add(rec);
        }
        selfDay = data?.selfDay ?? "";
        selfCountToday = data?.selfCountToday ?? 0;
        herOrderCounts.Clear();
        if (data?.herOrderCounts != null)
        {
            foreach (var kv in data.herOrderCounts)
            {
                if (!string.IsNullOrEmpty(kv.Key))
                    herOrderCounts[kv.Key] = kv.Value;
            }
        }
        EnsureSelfDay();
    }

    public static int SelfOrdersToday()
    {
        EnsureSelfDay();
        return selfCountToday;
    }

    public static int HerOrderCount(string orderId) =>
        !string.IsNullOrEmpty(orderId) && herOrderCounts.TryGetValue(orderId, out int n) ? n : 0;

    public static Receipt Latest => receipts.Count > 0 ? receipts[receipts.Count - 1] : null;

    public static string PlaceSelf(GameManager gm, TakeoutAppPage.OrderDef order)
    {
        if (gm == null || order == null)
            return "这单点不成。";
        Cultivate.EnsureDay(gm);
        Economy.EnsureWallet(gm);
        EnsureSelfDay();

        int limit = Mathf.Max(1, TakeoutAppPage.Data.SelfDailyLimit);
        if (selfCountToday >= limit)
            return TakeoutAppPage.Data.SelfDoneHint;

        if (Economy.LivingAllowance < order.Price)
            return $"{Economy.CurrencyName}不够（还差 {order.Price - Economy.LivingAllowance}）。先去兼职攒一攒。";

        Economy.AddLivingAllowance(-order.Price);
        int restore = Mathf.Clamp(order.Energy, 0, 2);
        int before = gm.Energy < 0 ? 0 : gm.Energy;
        int after = Mathf.Min(Cultivate.Data.EnergyMax, before + restore);
        gm.SetEnergy(after, gm.CultivateEnergyDay);
        selfCountToday += 1;

        var receipt = MakeReceipt(order, "self", "");
        receipts.Add(receipt);
        gm.SaveGame();

        string energyNote = after > before
            ? $"精力 +{after - before}（{after}/{Cultivate.Data.EnergyMax}）"
            : $"精力已满（{after}/{Cultivate.Data.EnergyMax}）";
        return $"{JoinVignette(order)}\n{Economy.CurrencyName} −{order.Price}，还剩 {Economy.LivingAllowance}。{energyNote}";
    }

    public static string PlaceHer(GameManager gm, TakeoutAppPage.OrderDef order)
    {
        if (gm == null || order == null)
            return "这单点不成。";
        if (!TakeoutAppPage.HerUnlocked(gm))
            return TakeoutAppPage.Data.HerLockedHint;
        Cultivate.EnsureDay(gm);
        Economy.EnsureWallet(gm);

        if (Economy.LivingAllowance < order.Price)
            return $"{Economy.CurrencyName}不够（还差 {order.Price - Economy.LivingAllowance}）。先去兼职攒一攒。";

        Economy.AddLivingAllowance(-order.Price);
        int times = HerOrderCount(order.Id) + 1;
        herOrderCounts[order.Id] = times;
        string reaction = times <= 1
            ? (string.IsNullOrEmpty(order.Reaction) ? "她回：收到了。谢谢。" : order.Reaction)
            : (string.IsNullOrEmpty(order.ReactionAgain) ? order.Reaction : order.ReactionAgain);

        var receipt = MakeReceipt(order, "her", reaction);
        receipts.Add(receipt);
        gm.SaveGame();
        return $"{JoinVignette(order)}\n{reaction}\n{Economy.CurrencyName} −{order.Price}，还剩 {Economy.LivingAllowance}。";
    }

    private static Receipt MakeReceipt(TakeoutAppPage.OrderDef order, string kind, string reaction)
    {
        return new Receipt
        {
            Id = $"{order.Id}_{receipts.Count + 1}_{Cultivate.TodayKey()}",
            Kind = kind,
            Name = order.Name ?? "",
            Shop = order.Shop ?? "",
            Price = order.Price,
            Day = Cultivate.TodayKey(),
            Note = order.Note ?? "",
            Body = JoinVignette(order),
            Reaction = reaction ?? "",
        };
    }

    private static string JoinVignette(TakeoutAppPage.OrderDef order)
    {
        if (order?.Vignette == null || order.Vignette.Count == 0)
            return order?.Blurb ?? "";
        return string.Join("\n", order.Vignette);
    }

    private static void EnsureSelfDay()
    {
        string today = Cultivate.TodayKey();
        if (selfDay == today)
            return;
        selfDay = today;
        selfCountToday = 0;
    }
}

/// <summary>外卖 App 页：三栏菜单 + 纸质小票。</summary>
public partial class TakeoutAppPage : PhoneAppPage
{
    public class OrderDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("shop")] public string Shop { get; set; } = "";
        [JsonPropertyName("price")] public int Price { get; set; }
        [JsonPropertyName("energy")] public int Energy { get; set; }
        [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
        [JsonPropertyName("note")] public string Note { get; set; } = "";
        [JsonPropertyName("vignette")] public List<string> Vignette { get; set; } = new();
        [JsonPropertyName("reaction")] public string Reaction { get; set; } = "";
        [JsonPropertyName("reactionAgain")] public string ReactionAgain { get; set; } = "";
    }

    public class TakeoutFile
    {
        [JsonPropertyName("appName")] public string AppName { get; set; } = "外卖";
        [JsonPropertyName("selfTab")] public string SelfTab { get; set; } = "给自己点夜宵";
        [JsonPropertyName("herTab")] public string HerTab { get; set; } = "悄悄给她点";
        [JsonPropertyName("receiptTab")] public string ReceiptTab { get; set; } = "订单小票";
        [JsonPropertyName("selfDailyLimit")] public int SelfDailyLimit { get; set; } = 1;
        [JsonPropertyName("herFromChapter")] public int HerFromChapter { get; set; } = 11;
        [JsonPropertyName("herFriendId")] public string HerFriendId { get; set; } = "jie";
        [JsonPropertyName("walletHint")] public string WalletHint { get; set; } = "";
        [JsonPropertyName("selfDoneHint")] public string SelfDoneHint { get; set; } = "";
        [JsonPropertyName("herLockedHint")] public string HerLockedHint { get; set; } = "";
        [JsonPropertyName("emptyReceipts")] public string EmptyReceipts { get; set; } = "";
        [JsonPropertyName("selfOrders")] public List<OrderDef> SelfOrders { get; set; } = new();
        [JsonPropertyName("herOrders")] public List<OrderDef> HerOrders { get; set; } = new();
    }

    private static TakeoutFile data;
    public static TakeoutFile Data =>
        data ??= DataStore.LoadJson<TakeoutFile>("res://data/phone/takeout.json") ?? new TakeoutFile();

    public static void Reload() => data = null;

    public static bool HerUnlocked(GameManager gm)
    {
        if (gm == null)
            return false;
        string friendId = string.IsNullOrEmpty(Data.HerFriendId) ? "jie" : Data.HerFriendId;
        if (gm.IsFriended(friendId))
            return true;
        return EconomyData.StoryGateChapter() >= Data.HerFromChapter;
    }

    private static readonly Color HeaderYellow = new(0.92f, 0.70f, 0.08f);
    private static readonly Color InkDark = new(0.18f, 0.14f, 0.08f);
    private static readonly Color InkGrey = new(0.48f, 0.42f, 0.32f);
    private static readonly Color Paper = new(0.98f, 0.95f, 0.88f);
    private static readonly Color PaperDeep = new(0.95f, 0.90f, 0.78f);

    private string tab = "self";
    private Label walletLabel;
    private Label hintLabel;
    private HBoxContainer tabs;
    private VBoxContainer list;
    private Control receiptLayer;
    private Label receiptTitle;
    private Label receiptMeta;
    private Label receiptBody;
    private Label receiptNote;
    private Label receiptReaction;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var bg = new ColorRect { Color = PaperDeep, MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var (_, box, _) = MakeHeader(HeaderYellow);
        AddBackAndTitle(box, PhoneData.App("meituan")?.Name ?? Data.AppName, InkDark);

        walletLabel = MakeLabel("", 20, InkDark);
        walletLabel.OffsetLeft = 28;
        walletLabel.OffsetTop = 108;
        walletLabel.OffsetRight = 720;
        walletLabel.OffsetBottom = 140;
        AddChild(walletLabel);

        hintLabel = MakeLabel("", 18, InkGrey);
        hintLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        hintLabel.OffsetLeft = 28;
        hintLabel.OffsetTop = 140;
        hintLabel.OffsetRight = 732;
        hintLabel.OffsetBottom = 188;
        AddChild(hintLabel);

        tabs = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        tabs.AddThemeConstantOverride("separation", 8);
        tabs.OffsetLeft = 22;
        tabs.OffsetTop = 192;
        tabs.OffsetRight = 738;
        tabs.OffsetBottom = 244;
        AddChild(tabs);

        var scroll = new ScrollContainer { MouseFilter = MouseFilterEnum.Stop };
        scroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        scroll.OffsetTop = 252;
        scroll.OffsetBottom = -16;
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        AddChild(scroll);

        list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 12);
        var wrap = UiKit.WrapMargin(list, 22, 4, 22, 18);
        wrap.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(wrap);

        BuildReceiptLayer();
        Rebuild();
    }

    public override void OnShown() => Rebuild();

    public override bool GoBack()
    {
        if (receiptLayer != null && receiptLayer.Visible)
        {
            CloseReceipt();
            return true;
        }
        return false;
    }

    /// <summary>验收用：按菜单 id 下一单，返回结算文案。</summary>
    public string PlaceOrderForQa(string orderId)
    {
        var self = Data.SelfOrders?.Find(o => o.Id == orderId);
        if (self != null)
            return OrderSelf(self);
        var her = Data.HerOrders?.Find(o => o.Id == orderId);
        if (her != null)
            return OrderHer(her);
        return "菜单上没有这道。";
    }

    /// <summary>验收用：打开最近一张小票。</summary>
    public void ShowLatestReceiptForQa()
    {
        if (TakeoutLedger.Latest != null)
            OpenReceipt(TakeoutLedger.Latest);
    }

    private void Rebuild()
    {
        var gm = GameManager.Instance;
        Cultivate.EnsureDay(gm);
        Economy.EnsureWallet(gm);

        if (walletLabel != null)
        {
            int em = Cultivate.Data.EnergyMax;
            int energy = gm?.Energy ?? em;
            walletLabel.Text = $"{Economy.CurrencyName}  {Economy.LivingAllowance}    精力 {energy}/{em}";
        }

        RebuildTabs();
        if (list == null)
            return;
        foreach (var child in list.GetChildren())
            child.QueueFree();

        if (tab == "receipts")
        {
            hintLabel.Text = "点过的夜宵会夹在这里。纸还在，热气已经散了。";
            BuildReceiptList();
            return;
        }

        if (tab == "her")
        {
            bool open = HerUnlocked(gm);
            hintLabel.Text = open
                ? "备注写短一点。送到了，她会回一句，不会把这件事说得很满。"
                : Data.HerLockedHint;
            if (!open)
            {
                list.AddChild(MakeHintCard(Data.HerLockedHint));
                return;
            }
            foreach (var order in Data.HerOrders ?? new List<OrderDef>())
                list.AddChild(MakeOrderCard(order, her: true));
            return;
        }

        bool done = TakeoutLedger.SelfOrdersToday() >= Mathf.Max(1, Data.SelfDailyLimit);
        hintLabel.Text = done ? Data.SelfDoneHint : Data.WalletHint;
        foreach (var order in Data.SelfOrders ?? new List<OrderDef>())
            list.AddChild(MakeOrderCard(order, her: false, lockedToday: done));
    }

    private void RebuildTabs()
    {
        if (tabs == null)
            return;
        foreach (var child in tabs.GetChildren())
            child.QueueFree();
        tabs.AddChild(MakeTab(Data.SelfTab, "self"));
        tabs.AddChild(MakeTab(Data.HerTab, "her"));
        tabs.AddChild(MakeTab(Data.ReceiptTab, "receipts"));
    }

    private Button MakeTab(string title, string id)
    {
        bool active = tab == id;
        var btn = new Button
        {
            Text = title,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 48),
        };
        var normal = new StyleBoxFlat { BgColor = active ? HeaderYellow : Paper };
        normal.SetCornerRadiusAll(14);
        var hover = new StyleBoxFlat { BgColor = active ? HeaderYellow.Lightened(0.08f) : new Color(0.99f, 0.96f, 0.90f) };
        hover.SetCornerRadiusAll(14);
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", hover);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeFontSizeOverride("font_size", 20);
        btn.AddThemeColorOverride("font_color", InkDark);
        btn.Pressed += () =>
        {
            tab = id;
            Rebuild();
        };
        return btn;
    }

    private Control MakeOrderCard(OrderDef order, bool her, bool lockedToday = false)
    {
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        var style = new StyleBoxFlat { BgColor = Paper };
        style.SetCornerRadiusAll(16);
        style.ShadowColor = new Color(0.18f, 0.12f, 0.04f, 0.10f);
        style.ShadowSize = 6;
        style.ShadowOffset = new Vector2(0, 2);
        style.ContentMarginLeft = 20;
        style.ContentMarginRight = 20;
        style.ContentMarginTop = 16;
        style.ContentMarginBottom = 16;
        card.AddThemeStyleboxOverride("panel", style);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 6);
        card.AddChild(col);

        col.AddChild(MakeLabel($"{order.Name}    ¥{order.Price}", 26, InkDark));
        col.AddChild(MakeLabel(order.Shop, 18, InkGrey));
        var blurb = MakeLabel(order.Blurb, 20, InkGrey);
        blurb.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(blurb);

        string action = her
            ? "悄悄点给她"
            : lockedToday
                ? "今日已点过"
                : order.Energy > 0 ? $"点一份 · 精力 +{order.Energy}" : "点一份";
        var btn = new Button
        {
            Text = action,
            Disabled = lockedToday,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(0, 46),
        };
        var btnStyle = new StyleBoxFlat { BgColor = lockedToday ? new Color(0.86f, 0.82f, 0.72f) : HeaderYellow };
        btnStyle.SetCornerRadiusAll(12);
        btn.AddThemeStyleboxOverride("normal", btnStyle);
        btn.AddThemeStyleboxOverride("hover", btnStyle);
        btn.AddThemeStyleboxOverride("pressed", btnStyle);
        btn.AddThemeStyleboxOverride("disabled", btnStyle);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeFontSizeOverride("font_size", 20);
        btn.AddThemeColorOverride("font_color", InkDark);
        btn.AddThemeColorOverride("font_disabled_color", InkGrey);
        var captured = order;
        btn.Pressed += () =>
        {
            string msg = her ? OrderHer(captured) : OrderSelf(captured);
            Toast(FirstLine(msg));
        };
        col.AddChild(btn);
        return card;
    }

    private Control MakeHintCard(string text)
    {
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var style = new StyleBoxFlat { BgColor = Paper };
        style.SetCornerRadiusAll(16);
        style.ContentMarginLeft = 22;
        style.ContentMarginRight = 22;
        style.ContentMarginTop = 20;
        style.ContentMarginBottom = 20;
        card.AddThemeStyleboxOverride("panel", style);
        var label = MakeLabel(text, 22, InkGrey);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        card.AddChild(label);
        return card;
    }

    private void BuildReceiptList()
    {
        var receipts = TakeoutLedger.Receipts;
        if (receipts.Count == 0)
        {
            list.AddChild(MakeHintCard(Data.EmptyReceipts));
            return;
        }
        for (int i = receipts.Count - 1; i >= 0; i--)
        {
            var rec = receipts[i];
            var btn = new Button
            {
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 108),
            };
            var normal = new StyleBoxFlat { BgColor = Paper };
            normal.SetCornerRadiusAll(14);
            btn.AddThemeStyleboxOverride("normal", normal);
            btn.AddThemeStyleboxOverride("hover", normal);
            btn.AddThemeStyleboxOverride("pressed", normal);
            btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            var captured = rec;
            btn.Pressed += () => OpenReceipt(captured);
            list.AddChild(btn);

            var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            col.OffsetLeft = 20;
            col.OffsetRight = -20;
            col.OffsetTop = 14;
            col.AddThemeConstantOverride("separation", 4);
            btn.AddChild(col);
            string who = rec.Kind == "her" ? "给她" : "给自己";
            col.AddChild(MakeLabel($"{rec.Name}  ·  {who}", 24, InkDark));
            col.AddChild(MakeLabel($"{rec.Shop}    ¥{rec.Price}", 18, InkGrey));
            col.AddChild(MakeLabel(rec.Day, 16, InkGrey));
        }
    }

    private void BuildReceiptLayer()
    {
        receiptLayer = new Control { MouseFilter = MouseFilterEnum.Stop, Visible = false };
        receiptLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(receiptLayer);

        var dim = new ColorRect
        {
            Color = new Color(0.12f, 0.08f, 0.04f, 0.45f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                AcceptEvent();
                CloseReceipt();
            }
        };
        receiptLayer.AddChild(dim);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        receiptLayer.AddChild(center);

        var paper = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(560, 0),
        };
        var style = new StyleBoxFlat { BgColor = new Color(0.99f, 0.97f, 0.92f) };
        style.SetCornerRadiusAll(8);
        style.SetBorderWidthAll(1);
        style.BorderColor = new Color(0.72f, 0.62f, 0.42f, 0.55f);
        style.ShadowColor = new Color(0.10f, 0.06f, 0.02f, 0.28f);
        style.ShadowSize = 12;
        style.ShadowOffset = new Vector2(0, 6);
        style.ContentMarginLeft = 28;
        style.ContentMarginRight = 28;
        style.ContentMarginTop = 26;
        style.ContentMarginBottom = 26;
        paper.AddThemeStyleboxOverride("panel", style);
        center.AddChild(paper);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 12);
        col.CustomMinimumSize = new Vector2(504, 0);
        paper.AddChild(col);

        var stamp = MakeLabel("外卖小票", 18, InkGrey);
        stamp.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(stamp);

        receiptTitle = MakeLabel("", 30, InkDark);
        receiptTitle.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(receiptTitle);

        receiptMeta = MakeLabel("", 18, InkGrey);
        receiptMeta.HorizontalAlignment = HorizontalAlignment.Center;
        receiptMeta.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(receiptMeta);

        var rule = new ColorRect
        {
            Color = new Color(0.62f, 0.52f, 0.34f, 0.35f),
            CustomMinimumSize = new Vector2(0, 1),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        col.AddChild(rule);

        receiptBody = MakeLabel("", 22, InkDark);
        receiptBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        receiptBody.CustomMinimumSize = new Vector2(504, 0);
        col.AddChild(receiptBody);

        receiptNote = MakeLabel("", 20, InkGrey);
        receiptNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        receiptNote.CustomMinimumSize = new Vector2(504, 0);
        col.AddChild(receiptNote);

        receiptReaction = MakeLabel("", 20, new Color(0.52f, 0.32f, 0.18f));
        receiptReaction.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        receiptReaction.CustomMinimumSize = new Vector2(504, 0);
        col.AddChild(receiptReaction);

        var close = new Button
        {
            Text = "收起小票",
            CustomMinimumSize = new Vector2(0, 46),
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        var closeStyle = new StyleBoxFlat { BgColor = HeaderYellow };
        closeStyle.SetCornerRadiusAll(12);
        close.AddThemeStyleboxOverride("normal", closeStyle);
        close.AddThemeStyleboxOverride("hover", closeStyle);
        close.AddThemeStyleboxOverride("pressed", closeStyle);
        close.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        close.AddThemeFontSizeOverride("font_size", 20);
        close.AddThemeColorOverride("font_color", InkDark);
        close.Pressed += CloseReceipt;
        col.AddChild(close);
    }

    private string OrderSelf(OrderDef order)
    {
        int before = TakeoutLedger.Receipts.Count;
        string msg = TakeoutLedger.PlaceSelf(GameManager.Instance, order);
        Rebuild();
        if (TakeoutLedger.Receipts.Count > before && TakeoutLedger.Latest != null)
            OpenReceipt(TakeoutLedger.Latest);
        return msg;
    }

    private string OrderHer(OrderDef order)
    {
        int before = TakeoutLedger.Receipts.Count;
        string msg = TakeoutLedger.PlaceHer(GameManager.Instance, order);
        Rebuild();
        if (TakeoutLedger.Receipts.Count > before && TakeoutLedger.Latest != null)
            OpenReceipt(TakeoutLedger.Latest);
        return msg;
    }

    private void OpenReceipt(TakeoutLedger.Receipt rec)
    {
        if (rec == null || receiptLayer == null)
            return;
        receiptTitle.Text = rec.Name;
        string who = rec.Kind == "her" ? "悄悄给她点" : "给自己点夜宵";
        receiptMeta.Text = $"{rec.Shop}\n{who}  ·  ¥{rec.Price}  ·  {rec.Day}";
        receiptBody.Text = rec.Body ?? "";
        receiptNote.Text = string.IsNullOrEmpty(rec.Note) ? "" : $"备注：{rec.Note}";
        receiptNote.Visible = !string.IsNullOrEmpty(rec.Note);
        receiptReaction.Text = rec.Reaction ?? "";
        receiptReaction.Visible = !string.IsNullOrEmpty(rec.Reaction);
        receiptLayer.Visible = true;
        receiptLayer.MoveToFront();
    }

    private void CloseReceipt()
    {
        if (receiptLayer != null)
            receiptLayer.Visible = false;
        if (tab != "receipts")
            tab = "receipts";
        Rebuild();
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var label = new Label
        {
            Text = text,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static string FirstLine(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        int n = text.IndexOf('\n');
        return n < 0 ? text : text.Substring(0, n);
    }
}

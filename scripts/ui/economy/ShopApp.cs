using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 晚风小卖部：分类货架、余额、已有/装备标记、购买确认与送礼。
/// </summary>
public partial class ShopAppPage : PhoneAppPage
{
    private string category = "gift";
    private VBoxContainer list;
    private Label walletLabel;
    private Label feedback;
    private HBoxContainer tabs;
    private Control confirmLayer;
    private string pendingBuyId = "";
    private string pendingGiftId = "";
    private bool compact;
    private Action requestRefresh;
    private bool phoneChrome = true;
    private bool standalone;

    public static void Show(Control host)
    {
        var tree = host?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;
        if (tree.Root.GetNodeOrNull("ShopLayer") != null)
            return;
        var canvas = new CanvasLayer { Name = "ShopLayer", Layer = 80 };
        tree.Root.AddChild(canvas);
        var layer = JobsAppPage.MakeLayer(canvas, "ShopLayerBody");
        var page = new ShopAppPage { compact = false, phoneChrome = false, standalone = true };
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        page.OffsetLeft = -500;
        page.OffsetRight = 500;
        page.OffsetTop = -340;
        page.OffsetBottom = 340;
        layer.AddChild(page);
        page.BuildStandalone(() => canvas.QueueFree());
    }

    public static void FillPhoneBody(Control bodyHost, Action refresh = null)
    {
        foreach (var c in bodyHost.GetChildren())
            (c as Node)?.QueueFree();
        var page = new ShopAppPage { compact = true, phoneChrome = true, requestRefresh = refresh };
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        bodyHost.AddChild(page);
        page.BuildPhone();
    }

    private bool built;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        if (!standalone)
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        if (!built && !standalone)
            BuildPhone();
    }

    public override void OnShown() => Rebuild();

    public override bool GoBack()
    {
        if (confirmLayer != null && GodotObject.IsInstanceValid(confirmLayer))
        {
            confirmLayer.QueueFree();
            confirmLayer = null;
            return true;
        }
        return false;
    }

    private void BuildPhone()
    {
        if (built)
            return;
        built = true;
        var bg = new ColorRect { Color = new Color(0.97f, 0.94f, 0.88f), MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);
        var (_, box, _) = MakeHeader(new Color(0.72f, 0.42f, 0.28f));
        AddBackAndTitle(box, PhoneData.App("shop")?.Name ?? EconomyData.Shop.ShopName, Colors.White);
        var body = new Control { MouseFilter = MouseFilterEnum.Ignore };
        body.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        body.OffsetTop = 100;
        AddChild(body);
        BuildContent(body, onClose: null);
        Rebuild();
    }

    private void BuildStandalone(Action onClose)
    {
        if (built)
            return;
        built = true;
        MouseFilter = MouseFilterEnum.Stop;
        var shell = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        shell.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        shell.AddThemeStyleboxOverride("panel", PaperUi.Panel(PaperUi.Paper, 14, 1, 8));
        AddChild(shell);
        BuildContent(shell, onClose);
        Rebuild();
    }

    private void BuildContent(Control host, Action onClose)
    {
        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 8);
        if (host is PanelContainer)
            host.AddChild(UiKit.WrapMargin(outer, 16, 12, 16, 12));
        else
        {
            var wrap = UiKit.WrapMargin(outer, 18, 10, 18, 10);
            wrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            host.AddChild(wrap);
        }

        if (!phoneChrome)
            outer.AddChild(MakeLabel(EconomyData.Shop.ShopName, 24, PaperUi.Ink));
        walletLabel = MakeLabel("", compact ? 16 : 18, PaperUi.InkSoft);
        outer.AddChild(walletLabel);
        outer.AddChild(MakeLabel(EconomyData.Shop.ShopBlurb, compact ? 13 : 14, PaperUi.Muted));

        tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 6);
        outer.AddChild(tabs);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, phoneChrome ? 420 : 260),
        };
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        outer.AddChild(scroll);
        list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(list);

        feedback = MakeLabel("", compact ? 15 : 16, PaperUi.Ink);
        feedback.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        feedback.CustomMinimumSize = new Vector2(0, 44);
        outer.AddChild(feedback);

        if (onClose != null)
        {
            var close = new Button { Text = "合上" };
            PaperUi.StylePrimaryButton(close, 18);
            close.Pressed += () => onClose();
            outer.AddChild(close);
        }
    }

    private void Rebuild()
    {
        var gm = GameManager.Instance;
        Cultivate.EnsureDay(gm);
        Economy.EnsureWallet(gm);
        if (walletLabel != null)
            walletLabel.Text = $"{Economy.CurrencyName}  {Economy.LivingAllowance}    已购 {Economy.ShopOwnedCount()} / {Economy.ShopTotalCount()}";

        if (tabs != null)
        {
            foreach (var c in tabs.GetChildren())
                c.QueueFree();
            foreach (var cat in EconomyData.Shop.Categories ?? new List<EconomyData.ShopCategory>())
            {
                var btn = new Button { Text = cat.Name, CustomMinimumSize = new Vector2(0, 36) };
                PaperUi.StyleDrawerRow(btn, compact ? 14 : 16, active: cat.Id == category);
                var id = cat.Id;
                btn.Pressed += () =>
                {
                    category = id;
                    Rebuild();
                };
                tabs.AddChild(btn);
            }
        }

        if (list == null)
            return;
        foreach (var c in list.GetChildren())
            c.QueueFree();

        foreach (var item in EconomyData.Shop.Items ?? new List<EconomyData.ShopItem>())
        {
            if (item.Category != category)
                continue;
            list.AddChild(MakeItemCard(item));
        }
    }

    private Control MakeItemCard(EconomyData.ShopItem item)
    {
        bool open = Economy.ItemOpen(item);
        bool owned = Economy.Owns(item.Id);
        bool equipped = item.Category == "wallpaper" && Economy.EquippedWallpaperId == item.Id;

        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        card.AddThemeStyleboxOverride("panel", PaperUi.DrawerRow(owned));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        card.AddChild(row);

        if (!string.IsNullOrEmpty(item.Icon) && ResourceLoader.Exists(item.Icon))
        {
            var icon = new TextureRect
            {
                Texture = GD.Load<Texture2D>(item.Icon),
                CustomMinimumSize = new Vector2(64, 64),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore,
                Modulate = open ? Colors.White : new Color(0.25f, 0.22f, 0.18f, 0.55f),
            };
            row.AddChild(icon);
        }

        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 4);
        row.AddChild(col);

        string badge = !open ? "未进货" : equipped ? "装备中" : owned ? "已有" : $"{item.Price}";
        col.AddChild(MakeLabel($"{item.Name}  ·  {badge}", compact ? 16 : 18, PaperUi.Ink));
        col.AddChild(MakeLabel(open ? item.Blurb : "再往前走走，货架上才会出现。", compact ? 13 : 14, PaperUi.Muted));

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 8);
        col.AddChild(actions);

        if (!owned)
        {
            var buy = new Button { Text = open ? "购买" : "还没进货", Disabled = !open };
            PaperUi.StylePrimaryButton(buy, compact ? 14 : 16);
            var id = item.Id;
            buy.Pressed += () => AskBuy(id);
            actions.AddChild(buy);
        }
        else
        {
            if (item.Category == "wallpaper")
            {
                var eq = new Button { Text = equipped ? "跟随故事" : "换上" };
                PaperUi.StyleDrawerRow(eq, compact ? 14 : 15, equipped);
                var id = item.Id;
                eq.Pressed += () =>
                {
                    string msg = equipped
                        ? Economy.EquipWallpaper(GameManager.Instance, "")
                        : Economy.EquipWallpaper(GameManager.Instance, id);
                    Note(msg);
                    Rebuild();
                };
                actions.AddChild(eq);
            }
            if (item.Category == "gift")
            {
                var gift = new Button { Text = "送出" };
                PaperUi.StyleDrawerRow(gift, compact ? 14 : 15);
                var id = item.Id;
                gift.Pressed += () => AskGift(id);
                actions.AddChild(gift);
            }
            if (item.Category == "card")
            {
                actions.AddChild(MakeLabel("已进冷场牌库", compact ? 13 : 14, PaperUi.InkSoft));
            }
            if (item.Category == "desk" || item.Category == "gift")
            {
                var desk = new Button { Text = "去书桌看看" };
                PaperUi.StyleGhostButton(desk, compact ? 13 : 14);
                desk.Pressed += () =>
                {
                    var host = GetTree()?.CurrentScene as Control ?? this;
                    DeskShowcase.Show(host);
                };
                actions.AddChild(desk);
            }
        }
        return card;
    }

    private void AskBuy(string itemId)
    {
        var item = EconomyData.Item(itemId);
        if (item == null)
            return;
        pendingBuyId = itemId;
        ShowConfirm(
            $"买下「{item.Name}」？",
            $"{Economy.CurrencyName} {item.Price}。现在有 {Economy.LivingAllowance}。",
            () =>
            {
                string msg = Economy.Buy(GameManager.Instance, pendingBuyId);
                Note(msg);
                Rebuild();
                requestRefresh?.Invoke();
            });
    }

    private void AskGift(string giftId)
    {
        pendingGiftId = giftId;
        var item = EconomyData.Item(giftId);
        ShowRecipientPicker(item?.Name ?? giftId);
    }

    private void ShowRecipientPicker(string giftName)
    {
        ClearConfirm();
        confirmLayer = new ColorRect
        {
            Color = new Color(0.06f, 0.05f, 0.04f, 0.55f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        confirmLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(confirmLayer);

        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", PaperUi.Panel());
        panel.AnchorLeft = 0.5f; panel.AnchorRight = 0.5f;
        panel.AnchorTop = 0.5f; panel.AnchorBottom = 0.5f;
        panel.OffsetLeft = -220; panel.OffsetRight = 220;
        panel.OffsetTop = -210; panel.OffsetBottom = 210;
        confirmLayer.AddChild(panel);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        panel.AddChild(col);
        col.AddChild(MakeLabel($"把「{giftName}」送给谁", 20, PaperUi.Ink));

        foreach (var who in EconomyData.Gifts.Recipients ?? new List<EconomyData.GiftRecipient>())
        {
            bool open = EconomyData.StoryGateChapter() >= who.FromChapter;
            bool gifted = Economy.HasGifted(pendingGiftId, who.Id);
            var btn = new Button
            {
                Text = !open ? $"{who.Name}（还没到时候）" : gifted ? $"{who.Name} · 送过" : who.Name,
                Disabled = !open,
                Alignment = HorizontalAlignment.Left,
            };
            PaperUi.StyleDrawerRow(btn, 16);
            var rid = who.Id;
            btn.Pressed += () =>
            {
                string msg = Economy.GiveGift(GameManager.Instance, pendingGiftId, rid);
                ClearConfirm();
                Note(msg);
                Rebuild();
            };
            col.AddChild(btn);
        }

        var cancel = new Button { Text = "先不送" };
        PaperUi.StyleGhostButton(cancel, 16);
        cancel.Pressed += ClearConfirm;
        col.AddChild(cancel);
    }

    private void ShowConfirm(string title, string body, Action onOk)
    {
        ClearConfirm();
        confirmLayer = new ColorRect
        {
            Color = new Color(0.06f, 0.05f, 0.04f, 0.55f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        confirmLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(confirmLayer);

        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", PaperUi.Panel());
        panel.AnchorLeft = 0.5f; panel.AnchorRight = 0.5f;
        panel.AnchorTop = 0.5f; panel.AnchorBottom = 0.5f;
        panel.OffsetLeft = -240; panel.OffsetRight = 240;
        panel.OffsetTop = -108; panel.OffsetBottom = 108;
        confirmLayer.AddChild(panel);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        panel.AddChild(col);
        col.AddChild(MakeLabel(title, 22, PaperUi.Ink));
        col.AddChild(MakeLabel(body, 16, PaperUi.InkSoft));

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 12);
        col.AddChild(row);
        var ok = new Button { Text = "买下" };
        PaperUi.StylePrimaryButton(ok, 16);
        ok.Pressed += () =>
        {
            ClearConfirm();
            onOk?.Invoke();
        };
        var no = new Button { Text = "再看看" };
        PaperUi.StyleGhostButton(no, 16);
        no.Pressed += ClearConfirm;
        row.AddChild(ok);
        row.AddChild(no);
    }

    private void ClearConfirm()
    {
        if (confirmLayer != null && GodotObject.IsInstanceValid(confirmLayer))
            confirmLayer.QueueFree();
        confirmLayer = null;
    }

    private void Note(string msg)
    {
        if (feedback != null)
            feedback.Text = msg;
        Toast(msg);
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        l.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        l.AddThemeColorOverride("font_color", color);
        return l;
    }
}

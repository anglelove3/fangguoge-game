using Godot;
using System;

/// <summary>
/// 自由活动日随身小包：用零花钱买东西、自用，或送给江晚萤。
/// 购买、自用和送礼都会写入生活账本，送礼另记恋爱纪念日历。
/// </summary>
public partial class CityShopInventoryPanel : Control
{
    public const string LayerName = "CityShopLayer";

    private Action onClosed;
    private VBoxContainer listColumn;
    private Label moneyLabel;
    private Label bagLabel;
    private Label reactionLabel;

    public static void Show(Control host, Action closed = null)
    {
        var tree = host?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;
        var existing = tree.Root.GetNodeOrNull(LayerName);
        if (existing != null)
        {
            tree.Root.RemoveChild(existing);
            existing.Free();
        }
        CityFreeDayState.EnsureInited();
        var canvas = new CanvasLayer { Name = LayerName, Layer = 94 };
        tree.Root.AddChild(canvas);
        var panel = new CityShopInventoryPanel { onClosed = closed };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        canvas.AddChild(panel);
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.58f }, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        card.AddThemeStyleboxOverride("panel", PaperUi.TravelNote(18));
        card.AnchorLeft = 0.5f;
        card.AnchorRight = 0.5f;
        card.AnchorTop = 0.5f;
        card.AnchorBottom = 0.5f;
        card.OffsetLeft = -520;
        card.OffsetRight = 520;
        card.OffsetTop = -420;
        card.OffsetBottom = 420;
        AddChild(card);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 10);
        card.AddChild(col);

        col.AddChild(MakeLabel(FreeDayShopData.Shop.Title + " / " + FreeDayShopData.Shop.Subtitle, 30, PaperUi.Ink, true));
        moneyLabel = MakeLabel("", 20, PaperUi.Accent, true);
        col.AddChild(moneyLabel);
        bagLabel = MakeLabel("", 18, PaperUi.InkSoft, false);
        col.AddChild(bagLabel);
        reactionLabel = MakeLabel("买下来可以自己用，也可以送给江晚萤。", 18, PaperUi.Muted, false);
        col.AddChild(reactionLabel);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 520), SizeFlagsVertical = SizeFlags.ExpandFill };
        col.AddChild(scroll);
        listColumn = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        listColumn.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(listColumn);

        var close = new Button { Text = "收起小包" };
        PaperUi.StyleGhostButton(close, 18);
        close.Pressed += Close;
        col.AddChild(close);

        Rebuild();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel")
            || (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape))
        {
            GetViewport().SetInputAsHandled();
            Close();
        }
    }

    public void DebugBuyAndGift(string itemId)
    {
        CityFreeDayState.BuyItem(itemId);
        var gifted = CityFreeDayState.GiftItem(itemId);
        Rebuild();
        reactionLabel.Text = gifted.Message;
    }

    private void Rebuild()
    {
        CityFreeDayState.EnsureInited();
        moneyLabel.Text = $"零花钱 ¥{CityFreeDayState.Money}";
        bagLabel.Text = "包里：" + CityFreeDayState.PocketSummary();
        foreach (var child in listColumn.GetChildren())
            child.QueueFree();

        foreach (var item in FreeDayShopData.Shop.Items)
        {
            var captured = item;
            int have = CityFreeDayState.PocketCount(item.Id);
            var row = new VBoxContainer { CustomMinimumSize = new Vector2(0, 92) };
            row.AddThemeConstantOverride("separation", 6);
            var title = MakeLabel($"{item.Name}  ¥{item.Price}    {item.Hint}    持有 {have}", 20, PaperUi.Ink, false);
            title.CustomMinimumSize = new Vector2(0, 28);
            row.AddChild(title);

            var buttons = new HBoxContainer();
            buttons.AddThemeConstantOverride("separation", 8);
            var buy = new Button { Text = "买下", CustomMinimumSize = new Vector2(120, 42) };
            PaperUi.StylePrimaryButton(buy, 16);
            buy.Disabled = CityFreeDayState.Money < item.Price;
            buy.Pressed += () =>
            {
                var result = CityFreeDayState.BuyItem(captured.Id);
                reactionLabel.Text = result.Message;
                Rebuild();
            };
            buttons.AddChild(buy);

            if (item.Kind == "self")
            {
                var use = new Button { Text = "自己用", CustomMinimumSize = new Vector2(120, 42) };
                PaperUi.StyleGhostButton(use, 16);
                use.Disabled = have <= 0;
                use.Pressed += () =>
                {
                    var result = CityFreeDayState.UseItem(captured.Id);
                    reactionLabel.Text = result.Message;
                    Rebuild();
                };
                buttons.AddChild(use);
            }
            else
            {
                var gift = new Button { Text = "送给江晚萤", CustomMinimumSize = new Vector2(160, 42) };
                PaperUi.StyleGhostButton(gift, 16);
                gift.Disabled = have <= 0;
                gift.Pressed += () =>
                {
                    var result = CityFreeDayState.GiftItem(captured.Id);
                    reactionLabel.Text = result.Message;
                    Rebuild();
                };
                buttons.AddChild(gift);
            }
            row.AddChild(buttons);
            listColumn.AddChild(row);
        }
    }

    private void Close()
    {
        var cb = onClosed;
        GetParent()?.QueueFree();
        cb?.Invoke();
    }

    private static Label MakeLabel(string text, int size, Color color, bool center)
    {
        var label = new Label
        {
            Text = text ?? "",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}

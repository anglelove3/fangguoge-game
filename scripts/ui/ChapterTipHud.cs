using Godot;

/// <summary>
/// 章内右上角常驻「？」提示：玩家自己点开，不在进章或标题卡上自动弹出。
/// </summary>
public partial class ChapterTipHud : Control
{
    private Button tipButton;
    private PanelContainer card;
    private bool open;

    public static void Attach(ChapterBase host)
    {
        if (host == null)
            return;
        Node layer = host.GetNodeOrNull<CanvasLayer>("HudLayer");
        layer ??= host;
        if (layer.GetNodeOrNull<ChapterTipHud>("ChapterTipHud") != null)
            return;
        var hud = new ChapterTipHud { Name = "ChapterTipHud" };
        layer.AddChild(hud);
        hud.Build();
    }

    public static void SetVisibleGlobal(bool visible)
    {
        var tree = Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;
        foreach (var node in tree.Root.FindChildren("ChapterTipHud", "", true, false))
        {
            if (node is CanvasItem ci)
                ci.Visible = visible;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!open)
            return;
        if (@event.IsActionPressed("ui_cancel") || @event.IsActionPressed("game_menu"))
        {
            CloseCard();
            GetViewport().SetInputAsHandled();
        }
    }

    private void Build()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        tipButton = new Button
        {
            Name = "TipButton",
            Text = "?",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = "操作提示",
        };
        tipButton.AnchorLeft = 1f;
        tipButton.AnchorRight = 1f;
        tipButton.AnchorTop = 0f;
        tipButton.AnchorBottom = 0f;
        tipButton.OffsetLeft = -78;
        tipButton.OffsetRight = -24;
        tipButton.OffsetTop = 22;
        tipButton.OffsetBottom = 74;
        StyleTipButton(tipButton);
        tipButton.Pressed += ToggleCard;
        AddChild(tipButton);
        DialogueManager.RegisterPriorityControl(tipButton);
        UiSounds.Wire(tipButton);

        card = new PanelContainer
        {
            Name = "TipCard",
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
        };
        card.AddThemeStyleboxOverride("panel", CardStyle());
        card.CustomMinimumSize = new Vector2(400, 0);
        card.AnchorLeft = 1f;
        card.AnchorRight = 1f;
        card.AnchorTop = 0f;
        card.AnchorBottom = 0f;
        card.OffsetLeft = -424;
        card.OffsetRight = -24;
        card.OffsetTop = 84;
        card.OffsetBottom = 292;
        AddChild(card);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        card.AddChild(col);

        var title = new Label
        {
            Text = "这一页怎么走",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        title.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(18));
        title.AddThemeColorOverride("font_color", PaperUi.Ink);
        col.AddChild(title);

        var body = new Label
        {
            Text = "角落可以点。\n左上角有章目标。\n手机在背包里。\nCtrl 快进，Tab 自动播放。\nS 跳过已读，H 回想。\n再点问号或按 Esc 收起。",
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(368, 0),
        };
        body.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(16));
        body.AddThemeColorOverride("font_color", PaperUi.InkSoft);
        col.AddChild(body);

        DialogueManager.RegisterPriorityControl(card);
    }

    public override void _ExitTree()
    {
        if (tipButton != null)
            DialogueManager.UnregisterPriorityControl(tipButton);
        if (card != null)
            DialogueManager.UnregisterPriorityControl(card);
    }

    private void ToggleCard()
    {
        if (open)
            CloseCard();
        else
            OpenCard();
    }

    private void OpenCard()
    {
        open = true;
        card.Visible = true;
        card.Modulate = new Color(1, 1, 1, 0);
        var tw = CreateTween();
        tw.TweenProperty(card, "modulate:a", 1f, 0.16f);
    }

    private void CloseCard()
    {
        open = false;
        if (card != null)
            card.Visible = false;
    }

    private static void StyleTipButton(Button btn)
    {
        btn.AddThemeFontSizeOverride("font_size", 26);
        btn.AddThemeColorOverride("font_color", new Color(0.28f, 0.18f, 0.10f));
        btn.AddThemeColorOverride("font_hover_color", new Color(0.18f, 0.10f, 0.05f));
        btn.AddThemeStyleboxOverride("normal", TipStyle(new Color(0.96f, 0.92f, 0.82f, 0.88f)));
        btn.AddThemeStyleboxOverride("hover", TipStyle(new Color(1f, 0.96f, 0.88f, 0.96f)));
        btn.AddThemeStyleboxOverride("pressed", TipStyle(new Color(0.88f, 0.78f, 0.62f, 0.96f)));
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
    }

    private static StyleBoxFlat TipStyle(Color bg)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = new Color(0.48f, 0.34f, 0.20f, 0.50f),
            ShadowColor = new Color(0.10f, 0.05f, 0.02f, 0.28f),
            ShadowSize = 6,
            ShadowOffset = new Vector2(0, 2),
        };
        sb.SetBorderWidthAll(1);
        sb.SetCornerRadiusAll(22);
        return sb;
    }

    private static StyleBoxFlat CardStyle()
    {
        var sb = new StyleBoxFlat
        {
            BgColor = new Color(0.97f, 0.94f, 0.87f, 0.96f),
            BorderColor = new Color(0.50f, 0.36f, 0.20f, 0.55f),
            ShadowColor = new Color(0.10f, 0.05f, 0.02f, 0.30f),
            ShadowSize = 12,
            ShadowOffset = new Vector2(0, 4),
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 12,
            ContentMarginBottom = 14,
        };
        sb.SetBorderWidthAll(1);
        sb.SetCornerRadiusAll(12);
        return sb;
    }
}

using Godot;

/// <summary>
/// 全游戏纸感 UI 配方（v1.30）：对齐主菜单手账——暖纸、细描边、轻阴影、少发光。
/// 冷场 / 旅行 / 确认框 / 二级抽屉共用。
/// </summary>
public static class PaperUi
{
    public static readonly Color Ink = new(0.24f, 0.16f, 0.10f);
    public static readonly Color InkSoft = new(0.42f, 0.32f, 0.22f);
    public static readonly Color Muted = new(0.52f, 0.42f, 0.32f);
    public static readonly Color Paper = new(0.965f, 0.935f, 0.865f, 0.985f);
    public static readonly Color PaperDeep = new(0.94f, 0.90f, 0.82f, 0.96f);
    public static readonly Color Border = new(0.48f, 0.34f, 0.20f, 0.55f);
    public static readonly Color Accent = new(0.72f, 0.42f, 0.28f);
    public static readonly Color Dim = new(0.06f, 0.045f, 0.035f, 0.62f);

    public static readonly Color TravelPaper = new(0.97f, 0.94f, 0.86f, 0.99f);
    public static readonly Color TravelTint = new(0.90f, 0.78f, 0.55f, 0.18f);
    public static readonly Color TableFelt = new(0.93f, 0.89f, 0.80f, 0.94f);
    public static readonly Color TableEdge = new(0.42f, 0.30f, 0.18f, 0.55f);

    // 冷场：空槽 / 威胁色（暖纸家族，不再深紫白字）
    public static readonly Color SlotEmpty = new(0.94f, 0.90f, 0.82f, 0.72f);
    public static readonly Color SlotThreat = new(0.90f, 0.72f, 0.58f, 0.92f);
    public static readonly Color EnemyNormal = new(0.88f, 0.82f, 0.74f);
    public static readonly Color EnemyRusher = new(0.86f, 0.68f, 0.58f);
    public static readonly Color EnemyBoss = new(0.78f, 0.70f, 0.62f);

    public static StyleBoxFlat Panel(Color? bg = null, int radius = 16, int border = 1, int shadow = 10)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg ?? Paper,
            BorderColor = Border,
            ShadowColor = new Color(0.10f, 0.05f, 0.02f, 0.28f),
            ShadowSize = shadow,
            ShadowOffset = new Vector2(0, 5),
        };
        sb.SetBorderWidthAll(border);
        sb.SetCornerRadiusAll(radius);
        sb.ContentMarginLeft = 28;
        sb.ContentMarginRight = 28;
        sb.ContentMarginTop = 22;
        sb.ContentMarginBottom = 22;
        return sb;
    }

    public static StyleBoxFlat TableBoard()
    {
        var sb = Panel(TableFelt, 18, 2, 8);
        sb.BorderColor = TableEdge;
        sb.ContentMarginLeft = 0;
        sb.ContentMarginRight = 0;
        sb.ContentMarginTop = 0;
        sb.ContentMarginBottom = 0;
        return sb;
    }

    public static StyleBoxFlat TravelNote(int radius = 14)
    {
        var sb = Panel(TravelPaper, radius, 1, 12);
        sb.BorderColor = new Color(0.50f, 0.36f, 0.22f, 0.48f);
        return sb;
    }

    /// <summary>二级抽屉外壳（玩法 / 时光机 / 留声机 / 跳章）</summary>
    public static StyleBoxFlat Drawer(int radius = 16)
    {
        var sb = Panel(Paper, radius, 1, 14);
        sb.BorderColor = new Color(0.50f, 0.36f, 0.22f, 0.50f);
        return sb;
    }

    public static StyleBoxFlat DrawerRow(bool active = false)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = active
                ? new Color(0.94f, 0.86f, 0.68f, 0.92f)
                : new Color(0.96f, 0.92f, 0.84f, 0.72f),
            BorderColor = active
                ? new Color(0.48f, 0.32f, 0.14f, 0.55f)
                : new Color(0.48f, 0.34f, 0.20f, 0.28f),
        };
        sb.SetCornerRadiusAll(10);
        sb.SetBorderWidthAll(1);
        sb.ContentMarginLeft = sb.ContentMarginRight = 16;
        sb.ContentMarginTop = sb.ContentMarginBottom = 10;
        return sb;
    }

    public static void StyleDrawerRow(Button btn, int fontSize = 22, bool active = false)
    {
        btn.FocusMode = Control.FocusModeEnum.None;
        btn.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        btn.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(fontSize));
        btn.AddThemeColorOverride("font_color", Ink);
        btn.AddThemeColorOverride("font_hover_color", new Color(0.16f, 0.10f, 0.05f));
        btn.AddThemeColorOverride("font_disabled_color", new Color(0.55f, 0.48f, 0.40f, 0.75f));
        var idle = DrawerRow(active);
        var hover = DrawerRow(true);
        btn.AddThemeStyleboxOverride("normal", idle);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", DrawerRow(true));
        btn.AddThemeStyleboxOverride("disabled", ButtonFill(new Color(0.90f, 0.86f, 0.78f, 0.45f), 0));
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        UiSounds.Wire(btn);
    }

    public static void StylePrimaryButton(Button btn, int fontSize = 22)
    {
        btn.FocusMode = Control.FocusModeEnum.None;
        btn.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        btn.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(fontSize));
        btn.AddThemeColorOverride("font_color", new Color(0.22f, 0.13f, 0.07f));
        btn.AddThemeColorOverride("font_hover_color", new Color(0.14f, 0.08f, 0.04f));
        btn.AddThemeColorOverride("font_disabled_color", new Color(0.48f, 0.40f, 0.32f, 0.88f));
        btn.AddThemeStyleboxOverride("normal", ButtonFill(new Color(0.90f, 0.74f, 0.52f), 8));
        btn.AddThemeStyleboxOverride("hover", ButtonFill(new Color(0.96f, 0.84f, 0.64f), 10));
        btn.AddThemeStyleboxOverride("pressed", ButtonFill(new Color(0.76f, 0.58f, 0.36f), 3));
        var disabled = ButtonFill(new Color(0.88f, 0.84f, 0.78f, 0.92f), 0);
        disabled.SetBorderWidthAll(1);
        disabled.BorderColor = new Color(0.48f, 0.34f, 0.20f, 0.28f);
        btn.AddThemeStyleboxOverride("disabled", disabled);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        UiSounds.Wire(btn);
    }

    /// <summary>冷场插话四选一：比普通行动卡更暖、描边更醒目。</summary>
    public static void StyleInterruptButton(Button btn, bool skip = false)
    {
        var fill = skip
            ? new Color(0.93f, 0.89f, 0.82f, 0.92f)
            : new Color(0.97f, 0.86f, 0.58f, 0.98f);
        StyleCardButton(btn, fill, selected: !skip);
        btn.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(17));
        btn.AddThemeColorOverride("font_color", Ink);
        btn.AddThemeColorOverride("font_hover_color", new Color(0.16f, 0.10f, 0.05f));
    }

    public static void StyleGhostButton(Button btn, int fontSize = 17)
    {
        btn.FocusMode = Control.FocusModeEnum.None;
        btn.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        btn.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(fontSize));
        btn.AddThemeColorOverride("font_color", new Color(0.42f, 0.30f, 0.18f, 0.92f));
        btn.AddThemeColorOverride("font_hover_color", Ink);
        var idle = ButtonFill(new Color(0.96f, 0.92f, 0.84f, 0.55f), 0);
        idle.SetBorderWidthAll(1);
        idle.BorderColor = new Color(0.48f, 0.34f, 0.20f, 0.35f);
        var hover = ButtonFill(new Color(0.97f, 0.93f, 0.84f, 0.85f), 4);
        hover.SetBorderWidthAll(1);
        hover.BorderColor = Border;
        btn.AddThemeStyleboxOverride("normal", idle);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", ButtonFill(new Color(0.88f, 0.80f, 0.68f), 0));
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        UiSounds.Wire(btn);
    }

    public static StyleBoxFlat ButtonFill(Color bg, int shadow)
    {
        var sb = new StyleBoxFlat { BgColor = bg };
        sb.SetCornerRadiusAll(12);
        sb.SetBorderWidthAll(1);
        sb.BorderColor = new Color(0.36f, 0.24f, 0.12f, 0.45f);
        sb.ShadowColor = new Color(0.16f, 0.09f, 0.04f, 0.32f);
        sb.ShadowSize = shadow;
        sb.ShadowOffset = new Vector2(0, 3);
        sb.ContentMarginLeft = sb.ContentMarginRight = 22;
        sb.ContentMarginTop = sb.ContentMarginBottom = 12;
        return sb;
    }

    public static StyleBoxFlat CardFace(Color fill, bool selected)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = selected ? new Color(0.96f, 0.84f, 0.58f) : fill,
            BorderColor = selected ? new Color(0.48f, 0.32f, 0.14f) : new Color(0.42f, 0.30f, 0.18f, 0.40f),
        };
        sb.SetCornerRadiusAll(12);
        sb.SetBorderWidthAll(selected ? 3 : 1);
        if (selected)
        {
            sb.ShadowColor = new Color(0.45f, 0.28f, 0.10f, 0.28f);
            sb.ShadowSize = 8;
            sb.ShadowOffset = new Vector2(0, 3);
        }
        return sb;
    }

    /// <summary>空槽：淡台呢 + 虚边感（细描边、半透明）</summary>
    public static StyleBoxFlat EmptySlot()
    {
        var sb = new StyleBoxFlat
        {
            BgColor = SlotEmpty,
            BorderColor = new Color(0.48f, 0.36f, 0.22f, 0.32f),
        };
        sb.SetCornerRadiusAll(12);
        sb.SetBorderWidthAll(1);
        return sb;
    }

    public static void StyleCardButton(Button btn, Color fill, bool selected)
    {
        var style = CardFace(fill, selected);
        btn.AddThemeStyleboxOverride("normal", style);
        btn.AddThemeStyleboxOverride("hover", style);
        btn.AddThemeStyleboxOverride("pressed", style);
        btn.AddThemeStyleboxOverride("disabled", style);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeColorOverride("font_color", Ink);
        btn.AddThemeColorOverride("font_disabled_color", InkSoft);
        btn.AddThemeColorOverride("font_hover_color", Ink);
    }

    public static void StyleEmptySlot(Button btn)
    {
        var style = EmptySlot();
        btn.AddThemeStyleboxOverride("normal", style);
        btn.AddThemeStyleboxOverride("hover", style);
        btn.AddThemeStyleboxOverride("pressed", style);
        btn.AddThemeStyleboxOverride("disabled", style);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeColorOverride("font_color", Muted);
        btn.AddThemeColorOverride("font_disabled_color", Muted);
        btn.AddThemeColorOverride("font_hover_color", InkSoft);
    }

    public static Color EnemyFill(string kind, string name = "")
    {
        if (kind == "boss" || name == "冷场王")
            return EnemyBoss;
        if (kind == "rusher")
            return EnemyRusher;
        return EnemyNormal;
    }

    public static Color SourceFill(string source) => source switch
    {
        "memory" => new Color(0.90f, 0.80f, 0.64f),
        "pickup" => new Color(0.74f, 0.82f, 0.68f),
        "menu" => new Color(0.93f, 0.84f, 0.58f),
        _ => new Color(0.86f, 0.80f, 0.72f),
    };

    /// <summary>章内演出 / 纸笺局：锁对白输入并藏角落背包/返回（引用计数，可叠层）。</summary>
    public static void LockPlayOverlay()
    {
        DialogueManager.Instance?.SetUiSuppressed(true);
        DialogueManager.Instance?.SetCornerHudHidden(true);
    }

    /// <summary>与 LockPlayOverlay 成对；顺序与藏角一致，避免叠层错乱。</summary>
    public static void UnlockPlayOverlay()
    {
        DialogueManager.Instance?.SetCornerHudHidden(false);
        DialogueManager.Instance?.SetUiSuppressed(false);
    }

    /// <summary>玩法眉题：纸笺局 / 公路 等气质标签，不硬改视觉家族。</summary>
    public static Label MakePlayEyebrow(string text)
    {
        var l = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        l.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(14));
        l.AddThemeColorOverride("font_color", Muted);
        return l;
    }

    /// <summary>同框等进度条：暖纸底 + 暖填</summary>
    public static void StyleProgressBar(ProgressBar bar)
    {
        StyleHpBar(bar, threat: false);
    }

    /// <summary>冷场卡槽细命条；平时偏淡，受击再亮一下。</summary>
    public static void StyleHpBar(ProgressBar bar, bool threat)
    {
        var bg = new StyleBoxFlat
        {
            BgColor = new Color(0.90f, 0.84f, 0.74f, 0.38f),
        };
        bg.SetCornerRadiusAll(4);
        bg.SetBorderWidthAll(0);
        var fill = new StyleBoxFlat
        {
            BgColor = threat
                ? new Color(0.78f, 0.42f, 0.30f, 0.72f)
                : new Color(0.72f, 0.52f, 0.32f, 0.70f),
        };
        fill.SetCornerRadiusAll(4);
        bar.AddThemeStyleboxOverride("background", bg);
        bar.AddThemeStyleboxOverride("fill", fill);
        bar.Modulate = new Color(1f, 1f, 1f, 0.55f);
    }
}

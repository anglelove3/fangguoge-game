using Godot;

/// <summary>
/// 成就页：主菜单 / 回忆入口。水彩卡片网格，点亮的写名字，没点亮的写出还差什么。
/// 解锁仍走 AchievementToast。
/// </summary>
public static class AchievementsScreen
{
    public static void Show(Control host)
    {
        if (host.GetNodeOrNull<Control>("AchievementsLayer") != null)
            return;
        var gm = GameManager.Instance;
        if (gm != null)
            Achievements.SyncSilent(gm);

        var layer = new Control { Name = "AchievementsLayer", MouseFilter = Control.MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(new EscDismiss());
        host.AddChild(layer);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.72f }, MouseFilter = Control.MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
                layer.QueueFree();
        };

        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", PaperUi.Drawer(14));
        panel.AnchorLeft = 0.5f; panel.AnchorRight = 0.5f;
        panel.AnchorTop = 0.5f; panel.AnchorBottom = 0.5f;
        panel.OffsetLeft = -720; panel.OffsetRight = 720;
        panel.OffsetTop = -430; panel.OffsetBottom = 430;
        layer.AddChild(panel);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        panel.AddChild(col);
        col.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        int lit = gm?.AchievementCount ?? 0;
        var title = new Label
        {
            Text = $"成就  ·  {lit} / {Achievements.All.Count}",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        title.AddThemeFontSizeOverride("font_size", 32);
        title.AddThemeColorOverride("font_color", PaperUi.Ink);
        col.AddChild(title);

        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        col.AddChild(scroll);

        var grid = new GridContainer
        {
            Columns = 3,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 12);
        scroll.AddChild(grid);

        foreach (var def in Achievements.All)
        {
            bool on = gm?.HasAchievement(def.Id) == true;
            grid.AddChild(MakeCard(def, on));
        }

        var close = new Button { Text = "合上", FocusMode = Control.FocusModeEnum.All, CustomMinimumSize = new Vector2(0, 44) };
        PaperUi.StyleDrawerRow(close, 20, false);
        close.Pressed += layer.QueueFree;
        col.AddChild(close);
    }

    private static Control MakeCard(Achievements.Def def, bool on)
    {
        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(430, 118),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        var fill = on ? new Color(0.96f, 0.91f, 0.78f, 0.96f) : new Color(0.90f, 0.86f, 0.78f, 0.90f);
        var style = PaperUi.Panel(fill, 14, 1, 4);
        style.ContentMarginLeft = 12;
        style.ContentMarginRight = 12;
        style.ContentMarginTop = 10;
        style.ContentMarginBottom = 10;
        card.AddThemeStyleboxOverride("panel", style);

        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 12);
        card.AddChild(row);

        var badge = new Panel
        {
            CustomMinimumSize = new Vector2(54, 54),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var badgeStyle = PaperUi.Panel(on ? new Color(0.86f, 0.64f, 0.32f, 0.95f) : new Color(0.72f, 0.66f, 0.56f, 0.70f), 27, 1, 2);
        badgeStyle.ContentMarginLeft = badgeStyle.ContentMarginRight = 0;
        badgeStyle.ContentMarginTop = badgeStyle.ContentMarginBottom = 0;
        badge.AddThemeStyleboxOverride("panel", badgeStyle);
        var mark = new Label
        {
            Text = on ? "印" : "·",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        mark.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        mark.AddThemeFontSizeOverride("font_size", on ? 22 : 28);
        mark.AddThemeColorOverride("font_color", on ? new Color(0.28f, 0.16f, 0.08f) : PaperUi.Muted);
        badge.AddChild(mark);
        row.AddChild(badge);

        var textCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        textCol.AddThemeConstantOverride("separation", 4);
        row.AddChild(textCol);

        var name = new Label
        {
            Text = on ? def.Name : "还没点亮",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        name.AddThemeFontSizeOverride("font_size", 20);
        name.AddThemeColorOverride("font_color", on ? PaperUi.Ink : PaperUi.Muted);
        textCol.AddChild(name);

        var desc = new Label
        {
            Text = def.Desc,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        desc.AddThemeFontSizeOverride("font_size", 15);
        desc.AddThemeColorOverride("font_color", on ? PaperUi.InkSoft : PaperUi.Muted);
        textCol.AddChild(desc);
        return card;
    }
}

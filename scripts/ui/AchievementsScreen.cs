using Godot;

/// <summary>
/// 成就页：主菜单 / 回忆入口。点亮的写名字，没点亮的写出还差什么。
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
        panel.OffsetLeft = -440; panel.OffsetRight = 440;
        panel.OffsetTop = -400; panel.OffsetBottom = 400;
        layer.AddChild(panel);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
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
        var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(list);

        foreach (var def in Achievements.All)
        {
            bool on = gm?.HasAchievement(def.Id) == true;
            var row = new Label
            {
                Text = on ? $"✓ 《{def.Name}》  {def.Desc}" : $"· 还没点亮  ·  {def.Desc}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            row.AddThemeFontSizeOverride("font_size", 20);
            row.AddThemeColorOverride("font_color", on ? PaperUi.Ink : PaperUi.Muted);
            list.AddChild(row);
        }

        var close = new Button { Text = "合上", FocusMode = Control.FocusModeEnum.All, CustomMinimumSize = new Vector2(0, 44) };
        PaperUi.StyleDrawerRow(close, 20, false);
        close.Pressed += layer.QueueFree;
        col.AddChild(close);
    }
}

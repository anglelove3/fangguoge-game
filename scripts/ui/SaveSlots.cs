using Godot;
using System;

/// <summary>
/// 手动存档槽面板（主菜单打开）：3 个槽，每槽能看存的是哪一章、什么时候存的。
/// 读槽后接着弹章节选择（和"继续游戏"一个走法）；存入已占用的槽先二次确认。
/// </summary>
public static class SaveSlots
{
    public static void ShowPanel(Control host)
    {
        var layer = new Control { Name = "SaveSlotsPanel", MouseFilter = Control.MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(layer);
        layer.Draw += () => layer.DrawRect(layer.GetRect(), new Color(0.04f, 0.05f, 0.08f, 0.72f));
        layer.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
                layer.QueueFree();
        };

        var panel = new Panel { MouseFilter = Control.MouseFilterEnum.Stop };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.11f, 0.14f, 0.96f),
            BorderColor = new Color(0.90f, 0.80f, 0.55f, 0.5f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
        };
        style.SetCornerRadiusAll(14);
        style.ContentMarginLeft = 26; style.ContentMarginRight = 26;
        style.ContentMarginTop = 20; style.ContentMarginBottom = 20;
        panel.AddThemeStyleboxOverride("panel", style);
        layer.AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        panel.OffsetLeft = -330; panel.OffsetRight = 330;
        panel.OffsetTop = -190; panel.OffsetBottom = 190;

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 12);
        col.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        panel.AddChild(col);

        var title = new Label
        {
            Text = DataStore.Text("slots.title"),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        title.AddThemeFontSizeOverride("font_size", 28);
        title.AddThemeColorOverride("font_color", new Color(0.95f, 0.93f, 0.85f));
        col.AddChild(title);

        var gm = GameManager.Instance;
        for (int slot = 1; slot <= 3; slot++)
        {
            int s = slot;
            var (chapter, when) = gm.SlotInfo(s);
            bool has = chapter >= 0;

            var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 14);
            col.AddChild(row);

            string chapterName = chapter >= 99 ? "已通关" : ChapterJump.DisplayName(Math.Max(0, chapter));
            var info = new Label
            {
                Text = has ? $"槽 {s} · {chapterName} · {when}" : $"槽 {s} · {DataStore.Text("slots.empty")}",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                VerticalAlignment = VerticalAlignment.Center,
            };
            info.AddThemeFontSizeOverride("font_size", 22);
            info.AddThemeColorOverride("font_color", has
                ? new Color(0.92f, 0.88f, 0.78f)
                : new Color(0.55f, 0.55f, 0.58f, 0.8f));
            row.AddChild(info);

            if (has)
            {
                var load = MakeBtn(DataStore.Text("slots.load"));
                load.Pressed += () =>
                {
                    layer.QueueFree();
                    if (gm.LoadSlot(s))
                    {
                        int furthest = gm.FurthestChapter;
                        ChapterJump.ShowPanel(host, furthest >= 99 ? 99 : furthest);
                    }
                };
                row.AddChild(load);
            }

            var save = MakeBtn(DataStore.Text("slots.save"));
            save.Pressed += () =>
            {
                if (gm.HasSlot(s))
                {
                    ConfirmHost.Ask("slots.overwrite_title", "slots.overwrite_body", () =>
                    {
                        gm.SaveToSlot(s);
                        layer.QueueFree();
                    });
                }
                else
                {
                    gm.SaveToSlot(s);
                    layer.QueueFree();
                    DialogueManager.Instance?.ShowMetaToast(DataStore.Text("slots.title"), $"已存入槽 {s}");
                }
            };
            row.AddChild(save);
        }

        UiSounds.WireAll(layer);
    }

    private static Button MakeBtn(string text)
    {
        var btn = new Button
        {
            Text = text,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(96, 46),
        };
        btn.AddThemeFontSizeOverride("font_size", 21);
        btn.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.06f) });
        btn.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = new Color(0.90f, 0.80f, 0.55f, 0.18f) });
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        return btn;
    }
}

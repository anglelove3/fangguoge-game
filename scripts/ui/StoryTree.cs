using Godot;

/// <summary>
/// 剧情树：主菜单 / 回忆里打开。列出故事顺序里的章、四种后来，
/// 已走过的可直接跳章重玩。
/// </summary>
public static class StoryTree
{
    public static void Show(Control host)
    {
        if (host.GetNodeOrNull<Control>("StoryTreeLayer") != null)
            return;

        var gm = GameManager.Instance;
        int reached = gm == null ? 0 : (gm.Cleared || gm.FurthestChapter >= 99 ? 99 : gm.FurthestChapter);

        var layer = new Control { Name = "StoryTreeLayer", MouseFilter = Control.MouseFilterEnum.Stop };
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
        panel.OffsetLeft = -420; panel.OffsetRight = 420;
        panel.OffsetTop = -400; panel.OffsetBottom = 400;
        layer.AddChild(panel);

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        panel.AddChild(col);
        col.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var title = MakeLabel("剧情树", 32, PaperUi.Ink, true);
        col.AddChild(title);
        col.AddChild(MakeLabel("走过的章可以再进去。四种后来，走到过的会亮起来。", 18, PaperUi.Muted, true));

        var scroll = new ScrollContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        scroll.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        col.AddChild(scroll);

        var list = new VBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        list.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(list);

        foreach (int chapter in ChapterJump.StoryOrder)
        {
            bool unlocked = ChapterJump.IsUnlocked(chapter, reached);
            bool done = gm != null && (gm.HasChoice($"growth_done_{chapter}") || gm.HasSeenPage($"walked_{chapter}"));
            string tag = ChapterJump.ComponentTag(chapter);
            string suffix = string.IsNullOrEmpty(tag) ? "" : $" · 〔{tag}〕";
            string state = !unlocked ? "还没走到" : done ? "已走完" : "可再走一遍";
            var btn = new Button
            {
                Text = $"{(done ? "✓ " : unlocked ? "· " : "  ")}{ChapterJump.DisplayName(chapter)}{suffix}  ·  {state}",
                Alignment = HorizontalAlignment.Left,
                FocusMode = Control.FocusModeEnum.All,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 42),
                Disabled = !unlocked,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            PaperUi.StyleDrawerRow(btn, 20, done);
            if (unlocked)
            {
                int pick = chapter;
                btn.Pressed += () =>
                {
                    layer.QueueFree();
                    GameManager.Instance.ChangeSceneWithTransition(ChapterJump.ScenePath(pick));
                };
            }
            list.AddChild(btn);
        }

        list.AddChild(MakeLabel("后来", 22, PaperUi.Ink, false));
        string[] endingNames = { "晴天", "南风", "寄居蟹", "开始懂了" };
        for (int i = 1; i <= 4; i++)
        {
            bool seen = gm?.HasChoice($"ending_seen_{i}") == true;
            var row = MakeLabel(seen ? $"✓ 《{endingNames[i - 1]}》 · 走到过" : $"· 《{endingNames[i - 1]}》 · 还没走到",
                20, seen ? PaperUi.Ink : PaperUi.Muted, false);
            list.AddChild(row);
        }

        var close = new Button
        {
            Text = "合上剧情树",
            FocusMode = Control.FocusModeEnum.All,
            CustomMinimumSize = new Vector2(0, 44),
        };
        PaperUi.StyleDrawerRow(close, 20, false);
        close.Pressed += layer.QueueFree;
        col.AddChild(close);
    }

    private static Label MakeLabel(string text, int size, Color color, bool center)
    {
        var l = new Label
        {
            Text = text,
            HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }
}

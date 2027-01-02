using Godot;

/// <summary>
/// 剧情树：主菜单 / 回忆里打开。水彩章节节点图，走过的可跳章重玩，
/// 末尾分出四种后来。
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
        panel.OffsetLeft = -760; panel.OffsetRight = 760;
        panel.OffsetTop = -430; panel.OffsetBottom = 430;
        layer.AddChild(panel);

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 10);
        panel.AddChild(col);
        col.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        col.AddChild(MakeLabel("剧情树", 32, PaperUi.Ink, true));
        col.AddChild(MakeLabel("走过的章可以再进去。四种后来，走到过的会亮起来。", 18, PaperUi.Muted, true));
        var timelineBtn = new Button { Text = "时间线与分叉树", FocusMode = Control.FocusModeEnum.All, CustomMinimumSize = new Vector2(0, 40) };
        PaperUi.StyleDrawerRow(timelineBtn, 18, false);
        timelineBtn.Pressed += () => { layer.QueueFree(); TimelineTreeOverlay.Show(host); };
        col.AddChild(timelineBtn);

        var scroll = new ScrollContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        scroll.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Auto;
        scroll.VerticalScrollMode = ScrollContainer.ScrollMode.Auto;
        col.AddChild(scroll);

        var board = new Control
        {
            CustomMinimumSize = new Vector2(1480, 620),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        scroll.AddChild(board);

        int cols = 6;
        float nodeW = 210f;
        float nodeH = 78f;
        float gapX = 28f;
        float gapY = 36f;
        float originX = 24f;
        float originY = 18f;

        Vector2 NodePos(int index)
        {
            int row = index / cols;
            int colIdx = index % cols;
            if (row % 2 == 1)
                colIdx = cols - 1 - colIdx;
            return new Vector2(originX + colIdx * (nodeW + gapX), originY + row * (nodeH + gapY));
        }

        var lineLayer = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        lineLayer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        board.AddChild(lineLayer);

        int count = ChapterJump.StoryOrder.Length;
        for (int i = 0; i < count; i++)
        {
            int chapter = ChapterJump.StoryOrder[i];
            bool unlocked = ChapterJump.IsUnlocked(chapter, reached);
            bool done = gm != null && (gm.HasChoice($"growth_done_{chapter}") || gm.HasSeenPage($"walked_{chapter}"));
            var pos = NodePos(i);
            if (i > 0)
            {
                var prev = NodePos(i - 1);
                lineLayer.AddChild(MakeConnector(prev + new Vector2(nodeW * 0.5f, nodeH), pos + new Vector2(nodeW * 0.5f, 0), unlocked));
            }

            var btn = MakeNodeButton(ChapterJump.DisplayName(chapter), ChapterJump.ComponentTag(chapter), unlocked, done);
            btn.Position = pos;
            btn.Size = new Vector2(nodeW, nodeH);
            if (unlocked)
            {
                int pick = chapter;
                btn.Pressed += () =>
                {
                    layer.QueueFree();
                    GameManager.Instance.ChangeSceneWithTransition(ChapterJump.ScenePath(pick));
                };
            }
            board.AddChild(btn);
        }

        float endingY = originY + ((count + cols - 1) / cols) * (nodeH + gapY) + 18f;
        board.AddChild(MakeLabelAt("后来", 22, PaperUi.Ink, new Vector2(originX, endingY)));
        string[] endingNames = { "晴天", "南风", "寄居蟹", "开始懂了" };
        string[] endingThumbs =
        {
            "res://assets/art/gallery_thumbs/ending_sunny.jpg",
            "res://assets/art/gallery_thumbs/ending_south.jpg",
            "res://assets/art/gallery_thumbs/ending_hermit.jpg",
            "res://assets/art/gallery_thumbs/ending_hidden.jpg",
        };
        for (int i = 0; i < 4; i++)
        {
            bool seen = gm?.HasChoice($"ending_seen_{i + 1}") == true;
            var card = MakeEndingCard(endingNames[i], endingThumbs[i], seen);
            card.Position = new Vector2(originX + i * 250f, endingY + 36f);
            board.AddChild(card);
        }
        board.CustomMinimumSize = new Vector2(1480, endingY + 180f);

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

    private static Button MakeNodeButton(string title, string tag, bool unlocked, bool done)
    {
        var btn = new Button
        {
            FocusMode = Control.FocusModeEnum.All,
            MouseDefaultCursorShape = unlocked ? Control.CursorShape.PointingHand : Control.CursorShape.Arrow,
            Disabled = !unlocked,
            ClipText = true,
        };
        string state = !unlocked ? "未走到" : done ? "已走完" : "可再走";
        btn.Text = string.IsNullOrEmpty(tag) ? $"{title}\n{state}" : $"{title}\n〔{tag}〕 · {state}";
        var fill = !unlocked
            ? new Color(0.86f, 0.82f, 0.74f, 0.88f)
            : done
                ? new Color(0.93f, 0.86f, 0.68f, 0.96f)
                : new Color(0.97f, 0.93f, 0.84f, 0.96f);
        var style = PaperUi.Panel(fill, 14, 1, 4);
        style.ContentMarginLeft = style.ContentMarginRight = 10;
        style.ContentMarginTop = style.ContentMarginBottom = 8;
        btn.AddThemeStyleboxOverride("normal", style);
        btn.AddThemeStyleboxOverride("hover", style);
        btn.AddThemeStyleboxOverride("pressed", style);
        btn.AddThemeStyleboxOverride("disabled", style);
        btn.AddThemeFontSizeOverride("font_size", 16);
        btn.AddThemeColorOverride("font_color", unlocked ? PaperUi.Ink : PaperUi.Muted);
        btn.AddThemeColorOverride("font_disabled_color", PaperUi.Muted);
        return btn;
    }

    private static Control MakeEndingCard(string name, string thumbPath, bool seen)
    {
        var card = new PanelContainer { CustomMinimumSize = new Vector2(230, 128) };
        var style = PaperUi.Panel(seen ? new Color(0.96f, 0.91f, 0.78f, 0.96f) : new Color(0.88f, 0.84f, 0.76f, 0.90f), 12, 1, 4);
        style.ContentMarginLeft = style.ContentMarginRight = 8;
        style.ContentMarginTop = style.ContentMarginBottom = 8;
        card.AddThemeStyleboxOverride("panel", style);
        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 4);
        card.AddChild(col);
        if (ResourceLoader.Exists(thumbPath))
        {
            col.AddChild(new TextureRect
            {
                Texture = GD.Load<Texture2D>(thumbPath),
                CustomMinimumSize = new Vector2(0, 72),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                Modulate = seen ? Colors.White : new Color(1, 1, 1, 0.38f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }
        col.AddChild(MakeLabel(seen ? $"《{name}》 · 走到过" : $"《{name}》 · 还没走到", 15, seen ? PaperUi.Ink : PaperUi.Muted, true));
        return card;
    }

    private static ColorRect MakeConnector(Vector2 from, Vector2 to, bool lit)
    {
        var line = new ColorRect
        {
            Color = lit ? new Color(0.72f, 0.52f, 0.28f, 0.70f) : new Color(0.62f, 0.56f, 0.46f, 0.35f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        float x = Mathf.Min(from.X, to.X);
        float y = Mathf.Min(from.Y, to.Y);
        line.Position = new Vector2(x, y);
        line.Size = new Vector2(Mathf.Max(4f, Mathf.Abs(to.X - from.X)), Mathf.Max(4f, Mathf.Abs(to.Y - from.Y)));
        return line;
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

    private static Label MakeLabelAt(string text, int size, Color color, Vector2 pos)
    {
        var l = MakeLabel(text, size, color, false);
        l.Position = pos;
        l.Size = new Vector2(200, 28);
        return l;
    }
}

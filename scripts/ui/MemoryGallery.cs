using Godot;

/// <summary>
/// 回忆画廊：把回廊静帧、四种后来、留声机、深夜的信收成一页分栏。
/// </summary>
public static class MemoryGallery
{
    public static void Show(Control host)
    {
        if (host.GetNodeOrNull<Control>("MemoryGalleryLayer") != null)
            return;

        var layer = new Control { Name = "MemoryGalleryLayer", MouseFilter = Control.MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(new EscDismiss());
        host.AddChild(layer);

        var dim = new ColorRect { Color = new Color(0.08f, 0.06f, 0.05f, 0.94f), MouseFilter = Control.MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(dim);

        var root = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.OffsetLeft = 48; root.OffsetRight = -48; root.OffsetTop = 28; root.OffsetBottom = -28;
        root.AddThemeConstantOverride("separation", 12);
        layer.AddChild(root);

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 16);
        root.AddChild(top);
        var title = new Label { Text = "回忆画廊" };
        title.AddThemeFontSizeOverride("font_size", 34);
        title.AddThemeColorOverride("font_color", new Color(0.96f, 0.90f, 0.74f));
        top.AddChild(title);
        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        top.AddChild(spacer);
        var close = new Button { Text = "✕", FocusMode = Control.FocusModeEnum.All };
        close.AddThemeFontSizeOverride("font_size", 28);
        close.AddThemeColorOverride("font_color", new Color(0.96f, 0.90f, 0.74f));
        close.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        close.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        close.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        close.Pressed += layer.QueueFree;
        top.AddChild(close);

        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 10);
        root.AddChild(tabs);

        var body = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeStyleboxOverride("panel", PaperUi.Panel(PaperUi.Paper, 12, 1, 8));
        root.AddChild(body);

        var pages = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        pages.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        body.AddChild(pages);

        Control stills = BuildStillsPage();
        Control endings = BuildEndingsPage(host);
        Control music = BuildHintPage("留声机", "九首这一路听过的曲子。点下面打开留声机试听。", () => Jukebox.Show(host));
        Control letters = BuildHintPage("深夜的信",
            SidePlay.HasLetter ? "写过的信还在。点下面再读一遍。" : "还没有写完的信。走到能写信的章节后，生活抽屉里可以写。",
            () => RainLetterGame.ShowArchive(host));
        Control memos = BuildHintPage("没发出去的青春",
            "备忘录里划掉的句子、留下的句子，还有你补上的脚注，会按走过的顺序串在一起。",
            () => MidnightMemoAppPage.ShowArchive(host));

        pages.AddChild(stills);
        pages.AddChild(endings);
        pages.AddChild(music);
        pages.AddChild(letters);
        pages.AddChild(memos);
        foreach (var page in new[] { stills, endings, music, letters, memos })
            page.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        void ShowPage(int idx)
        {
            stills.Visible = idx == 0;
            endings.Visible = idx == 1;
            music.Visible = idx == 2;
            letters.Visible = idx == 3;
            memos.Visible = idx == 4;
        }

        string[] names = { "画面", "后来", "留声机", "信", "备忘" };
        for (int i = 0; i < names.Length; i++)
        {
            int pick = i;
            var tab = new Button
            {
                Text = names[i],
                FocusMode = Control.FocusModeEnum.All,
                CustomMinimumSize = new Vector2(120, 40),
            };
            PaperUi.StyleDrawerRow(tab, 20, i == 0);
            tab.Pressed += () => ShowPage(pick);
            tabs.AddChild(tab);
        }
        ShowPage(0);
    }

    private static Control BuildStillsPage()
    {
        var wrap = new MarginContainer();
        wrap.AddThemeConstantOverride("margin_left", 16);
        wrap.AddThemeConstantOverride("margin_right", 16);
        wrap.AddThemeConstantOverride("margin_top", 12);
        wrap.AddThemeConstantOverride("margin_bottom", 12);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        wrap.AddChild(scroll);
        var grid = new GridContainer { Columns = 3 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 14);
        scroll.AddChild(grid);

        var file = DataStore.LoadJson<GalleryPanel.GalleryFile>("res://data/text/gallery.json") ?? new GalleryPanel.GalleryFile();
        var gm = GameManager.Instance;
        int reached = gm == null ? 0 : (gm.Cleared || gm.FurthestChapter >= 99 ? 99 : gm.FurthestChapter);
        foreach (var entry in file.Entries)
        {
            bool unlocked = !string.IsNullOrEmpty(entry.UnlockChoice)
                ? gm?.HasChoice(entry.UnlockChoice) == true
                : ChapterJump.IsUnlocked(entry.Chapter, reached);
            grid.AddChild(MakeStillCard(entry, unlocked));
        }
        return wrap;
    }

    private static Control MakeStillCard(GalleryPanel.GalleryEntry entry, bool unlocked)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", PaperUi.Panel(new Color(0.96f, 0.92f, 0.83f, 0.98f), 10, 1, 4));
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 6);
        card.AddChild(box);
        var tex = new TextureRect
        {
            CustomMinimumSize = new Vector2(280, 158),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        string img = !string.IsNullOrEmpty(entry.Thumb) ? entry.Thumb : entry.Bg;
        if (!string.IsNullOrEmpty(img) && ResourceLoader.Exists(img))
            tex.Texture = GD.Load<Texture2D>(img);
        if (!unlocked)
            tex.Modulate = new Color(0.28f, 0.24f, 0.22f, 0.92f);
        box.AddChild(tex);
        var name = new Label
        {
            Text = !string.IsNullOrEmpty(entry.Name) ? entry.Name : ChapterJump.DisplayName(entry.Chapter),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        name.AddThemeFontSizeOverride("font_size", 18);
        name.AddThemeColorOverride("font_color", PaperUi.Ink);
        box.AddChild(name);
        return card;
    }

    private static Control BuildEndingsPage(Control host)
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 24);
        margin.AddThemeConstantOverride("margin_right", 24);
        margin.AddThemeConstantOverride("margin_top", 20);
        margin.AddThemeConstantOverride("margin_bottom", 20);
        margin.AddChild(box);
        var gm = GameManager.Instance;
        string[] names = { "晴天", "南风", "寄居蟹", "开始懂了" };
        string[] hints =
        {
            "有一种后来，天气真的晴了。",
            "有一种后来，风还是往南吹。",
            "有一种后来，人把自己收进壳里。",
            "有一种后来，名字就叫开始懂了。",
        };
        for (int i = 1; i <= 4; i++)
        {
            bool seen = gm?.HasChoice($"ending_seen_{i}") == true;
            var lab = new Label
            {
                Text = seen ? $"✓ 《{names[i - 1]}》\n{hints[i - 1]}" : $"· 还没走到的后来\n走到之后，这里会留下名字。",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            lab.AddThemeFontSizeOverride("font_size", 22);
            lab.AddThemeColorOverride("font_color", seen ? PaperUi.Ink : PaperUi.Muted);
            box.AddChild(lab);
        }
        var scrap = new Button
        {
            Text = "做一页手账",
            FocusMode = Control.FocusModeEnum.All,
            CustomMinimumSize = new Vector2(180, 44),
        };
        PaperUi.StyleDrawerRow(scrap, 20, false);
        scrap.Pressed += () => ScrapbookOverlay.Show(host);
        box.AddChild(scrap);
        return margin;
    }

    private static Control BuildHintPage(string heading, string body, System.Action open)
    {
        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 28);
        margin.AddThemeConstantOverride("margin_right", 28);
        margin.AddThemeConstantOverride("margin_top", 28);
        margin.AddThemeConstantOverride("margin_bottom", 28);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 16);
        margin.AddChild(box);
        var h = new Label { Text = heading };
        h.AddThemeFontSizeOverride("font_size", 28);
        h.AddThemeColorOverride("font_color", PaperUi.Ink);
        box.AddChild(h);
        var p = new Label { Text = body, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        p.AddThemeFontSizeOverride("font_size", 20);
        p.AddThemeColorOverride("font_color", PaperUi.InkSoft);
        box.AddChild(p);
        var btn = new Button { Text = "打开", FocusMode = Control.FocusModeEnum.All, CustomMinimumSize = new Vector2(180, 44) };
        PaperUi.StyleDrawerRow(btn, 20, false);
        btn.Pressed += () => open();
        box.AddChild(btn);
        return margin;
    }
}

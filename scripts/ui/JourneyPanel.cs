using Godot;
using System.Collections.Generic;

/// <summary>
/// 「这一路」总览（主菜单入口）：把散在各处的账收成一页——
/// 成就墙（未解锁的也写着目标，不再是结算页才能看的空位）、成长五格、
/// 四种后来的收集、隐藏物 / 卡册 / 回廊的进度。
/// 玩家任何时候打开，都知道"我走到哪了、还差什么"。
/// </summary>
public static class JourneyPanel
{
    public static void Show(Control host)
    {
        if (host.GetNodeOrNull<Control>("JourneyLayer") != null)
            return;
        var gm = GameManager.Instance;
        if (gm == null)
            return;

        var layer = new Control { Name = "JourneyLayer", MouseFilter = Control.MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(layer);

        var dim = new ColorRect { Color = new Color(0.03f, 0.03f, 0.05f, 0.66f), MouseFilter = Control.MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
                layer.QueueFree();
        };

        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.11f, 0.14f, 0.97f),
            BorderColor = new Color(0.90f, 0.80f, 0.55f, 0.5f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            ContentMarginLeft = 30, ContentMarginRight = 30,
            ContentMarginTop = 24, ContentMarginBottom = 24,
        };
        style.SetCornerRadiusAll(14);
        panel.AddThemeStyleboxOverride("panel", style);
        panel.AnchorLeft = 0.5f; panel.AnchorRight = 0.5f;
        panel.AnchorTop = 0.5f; panel.AnchorBottom = 0.5f;
        panel.OffsetLeft = -450; panel.OffsetRight = 450;
        panel.OffsetTop = -410; panel.OffsetBottom = 410;
        layer.AddChild(panel);

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        panel.AddChild(col);

        Label Make(string text, int size, Color color, bool center = false)
        {
            var l = new Label
            {
                Text = text,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            };
            l.AddThemeFontSizeOverride("font_size", size);
            l.AddThemeColorOverride("font_color", color);
            return l;
        }

        var gold = new Color(0.95f, 0.88f, 0.68f);
        var ink = new Color(0.88f, 0.86f, 0.80f);
        var sub = new Color(0.60f, 0.62f, 0.68f, 0.9f);
        var got = new Color(0.85f, 0.78f, 0.62f);
        var locked = new Color(0.55f, 0.55f, 0.58f, 0.75f);

        col.AddChild(Make("这一路 · 走过的都算数", 28, gold, true));
        col.AddChild(Make($"这一局已经走了 {GameManager.FormatPlayTime(gm.TotalPlaySeconds)} · 成长《{gm.GrowthStageTitle}》{gm.Growth} 点", 19, sub, true));

        var scroll = new ScrollContainer { MouseFilter = Control.MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(0, 560) };
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        col.AddChild(scroll);
        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 5);
        scroll.AddChild(box);

        // ---- 成长五格 ----
        box.AddChild(Make("成长", 22, gold));
        var stage = NumericData.StageOf(gm.Growth);
        var next = NumericData.NextStage(gm.Growth);
        box.AddChild(Make($"现在是《{stage.Title}》——{stage.Perk}", 19, ink));
        box.AddChild(Make(next == null ? "已经走到最后一格了。" : $"距《{next.Title}》还差 {next.Min - gm.Growth} 点（{next.Perk}）", 19, sub));
        foreach (var s in NumericData.Data.Growth.Stages)
            box.AddChild(Make(gm.Growth >= s.Min ? $"✓ 《{s.Title}》" : $"· 《{s.Title}》（{s.Min} 点起）", 18, gm.Growth >= s.Min ? got : locked));

        // ---- 四种后来 ----
        box.AddChild(Make("走到的后来", 22, gold));
        var endings = new (EndingType Type, string Name, string Hint)[]
        {
            (EndingType.SunnyDay, "晴天", "听说，要先敢把话说出口。"),
            (EndingType.SouthWind, "南风", "有些路，是往南走出来的。"),
            (EndingType.HermitCrab, "寄居蟹", "躲起来，也是一种过法。"),
            (EndingType.NowIUnderstand, "开始懂了", "懂，从来不是算出来的。"),
        };
        foreach (var (type, name, hint) in endings)
        {
            bool seen = gm.HasChoice($"ending_seen_{(int)type}");
            box.AddChild(Make(seen ? $"· 《{name}》——你走到过这里。" : $"· 还没走到这一种后来——{hint}", 19, seen ? got : locked));
        }

        // ---- 收集 ----
        box.AddChild(Make("收集", 22, gold));
        int cards = 0;
        foreach (var key in gm.ChoiceHistory.Keys)
            if (key.StartsWith("ch18_card_"))
                cards++;
        box.AddChild(Make($"隐藏物品 · {gm.HiddenItemsFound} / {GameManager.TotalHiddenItems}", 19, ink));
        box.AddChild(Make($"冷场卡册 · {cards} / {ColdTable.CardCatalog().Count}", 19, ink));
        box.AddChild(Make($"回廊 · {GalleryUnlockedCount(gm)} / {GalleryTotalCount()} 张亮着", 19, ink));
        int stone = gm.GetChoice("tm_stone_best");
        int tug = gm.GetChoice("tm_tug_release");
        int fog = gm.GetChoice("tm_fog_count");
        if (stone >= 0 || tug > 0 || fog > 0)
            box.AddChild(Make($"时光机 · 打水漂最好 {(stone >= 0 ? stone + " 下" : "—")} · 拔河松开 {tug} 次 · 擦亮窗雾 {fog} 次", 19, ink));

        // ---- 成就墙（未解锁的把目标写出来，不藏着） ----
        box.AddChild(Make($"成就 · {gm.AchievementCount} / {Achievements.All.Count}", 22, gold));
        foreach (var def in Achievements.All)
        {
            bool has = gm.HasAchievement(def.Id);
            box.AddChild(Make(has ? $"✓ 《{def.Name}》{def.Desc}" : $"· 还没点亮——{def.Desc}", 19, has ? got : locked));
        }

        // ---- 快捷入口 ----
        var links = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        links.AddThemeConstantOverride("separation", 10);
        col.AddChild(links);
        Button Link(string text, System.Action act)
        {
            var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
            b.AddThemeFontSizeOverride("font_size", 20);
            b.AddThemeColorOverride("font_color", new Color(0.45f, 0.34f, 0.22f));
            var sb = new StyleBoxFlat { BgColor = new Color(0.93f, 0.88f, 0.74f) };
            sb.SetCornerRadiusAll(10);
            b.AddThemeStyleboxOverride("normal", sb);
            b.AddThemeStyleboxOverride("hover", sb);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.Pressed += () => { layer.QueueFree(); act(); };
            links.AddChild(b);
            return b;
        }
        Link("去回廊", () => GalleryPanel.Show(host));
        Link("时光机", () => TimeMachine.Show(host));
        Link("留声机", () => Jukebox.Show(host));
        Link("合上", () => { });
    }

    private static int GalleryTotalCount()
    {
        var file = DataStore.LoadJson<GalleryPanel.GalleryFile>("res://data/text/gallery.json");
        return file?.Entries?.Count ?? 0;
    }

    private static int GalleryUnlockedCount(GameManager gm)
    {
        var file = DataStore.LoadJson<GalleryPanel.GalleryFile>("res://data/text/gallery.json");
        if (file?.Entries == null)
            return 0;
        int reached = gm.FurthestChapter;
        int n = 0;
        foreach (var entry in file.Entries)
        {
            bool unlocked = !string.IsNullOrEmpty(entry.UnlockChoice)
                ? gm.HasChoice(entry.UnlockChoice)
                : ChapterJump.IsUnlocked(entry.Chapter, reached);
            if (unlocked)
                n++;
        }
        return n;
    }
}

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
        layer.AddChild(new EscDismiss());
        host.AddChild(layer);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.66f }, MouseFilter = Control.MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
                layer.QueueFree();
        };

        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", PaperUi.Drawer());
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
            l.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
            l.AddThemeColorOverride("font_color", color);
            return l;
        }

        var gold = PaperUi.Accent;
        var ink = PaperUi.Ink;
        var sub = PaperUi.Muted;
        var got = PaperUi.Accent;
        var locked = PaperUi.Muted;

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

        // ---- 今日一屏 + 可刷口（C2：正式不刷，练习/自由/今日可刷） ----
        box.AddChild(Make("今日与可刷口", 22, gold));
        box.AddChild(Make(Cultivate.TodayDigest(gm), 18, ink));
        box.AddChild(Make(
            "可刷 · 自由挑战补成长差额（更好评级才加）· 今日饭局可重赴旁契 · 练习桌刷卡册/连携 · 习惯与社交每日可点。" +
            "不可刷 · 剧情桌成长/好感只发一次。",
            17, sub));
        box.AddChild(Make("养成数值对照（cultivate.json · economy）", 17, sub));
        box.AddChild(Make(Cultivate.EconomySheet(), 16, ink));

        // ---- 选择回声（B1：不沉底，总览也能看见） ----
        var echoes = SoftFeedbackFx.RecentEchoLines(6);
        if (echoes.Count > 0)
        {
            box.AddChild(Make("选择回声", 22, gold));
            box.AddChild(Make("你说过的话，后来会被提起；数值不大，但方向看得见。", 17, sub));
            foreach (var (where, line) in echoes)
                box.AddChild(Make($"· {where}——{line}", 18, ink));
        }

        // ---- B2：软门结果进回顾 ----
        var gates = Cultivate.SoftGateHistory(gm);
        if (gates.Count > 0)
        {
            box.AddChild(Make("养成软门", 22, gold));
            foreach (var (title, passed, detail) in gates)
                box.AddChild(Make(passed ? $"✓ {title}——{detail}" : $"· {title}——{detail}", 18, passed ? got : locked));
        }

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

        // ---- 旅行篇：只记走路的味道，不换算成关系数值 ----
        int travelJournals = 0;
        int travelGestures = 0;
        for (int chapter = 19; chapter <= 21; chapter++)
        {
            if (gm.HasChoice($"travel_journal_{chapter}"))
                travelJournals++;
            if (gm.GetChoice($"travel_gesture_{chapter}") == 1)
                travelGestures++;
        }
        int paceMode = TravelGesturePanel.GetPaceMode(gm);
        if (travelJournals > 0 || travelGestures > 0 || paceMode >= 0)
        {
            box.AddChild(Make("旅途", 22, gold));
            if (paceMode >= 0)
                box.AddChild(Make(TravelGesturePanel.PaceSummary(paceMode), 19, got));
            if (travelGestures > 0)
                box.AddChild(Make($"路上的三个小动作 · {travelGestures} / 3", 19, ink));
            if (travelJournals > 0)
                box.AddChild(Make($"旅行手账 · {travelJournals} / 3", 19, ink));
            if (TravelScrapbook.HasAnyPage(gm))
            {
                bool opened = gm.HasChoice("travel_scrapbook_opened");
                box.AddChild(Make(opened ? "合订手账 · 翻过了" : "合订手账 · 路上收成了一本", 19, opened ? got : ink));
            }
            int pauses = 0;
            foreach (string id in new[] { "18", "19", "21" })
            {
                if (gm.GetChoice($"shared_pause_{id}") == 1)
                    pauses++;
            }
            if (pauses > 0)
                box.AddChild(Make($"同框停顿 · {pauses} 次", 19, ink));
        }

        // ---- 收集 ----
        box.AddChild(Make("收集", 22, gold));
        int cards = 0;
        foreach (var key in gm.ChoiceHistory.Keys)
            if (key.StartsWith("ch18_card_"))
                cards++;
        box.AddChild(Make($"隐藏物品 · {gm.HiddenItemsFound} / {GameManager.TotalHiddenItems}", 19, ink));
        box.AddChild(Make($"冷场卡册 · {cards} / {ColdTable.CardCatalog().Count}", 19, ink));
        if (gm.HasChoice("ch18_cold"))
        {
            var today = Time.GetDateDictFromSystem();
            string day = $"{today["year"].AsInt32():D4}{today["month"].AsInt32():D2}{today["day"].AsInt32():D2}";
            bool dailyDone = gm.HasChoice($"daily_done_{day}");
            bool dailyContract = gm.HasChoice($"daily_contract_{day}");
            string dailyStatus = dailyContract ? "双契约完成 ✓" : dailyDone ? "已赴约 · 旁契未成" : "今天还没赴约";
            box.AddChild(Make($"今日饭局 · {dailyStatus}", 19, dailyContract ? got : ink));
        }
        int combos = 0;
        foreach (var key in gm.ChoiceHistory.Keys)
            if (key.StartsWith("ch18_combo_"))
                combos++;
        int comboTotal = ColdTable.ComboCatalog().Count;
        if (comboTotal > 0)
        {
            var comboLine = new Button
            {
                Text = $"连携图鉴 · {combos} / {comboTotal}　（点开翻）",
                Flat = true,
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                Alignment = HorizontalAlignment.Left,
            };
            comboLine.AddThemeFontSizeOverride("font_size", 19);
            comboLine.AddThemeColorOverride("font_color", ink);
            comboLine.AddThemeColorOverride("font_hover_color", gold);
            comboLine.Pressed += () => ComboAtlas.Show(host);
            box.AddChild(comboLine);
        }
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

        // ---- 下一步三件事：成绩单变成向导 ----
        var nextActs = BuildNextActions(gm, host, layer);
        if (nextActs.Count > 0)
        {
            box.AddChild(Make("下一步", 22, gold));
            foreach (var (label, _) in nextActs)
                box.AddChild(Make($"→ {label}", 19, ink));
        }

        // ---- 快捷入口 ----
        var links = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        links.AddThemeConstantOverride("separation", 10);
        col.AddChild(links);
        Button Link(string text, System.Action act)
        {
            var b = new Button { Text = text };
            PaperUi.StyleGhostButton(b, 18);
            b.Pressed += () => { layer.QueueFree(); act(); };
            links.AddChild(b);
            return b;
        }
        foreach (var (label, act) in nextActs)
            Link(ShortLink(label), act);
        Link("去回廊", () => GalleryPanel.Show(host));
        Link("时光机", () => TimeMachine.Show(host));
        Link("留声机", () => Jukebox.Show(host));
        Link("合上", () => { });
    }

    private static string ShortLink(string label)
    {
        if (label.StartsWith("今日")) return "今日饭局";
        if (label.StartsWith("闲笔")) return "补闲笔";
        if (label.StartsWith("留声")) return "留声机";
        if (label.StartsWith("连携")) return "连携";
        if (label.StartsWith("冷场")) return "冷场";
        return label.Length > 6 ? label[..6] : label;
    }

    private static List<(string Label, System.Action Act)> BuildNextActions(GameManager gm, Control host, Control layer)
    {
        var list = new List<(string, System.Action)>();
        void Add(string label, System.Action act)
        {
            if (list.Count >= 3) return;
            list.Add((label, act));
        }

        // 1) 今日饭局还没打 → 合上后直开 ColdTable
        if (gm.HasChoice("ch18_cold"))
        {
            var today = Time.GetDateDictFromSystem();
            string day = $"{today["year"].AsInt32():D4}{today["month"].AsInt32():D2}{today["day"].AsInt32():D2}";
            bool dailyDone = gm.HasChoice($"daily_done_{day}");
            bool dailyContract = gm.HasChoice($"daily_contract_{day}");
            if (!dailyDone)
                Add("今日饭局（规则+旁契）还没赴", () => ColdPlay.LaunchDaily(host));
            else if (!dailyContract)
                Add("旁契未成——再坐一桌", () => ColdPlay.LaunchDaily(host));
        }

        // 旅行手势还没做完：跳到对应章
        for (int travel = 19; travel <= 21 && list.Count < 3; travel++)
        {
            if (gm.FurthestChapter < 99 && !ChapterJump.IsUnlocked(travel, gm.FurthestChapter))
                continue;
            if (gm.GetChoice($"travel_gesture_{travel}") != 1)
            {
                int pick = travel;
                Add($"旅行手势 · {ChapterJump.DisplayName(pick)}", () =>
                {
                    layer?.QueueFree();
                    GameManager.Instance?.ChangeSceneWithTransition(ChapterJump.ScenePath(pick), pick);
                });
                break;
            }
        }

        // 2) 某章闲笔未齐：按故事顺序扫（终章 17 不能用数字上限，否则漏掉 18~21）
        int furthest = gm.FurthestChapter;
        foreach (int c in ChapterJump.StoryOrder)
        {
            if (list.Count >= 3)
                break;
            if (furthest < 99 && !ChapterJump.IsUnlocked(c, furthest))
                continue;
            FlavorSpots.CountForChapter(c, gm, out int seen, out int total);
            if (total > 0 && seen < total)
            {
                int pick = c;
                Add($"闲笔未齐 · {ChapterJump.DisplayName(pick)}（{seen}/{total}）", () =>
                {
                    int max = gm.FurthestChapter >= 99 ? 99 : gm.FurthestChapter;
                    ChapterJump.ShowPanel(host, max);
                });
                break;
            }
        }

        // 3) 台球残局簿还有页没解
        if (gm.HasChoice("ch09_billiard") && list.Count < 3)
        {
            int puzzleClears = 0;
            int puzzleTotal = BilliardData.Data.Puzzles.Count;
            foreach (var puzzle in BilliardData.Data.Puzzles)
                if (gm.HasChoice($"billiard_puzzle_{puzzle.Id}"))
                    puzzleClears++;
            if (puzzleClears < puzzleTotal)
                Add($"残局簿 · 还差 {puzzleTotal - puzzleClears} 页", () =>
                {
                    if (host is MainMenu menu)
                        menu.OpenCuePuzzleBookFromOutside();
                    else
                        DialogueManager.Instance?.ShowMetaToast("残局簿",
                            "回主菜单 → 玩法 → 台球 · 残局簿，按入门到进阶慢慢解。");
                });
        }

        // 4) 留声机没听完
        int heard = 0;
        foreach (var key in gm.ChoiceHistory.Keys)
            if (key.StartsWith("jukebox_heard_"))
                heard++;
        if (heard < 9)
            Add($"留声机还差 {9 - heard} 首", () => Jukebox.Show(host));

        // 5) 连携图鉴未满 → 翻图鉴 / 直开自由挑战
        if (gm.HasChoice("ch18_cold"))
        {
            int combos = 0;
            foreach (var key in gm.ChoiceHistory.Keys)
                if (key.StartsWith("ch18_combo_"))
                    combos++;
            int need = ColdTable.ComboCatalog().Count;
            if (need > 0 && combos < need)
                Add($"连携图鉴 {combos}/{need}——再坐一桌凑味道", () => ComboAtlas.Show(host, host));
        }

        return list;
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
        int reached = gm.Cleared || gm.FurthestChapter >= 99 ? 99 : gm.FurthestChapter;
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

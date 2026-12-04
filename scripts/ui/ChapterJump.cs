using Godot;
using System;

/// <summary>
/// 章节直达（第三轮 F8：主菜单与通关结局页共用）
/// 章表浮层 + 章节场景路径解析。点哪章进哪章——演示、重玩都靠它。
/// </summary>
public static class ChapterJump
{
    /// <summary>目前开发到的最后一章。18 是插章，不占这个号。</summary>
    public const int LastChapter = 17;

    /// <summary>约会章。故事上在第十三章之后、第十四章之前，存档号单独用 18。</summary>
    public const int DateChapter = 18;

    /// <summary>章节直达和结束页用的故事顺序。19/20/21 是第十七章之后的旅行篇。</summary>
    public static readonly int[] StoryOrder =
    {
        0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 18, 14, 15, 16, 17, 19, 20, 21,
    };

    public static readonly string[] ChapterNames =
    {
        "序章 · 那首歌",
        "第一章 · 都行",
        "第二章 · 一千公里",
        "第三章 · 天平",
        "第四章 · 星月",
        "第五章 · 晚安",
        "第六章 · 最近还好吗",
        "第七章 · 来了就行",
        "第八章 · 放过自己",
        "第九章 · 三点水",
        "第十章 · 还想再见",
        "第十一章 · 置顶",
        "第十二章 · 向南",
        "第十三章 · 十里长亭",
        "第十四章 · 不算了",
        "第十五章 · 那束光",
        "第十六章 · 今天天气晴",
        "第十七章 · 后来",
    };

    /// <summary>章号 → 场景路径（0 = 序章）</summary>
    public static string ScenePath(int chapter) => chapter switch
    {
        0 => "res://scenes/chapters/prologue/prologue.tscn",
        _ => $"res://scenes/chapters/ch{chapter:00}/ch{chapter:00}.tscn",
    };

    public static string DisplayName(int chapter) => chapter switch
    {
        18 => "约会 · 只有两个人",
        19 => "旅行篇 · 去南昌",
        20 => "旅行篇 · 赣江的夜",
        21 => "旅行篇 · 潮水",
        _ => chapter >= 0 && chapter < ChapterNames.Length ? ChapterNames[chapter] : $"第 {chapter} 章",
    };

    /// <summary>继续游戏里，这个章号现在能不能选。</summary>
    public static bool IsUnlocked(int chapter, int reached)
    {
        if (reached >= 99)
            return true;
        if (chapter == DateChapter)
            return reached == DateChapter || reached >= 14;
        int progress = reached == DateChapter ? 13 : reached;
        return chapter <= progress;
    }

    /// <summary>在 host 上弹章节选择面板，点选即跳章</summary>
    public static void ShowPanel(Control host) => ShowPanel(host, LastChapter);

    /// <summary>只列出 0~maxChapter（第三轮：继续游戏里只给已玩到的章）</summary>
    public static void ShowPanel(Control host, int maxChapter)
    {
        var layer = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(layer);

        layer.Draw += () => layer.DrawRect(layer.GetRect(), new Color(0.04f, 0.05f, 0.08f, 0.72f));
        layer.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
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
        style.ContentMarginLeft = 22; style.ContentMarginRight = 22;
        style.ContentMarginTop = 18; style.ContentMarginBottom = 18;
        panel.AddThemeStyleboxOverride("panel", style);
        layer.AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        panel.OffsetLeft = -215; panel.OffsetRight = 215;
        // 面板高度随条目数走：只解锁了两三章的时候别撑出一个 600 高的大空框
        int rowCount = 0;
        foreach (int ch in StoryOrder)
            rowCount++;
        float needH = 36 + 44 + rowCount * 46 + 24;
        float halfH = Math.Min(320f, needH / 2f);
        panel.OffsetTop = -halfH; panel.OffsetBottom = halfH;

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 4);
        panel.AddChild(col);
        // 【第三轮反馈 8】必须撑满面板：以前这里没设锚点，VBox 取的是"最小尺寸"，
        // 而里面唯一的 ScrollContainer 是 ExpandFill——父节点没有高度 → 列表高度 0，
        // 面板点开只剩标题和一片空白，一章也点不到。
        col.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var title = new Label
        {
            Text = "选择章节",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        title.AddThemeFontSizeOverride("font_size", 28);
        title.AddThemeColorOverride("font_color", new Color(0.95f, 0.93f, 0.85f));
        col.AddChild(title);
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8), MouseFilter = Control.MouseFilterEnum.Ignore });

        var scroll = new ScrollContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        scroll.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        col.AddChild(scroll);

        var list = new VBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        list.AddThemeConstantOverride("separation", 2);
        scroll.AddChild(list);

        // 完成标记：故事顺序里排在"最远章"前面的，都算走完了（打 ✓）；正在的那章不打
        int furthestIdx = maxChapter >= 99 ? StoryOrder.Length : System.Array.IndexOf(StoryOrder, maxChapter);
        for (int si = 0; si < StoryOrder.Length; si++)
        {
            int chapter = StoryOrder[si];
            bool unlocked = IsUnlocked(chapter, maxChapter);
            bool done = furthestIdx >= 0 && si < furthestIdx;
            int pick = chapter;
            string progress = unlocked ? ChapterCollectHint(pick) : "";
            var btn = new Button
            {
                Text = !unlocked ? $"{DisplayName(pick)} · 还没走到"
                    : done ? $"✓ {DisplayName(pick)} · 已走完{progress}"
                    : $"{DisplayName(pick)}{progress}",
                Alignment = HorizontalAlignment.Left,
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 42),
                Disabled = !unlocked,
            };
            btn.AddThemeFontSizeOverride("font_size", 22);
            btn.AddThemeColorOverride("font_disabled_color", new Color(0.55f, 0.55f, 0.58f, 0.7f));
            btn.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.04f) });
            btn.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = new Color(0.90f, 0.80f, 0.55f, 0.16f) });
            btn.AddThemeStyleboxOverride("disabled", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.015f) });
            if (unlocked)
            {
                btn.Pressed += () =>
                {
                    layer.QueueFree();
                    GameManager.Instance.ChangeSceneWithTransition(ScenePath(pick));
                };
            }
            list.AddChild(btn);
        }
    }

    /// <summary>
    /// 选章列表上的收集小点：闲笔见过几处 / 隐藏物找到几件。
    /// 只报完成度，不剧透还剩哪一处。
    /// </summary>
    private static string ChapterCollectHint(int chapter)
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return "";

        string prefix = chapter == 0 ? "prologue" : $"ch{chapter:00}";
        // 闲笔可能拆成 ch10_dorm / ch10_lab 多份，按文件名前缀累加
        int flavorSeen = 0, flavorTotal = 0;
        using (var dir = DirAccess.Open("res://data/flavor"))
        {
            if (dir != null)
            {
                dir.ListDirBegin();
                string name;
                while ((name = dir.GetNext()) != "")
                {
                    if (dir.CurrentIsDir() || !name.EndsWith(".json"))
                        continue;
                    string stem = name[..^5]; // 去掉 .json
                    if (stem == prefix || stem.StartsWith(prefix + "_"))
                        CountFlavor(stem, ref flavorSeen, ref flavorTotal, gm);
                }
            }
        }

        int hiddenSeen = 0, hiddenTotal = 0;
        var hidden = DataStore.LoadJson<HiddenFile>("res://data/hidden_items.json");
        if (hidden?.Items != null)
            foreach (var item in hidden.Items)
                if (item.Chapter == chapter)
                {
                    hiddenTotal++;
                    if (gm.HasHiddenItem(item.Id))
                        hiddenSeen++;
                }

        var parts = new System.Collections.Generic.List<string>();
        if (flavorTotal > 0)
            parts.Add($"闲笔 {flavorSeen}/{flavorTotal}");
        if (hiddenTotal > 0)
            parts.Add($"隐藏 {hiddenSeen}/{hiddenTotal}");
        return parts.Count == 0 ? "" : " · " + string.Join(" · ", parts);
    }

    private static void CountFlavor(string key, ref int seen, ref int total, GameManager gm)
    {
        string path = $"res://data/flavor/{key}.json";
        if (!FileAccess.FileExists(path))
            return;
        var file = DataStore.LoadJson<FlavorFile>(path);
        if (file?.Spots == null)
            return;
        foreach (var spot in file.Spots)
        {
            total++;
            if (gm.HasSeenPage($"flavor_{key}_{spot.Id}"))
                seen++;
        }
    }

    private class FlavorFile
    {
        public System.Collections.Generic.List<FlavorSpot> Spots { get; set; } = new();
    }

    private class FlavorSpot
    {
        public string Id { get; set; } = "";
    }

    private class HiddenFile
    {
        public System.Collections.Generic.List<HiddenItem> Items { get; set; } = new();
    }

    private class HiddenItem
    {
        public string Id { get; set; } = "";
        public int Chapter { get; set; }
    }
}

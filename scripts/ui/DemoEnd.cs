using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// DEMO 试玩结束页（第十一轮重做）
///
/// 【原来什么样 / 为什么改】
/// 旧版一进来就把「好感度 63 / 勇气值 41 / 当前结局倾向：寄居蟹」摊在屏幕上。
/// 试玩反馈 A4 说得很直接：数字一露出来，玩家立刻开始反推"哪道题该选哪个"，
/// 二次试玩就变成刷分，情绪全没了；而且提前把结局名字报出来，等于剧透。
///
/// 【现在什么样】
/// 只显示"这一路你是怎么选的"——每处选择配一句当时的提问，
/// 没玩到的部分写一句"（这一处，你还没玩到）"，全程不出现任何数字、不提结局。
/// 要回顾哪几处、每处怎么措辞，都在 data/text/demo_review.json 里改。
/// </summary>
public partial class DemoEnd : Control
{
    // 行样式（复用，不必每行都 new 一份字体）
    private static readonly Color ChapterColor = new(1f, 0.88f, 0.65f, 0.9f);
    private static readonly Color AnswerColor = new(1f, 0.97f, 0.92f);
    private static readonly Color MissingColor = new(0.6f, 0.62f, 0.7f, 0.75f);

    public override void _Ready()
    {
        var title = GetNode<Label>("Center/VBox/Title");
        var reviewTitle = GetNode<Label>("Center/VBox/ReviewTitle");
        var hint = GetNode<Label>("Center/VBox/HintLabel");
        title.Text = DataStore.Text("demo_end.title");
        reviewTitle.Text = DataStore.Text("demo_end.review_title");
        hint.Text = DataStore.Text("demo_end.hint");

        // 章名跟 ChapterJump 走，避免结束页还写着旧章名、而且只列到第十二章。
        var sub = GetNode<Label>("Center/VBox/SubTitle");
        var names = new List<string>();
        foreach (int chapter in ChapterJump.StoryOrder)
            names.Add(ChapterJump.DisplayName(chapter));
        var lines = new List<string>();
        for (int i = 0; i < names.Count; i += 3)
        {
            int n = Math.Min(3, names.Count - i);
            lines.Add(string.Join("    ", names.GetRange(i, n)));
        }
        sub.Text = string.Join("\n", lines);

        // 本局结局的专属尾声：四种后来各有一段话，只给走到的人看（图鉴里其他后来只留名字）
        var vbox = GetNode<VBoxContainer>("Center/VBox");
        var endingNow = GameManager.Instance.GetEndingType();
        var (endingName, endingKey) = endingNow switch
        {
            EndingType.SunnyDay => ("晴天", "demo_end.epilogue_sunny"),
            EndingType.SouthWind => ("南风", "demo_end.epilogue_south"),
            EndingType.NowIUnderstand => ("开始懂了", "demo_end.epilogue_understand"),
            _ => ("寄居蟹", "demo_end.epilogue_hermit"),
        };
        shareEndingName = endingName;
        shareEpilogue = DataStore.Text(endingKey);

        // 收尾曲按结局走：晴天是暖的，南风是释然，寄居蟹回到最静的那首，开始懂了让主题曲回来
        string endBgm = endingNow switch
        {
            EndingType.SunnyDay => AudioManager.BgmWarm,
            EndingType.SouthWind => AudioManager.BgmRelease,
            EndingType.NowIUnderstand => AudioManager.BgmGym1,
            _ => AudioManager.BgmGym3,
        };
        AudioManager.Instance?.PlayBgm(endBgm, -15f, 3.0f);
        var epilogue = new Label
        {
            Text = $"—— {endingName} ——\n{DataStore.Text(endingKey)}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(1080, 0),
        };
        epilogue.AddThemeFontSizeOverride("font_size", 23);
        epilogue.AddThemeColorOverride("font_color", new Color(0.96f, 0.90f, 0.74f));
        vbox.AddChild(epilogue);
        vbox.MoveChild(epilogue, sub.GetIndex() + 1);

        // 尾声晚半拍浮出来：先看见章名，让那段话像翻到最后一页才出现
        epilogue.Modulate = new Color(1, 1, 1, 0);
        var epiTween = epilogue.CreateTween();
        epiTween.TweenInterval(0.5);
        epiTween.TweenProperty(epilogue, "modulate:a", 1f, 0.9);

        // 这一路走了多久：跟尾声一起慢慢浮出来
        if (GameManager.Instance != null)
        {
            var timeLine = new Label
            {
                Text = $"这一路，你走了 {GameManager.FormatPlayTime(GameManager.Instance.TotalPlaySeconds)}。",
                HorizontalAlignment = HorizontalAlignment.Center,
                CustomMinimumSize = new Vector2(1080, 0),
                MouseFilter = MouseFilterEnum.Ignore,
            };
            timeLine.AddThemeFontSizeOverride("font_size", 20);
            timeLine.AddThemeColorOverride("font_color", new Color(0.85f, 0.78f, 0.60f, 0.85f));
            vbox.AddChild(timeLine);
            vbox.MoveChild(timeLine, epilogue.GetIndex() + 1);
            timeLine.Modulate = new Color(1, 1, 1, 0);
            var timeTween = timeLine.CreateTween();
            timeTween.TweenInterval(0.7);
            timeTween.TweenProperty(timeLine, "modulate:a", 1f, 0.9);
        }

        // 满贯回响：成就一枚不缺的人，结算页认得出来（枚数跟着成就表走，不写死）
        if (GameManager.Instance != null && GameManager.Instance.AchievementCount >= Achievements.All.Count)
        {
            var achLine = new Label
            {
                Text = $"{Achievements.All.Count} 枚成就，一枚不缺。这一路，你是真的走完了。",
                HorizontalAlignment = HorizontalAlignment.Center,
                CustomMinimumSize = new Vector2(1080, 0),
                MouseFilter = MouseFilterEnum.Ignore,
            };
            achLine.AddThemeFontSizeOverride("font_size", 20);
            achLine.AddThemeColorOverride("font_color", new Color(0.98f, 0.88f, 0.58f, 0.95f));
            vbox.AddChild(achLine);
            vbox.MoveChild(achLine, epilogue.GetIndex() + 2);
            achLine.Modulate = new Color(1, 1, 1, 0);
            var achTween = achLine.CreateTween();
            achTween.TweenInterval(0.9);
            achTween.TweenProperty(achLine, "modulate:a", 1f, 0.9);
        }

        var box = GetNode<VBoxContainer>("Center/VBox/ReviewScroll/ReviewBox");
        BuildReview(box);

        // 第三轮：那些「没有选项的选择」——钥匙/刀/照片/前女友/河水
        BuildHiddenChoices(box);

        // 结局图鉴：只记"走到过哪一种后来"，不报数字、不写条件（不鼓励刷分，只给二周目一个念想）
        BuildEndingCollection(box);

        // 成就墙：做过的事会被记住（跨周目保留）
        BuildAchievements(box);

        // 片尾名单：故事、音乐、引擎，一页交代完
        BuildCredits(box);

        var backBtn = GetNode<Button>("Center/VBox/BackButton");
        backBtn.Pressed += OnBackPressed;
        backBtn.Text = DataStore.Text("demo_end.back");

        // 第三轮 F8：通关后可以直接挑一章重玩（替掉旧的"只能从头再来"）
        var replayBtn = new Button
        {
            Text = "回到某一章重玩",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        replayBtn.AddThemeFontSizeOverride("font_size", 22);
        replayBtn.Pressed += () => ChapterJump.ShowPanel(this, GameManager.Instance.FurthestChapter);
        backBtn.GetParent().AddChild(replayBtn);
        backBtn.GetParent().MoveChild(replayBtn, backBtn.GetIndex());

        // 「我的后来」分享卡：把这一局的结局渲成一张纸片图，存下来给玩家带走
        var shareBtn = new Button
        {
            Text = "保存「我的后来」卡片",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        shareBtn.AddThemeFontSizeOverride("font_size", 22);
        shareBtn.Pressed += ShowShareCard;
        backBtn.GetParent().AddChild(shareBtn);
        backBtn.GetParent().MoveChild(shareBtn, replayBtn.GetIndex() + 1);

        // 按钮音效
        UiSounds.WireAll(this);

        // 结束页淡入（原来一睁眼就是黑底白字，有点吓人）
        Modulate = new Color(1, 1, 1, 0);
        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 1f, 0.6);

        GD.Print("[DEMO结束] 选择回顾页已展示");
    }

    /// <summary>有"回声"的选择：当时的话，后来在微信/朋友圈里被人提起过</summary>
    private static readonly System.Collections.Generic.HashSet<string> EchoChoices = new()
    {
        "ch01_order_food", "ch03_breakup", "ch05_goodnight", "ch07_comfort",
        "ch09_billiard", "ch09_seat", "ch10_remark", "ch11_read", "ch11_busy",
        "ch12_why", "ch13_firstword", "ch15_shoulder", "ch16_final",
        "ch19_powder", "ch21_shell",
    };

    /// <summary>
    /// 按 data/text/demo_review.json 的清单，把玩家做过的选择一条一条列出来
    /// </summary>
    private void BuildReview(VBoxContainer box)
    {
        var history = GameManager.Instance.ChoiceHistory;
        var dm = DialogueManager.Instance;

        foreach (var item in DataStore.ReviewItems)
        {
            int index = history.TryGetValue(item.Choice, out var saved) ? saved : -1;
            string answer = index >= 0 && dm != null
                ? dm.GetChoiceOptionText(item.Chapter, item.GroupId, index)
                : "";
            // 回声标记：这句话后来真的被提起了——回顾时让玩家看见因果
            if (index >= 0 && EchoChoices.Contains(item.Choice) && !string.IsNullOrEmpty(answer))
                answer += "（后来，她提起过这件事）";

            // 玩到过的一处，行尾给一颗"重演这一处"：跳回那一章，已读对白自动快进，到抉择点停下重选
            Action replay = null;
            if (index >= 0)
            {
                int chapterIndex = ChapterIndexOf(item.Chapter);
                if (chapterIndex >= 0)
                {
                    string choiceId = item.Choice, chapterId = item.Chapter;
                    replay = () =>
                    {
                        GameManager.ReplayTargetChoice = choiceId;
                        GameManager.ReplayTargetChapterId = chapterId;
                        GameManager.Instance.ChangeSceneWithTransition(ChapterJump.ScenePath(chapterIndex), chapterIndex);
                    };
                }
            }

            box.AddChild(MakeRow(item.Where, item.Label, answer, replay));
        }
    }

    /// <summary>对白文件 id（prologue / ch01…）→ 章节号</summary>
    private static int ChapterIndexOf(string chapterId)
    {
        if (chapterId == "prologue")
            return 0;
        if (!string.IsNullOrEmpty(chapterId) && chapterId.StartsWith("ch")
            && int.TryParse(chapterId.Substring(2), out int n))
            return n;
        return -1;
    }

    /// <summary>成就墙：点亮的写名字，没点亮的只留一格空位</summary>
    private void BuildAchievements(VBoxContainer box)
    {
        var gm = GameManager.Instance;

        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 14) });

        var head = new Label { Text = $"这一路留下的印子 · {gm.AchievementCount} / {Achievements.All.Count}" };
        head.AddThemeFontSizeOverride("font_size", 20);
        head.AddThemeColorOverride("font_color", new Color(0.62f, 0.55f, 0.42f));
        box.AddChild(head);

        foreach (var def in Achievements.All)
        {
            bool got = gm.HasAchievement(def.Id);
            var l = new Label
            {
                Text = got ? $"· 《{def.Name}》{def.Desc}" : $"· 还没点亮——{def.Desc}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            l.AddThemeFontSizeOverride("font_size", 19);
            l.AddThemeColorOverride("font_color", got
                ? new Color(0.85f, 0.78f, 0.62f)
                : new Color(0.55f, 0.55f, 0.58f, 0.7f));
            box.AddChild(l);
        }
    }

    /// <summary>
    /// 结局页第二块：没有选项框的选择。
    /// 它们从来没让玩家点过——但玩家做过的每个动作都被记下来了。
    /// </summary>
    private void BuildHiddenChoices(VBoxContainer box)
    {
        var h = GameManager.Instance.ChoiceHistory;
        var lines = new System.Collections.Generic.List<string>();

        if (h.TryGetValue("key_taken_back", out var key))
            lines.Add(key == 1 ? "那把钥匙，你在最后一秒收了回来。" : "那把钥匙，你留在了她那边。");
        if (h.TryGetValue("heart_pulled", out var pulled))
            lines.Add(pulled >= 4 ? "四把刀，你全拔了出来。" : pulled > 0 ? $"那些刀，你拔出来了 {pulled} 把。" : "那些刀，你一把都没拔。");
        if (h.TryGetValue("qq_discovered", out var qq) && qq == 1)
            lines.Add("那张照片，是你自己翻到的。");
        if (h.TryGetValue("ex_wechat", out var ex))
            lines.Add(ex == 0 ? "她的微信，你删了。" : "她的微信，你还留着。");
        if (h.TryGetValue("river_wait", out var wait) && wait == 1)
            lines.Add("在河边，你什么都没选，只看了很久的河水。");
        if (h.TryGetValue("ch18_cold", out var cold))
        {
            lines.Add(cold == 0
                ? "冷场保卫战打了个 S。金卡上那一下，是她先笑的；她给你的备注是‘守住饭桌的人’。"
                : cold == 1
                    ? "冷场保卫战打了个 A。合照糊了一点，还在相册里；她给你的备注是‘合照别删’。"
                    : "冷场保卫战打了个 B。战报还在；她给你的备注是‘下次早布阵’。");

            var catalog = ColdTable.CardCatalog();
            int cardCount = 0;
            foreach (var card in catalog)
                if (h.ContainsKey($"ch18_card_{card.Id}"))
                    cardCount++;
            if (cardCount > 0)
                lines.Add($"冷场卡册收了 {cardCount} / {catalog.Count} 张牌。背包里能逐张翻。");
        }

        // 成长曲线（数值策划线）：每打穿一章记一个累计点，文末画成真曲线图
        var gm = GameManager.Instance;
        var curveVals = new System.Collections.Generic.List<int>();
        foreach (int ch in ChapterJump.StoryOrder)
            if (h.TryGetValue($"growth_curve_{ch}", out var gv))
                curveVals.Add(gv);

        if (lines.Count == 0 && curveVals.Count == 0)
            return;

        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 14) });

        var head = new Label { Text = "有些选择，没有选项" };
        head.AddThemeFontSizeOverride("font_size", 20);
        head.AddThemeColorOverride("font_color", new Color(0.62f, 0.55f, 0.42f));
        box.AddChild(head);

        foreach (var line in lines)
        {
            var l = new Label { Text = "· " + line, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            l.AddThemeFontSizeOverride("font_size", 19);
            l.AddThemeColorOverride("font_color", new Color(0.78f, 0.74f, 0.66f));
            box.AddChild(l);
        }

        if (curveVals.Count > 0)
        {
            var stages = NumericData.Data.Growth.Stages;
            int top = stages.Count > 0 ? stages[stages.Count - 1].Min : 170;
            foreach (int v in curveVals)
                top = System.Math.Max(top, v);
            var chart = new GrowthChart
            {
                Values = curveVals,
                MaxY = System.Math.Max(20, top),
                CustomMinimumSize = new Vector2(1080, 176),
            };
            foreach (var s in stages)
                if (s.Min > 0)
                    chart.Thresholds.Add((s.Min, s.Title));
            box.AddChild(chart);

            var next = NumericData.NextStage(gm.Growth);
            string tail = next == null
                ? "曲线走到了最后一格。"
                : $"距《{next.Title}》还差 {next.Min - gm.Growth} 点。";
            var cap = new Label
            {
                Text = $"成长曲线 · 现在是《{gm.GrowthStageTitle}》（{gm.Growth} 点）。{tail}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            cap.AddThemeFontSizeOverride("font_size", 19);
            cap.AddThemeColorOverride("font_color", new Color(0.78f, 0.74f, 0.66f));
            box.AddChild(cap);
        }
    }

    /// <summary>
    /// 结局图鉴：本局走到的结局先记进存档（跨周目累计），然后把四种后来摆出来——
    /// 走到过的写名字，没走到的只写一句"还没走到"，不提示条件、不出现任何数字。
    /// </summary>
    private void BuildEndingCollection(VBoxContainer box)
    {
        var gm = GameManager.Instance;
        var ending = gm.GetEndingType();
        gm.RecordChoice($"ending_seen_{(int)ending}", 1);

        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 14) });

        var head = new Label { Text = "走到的后来" };
        head.AddThemeFontSizeOverride("font_size", 20);
        head.AddThemeColorOverride("font_color", new Color(0.62f, 0.55f, 0.42f));
        box.AddChild(head);

        // 没走到的不报条件、不给数字（防刷分的老规矩），只留一句指向性的念想
        var entries = new (EndingType Type, string Name, string Hint)[]
        {
            (EndingType.SunnyDay, "晴天", "听说，要先敢把话说出口。"),
            (EndingType.SouthWind, "南风", "有些路，是往南走出来的。"),
            (EndingType.HermitCrab, "寄居蟹", "躲起来，也是一种过法。"),
            (EndingType.NowIUnderstand, "开始懂了", "懂，从来不是算出来的。"),
        };
        foreach (var (type, name, hint) in entries)
        {
            bool seen = gm.HasChoice($"ending_seen_{(int)type}");
            var l = new Label
            {
                Text = seen ? $"· 《{name}》——你走到过这里。" : $"· 还没走到这一种后来——{hint}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            l.AddThemeFontSizeOverride("font_size", 19);
            l.AddThemeColorOverride("font_color", seen
                ? new Color(0.85f, 0.78f, 0.62f)
                : new Color(0.55f, 0.55f, 0.58f, 0.7f));
            box.AddChild(l);
        }
    }

    /// <summary>片尾名单（文案在 ui_text 的 demo_end.credits_*）</summary>
    private void BuildCredits(VBoxContainer box)
    {
        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18) });

        var head = new Label { Text = DataStore.Text("demo_end.credits_title") };
        head.AddThemeFontSizeOverride("font_size", 20);
        head.AddThemeColorOverride("font_color", new Color(0.62f, 0.55f, 0.42f));
        box.AddChild(head);

        var body = new Label
        {
            Text = DataStore.Text("demo_end.credits_body"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        body.AddThemeFontSizeOverride("font_size", 19);
        body.AddThemeColorOverride("font_color", new Color(0.78f, 0.74f, 0.66f));
        box.AddChild(body);
    }

    /// <summary>一行回顾：左边"第几章"，右边"那处选择你答的是……"</summary>
    private Control MakeRow(string where, string question, string answer, Action onReplay = null)
    {
        // 有的选项本身就是台词（第十章那种「就是……还想再见。」），外面已经带书名号了。
        // 回顾页还要再套一层，就会印成「「……」」——两头都尖，读着像打错了。
        if (answer.Length >= 2 && answer.StartsWith("「") && answer.EndsWith("」"))
            answer = answer.Substring(1, answer.Length - 2);

        var row = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(1080, 0),
        };
        row.AddThemeConstantOverride("separation", 26);

        var chapter = new Label
        {
            Text = where,
            CustomMinimumSize = new Vector2(240, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        chapter.AddThemeFontSizeOverride("font_size", 22);
        chapter.AddThemeColorOverride("font_color", ChapterColor);
        row.AddChild(chapter);

        // 竖线，把"章节"和"内容"隔开一点
        var bar = new ColorRect
        {
            Color = new Color(1, 0.88f, 0.65f, 0.18f),
            CustomMinimumSize = new Vector2(2, 44),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        row.AddChild(bar);

        bool got = !string.IsNullOrEmpty(answer);
        var body = new Label
        {
            Text = got
                ? $"{question}\n「{answer}」"
                : $"{question}\n{DataStore.Text("demo_end.review_missing")}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        body.AddThemeFontSizeOverride("font_size", 22);
        body.AddThemeColorOverride("font_color", got ? AnswerColor : MissingColor);
        row.AddChild(body);

        if (onReplay != null)
        {
            var replayBtn = new Button
            {
                Text = "重演这一处",
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            };
            replayBtn.AddThemeFontSizeOverride("font_size", 19);
            replayBtn.AddThemeColorOverride("font_color", new Color(0.85f, 0.78f, 0.62f));
            replayBtn.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.05f) });
            replayBtn.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = new Color(0.90f, 0.80f, 0.55f, 0.18f) });
            replayBtn.Pressed += () => onReplay();
            row.AddChild(replayBtn);
        }

        // 一条条浮上来（和选项面板同一股"发牌"味道）
        row.Modulate = new Color(1, 1, 1, 0);
        var tween = row.CreateTween();
        tween.TweenProperty(row, "modulate:a", 1f, 0.35);

        return row;
    }

    private string shareEndingName = "";
    private string shareEpilogue = "";

    /// <summary>
    /// 分享卡：纸片浮层（结局 + 尾声第一句 + 这一局的印记），截它那一小块存成图。
    /// </summary>
    private void ShowShareCard()
    {
        var gm = GameManager.Instance;

        var layer = new Control { Name = "ShareCardLayer", MouseFilter = MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(layer);

        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.55f), MouseFilter = MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        layer.AddChild(dim);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        layer.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(880, 520) };
        // 入场：一张纸轻轻落下来（先淡入 + 从 96% 弹到原尺寸，再截图）；减弱动效时直接摆好
        if (GameSettings.Instance?.ReduceMotion == true)
        {
            card.Modulate = Colors.White;
            card.Scale = Vector2.One;
        }
        else
        {
            card.Modulate = new Color(1, 1, 1, 0);
            card.Scale = new Vector2(0.96f, 0.96f);
            card.PivotOffset = new Vector2(440, 260);
            var cardTween = card.CreateTween().SetParallel(true);
            cardTween.TweenProperty(card, "modulate:a", 1f, 0.32);
            cardTween.TweenProperty(card, "scale", Vector2.One, 0.38)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
        var paper = new StyleBoxFlat { BgColor = new Color(0.96f, 0.92f, 0.83f) };
        paper.SetCornerRadiusAll(18);
        // 成长反哺到卡面上：《很懂了》纸纹边，《开始懂了》金边——走得越远，卡越像样
        int shareStage = gm?.GrowthStage ?? 0;
        if (shareStage >= 4)
        {
            paper.BorderColor = new Color(0.85f, 0.66f, 0.25f, 0.95f);
            paper.SetBorderWidthAll(3);
        }
        else if (shareStage >= 3)
        {
            paper.BorderColor = new Color(0.62f, 0.48f, 0.30f, 0.8f);
            paper.SetBorderWidthAll(2);
        }
        paper.ShadowColor = new Color(0, 0, 0, 0.4f);
        paper.ShadowSize = 24;
        paper.ShadowOffset = new Vector2(0, 10);
        paper.ContentMarginLeft = 64; paper.ContentMarginRight = 64;
        paper.ContentMarginTop = 48; paper.ContentMarginBottom = 40;
        card.AddThemeStyleboxOverride("panel", paper);
        center.AddChild(card);

        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 18);
        card.AddChild(box);

        var gameTitle = new Label { Text = "《开始懂了》", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        gameTitle.AddThemeFontSizeOverride("font_size", 26);
        gameTitle.AddThemeColorOverride("font_color", new Color(0.55f, 0.42f, 0.26f));
        box.AddChild(gameTitle);

        var ending = new Label { Text = $"我的后来 · {shareEndingName}", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        ending.AddThemeFontSizeOverride("font_size", 54);
        ending.AddThemeColorOverride("font_color", new Color(0.25f, 0.17f, 0.10f));
        box.AddChild(ending);

        string firstSentence = shareEpilogue;
        int cut = firstSentence.IndexOf('。');
        if (cut > 0)
            firstSentence = firstSentence[..(cut + 1)];
        var quote = new Label
        {
            Text = firstSentence,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        quote.AddThemeFontSizeOverride("font_size", 25);
        quote.AddThemeColorOverride("font_color", new Color(0.38f, 0.28f, 0.16f));
        box.AddChild(quote);

        int endingsSeen = 0;
        for (int i = 0; i < 4; i++)
            if (gm.HasChoice($"ending_seen_{i}"))
                endingsSeen++;
        var meta = new Label
        {
            Text = $"成长 · {gm.GrowthStageTitle}　|　成就 {gm.AchievementCount} / {Achievements.All.Count}　|　走到的后来 {endingsSeen} / 4",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        meta.AddThemeFontSizeOverride("font_size", 21);
        meta.AddThemeColorOverride("font_color", new Color(0.50f, 0.38f, 0.22f, 0.85f));
        box.AddChild(meta);

        var date = new Label
        {
            Text = Time.GetDateStringFromSystem(),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        date.AddThemeFontSizeOverride("font_size", 19);
        date.AddThemeColorOverride("font_color", new Color(0.50f, 0.38f, 0.22f, 0.6f));
        box.AddChild(date);

        // 等卡片摆好 → 只截卡片那一块 → 存图 → 关浮层
        Callable.From(() =>
        {
            var rect = card.GetGlobalRect();
            ShareShot.Capture(this, rect, "ending_card", path =>
            {
                if (GodotObject.IsInstanceValid(layer))
                    layer.QueueFree();
                DialogueManager.Instance?.ShowMetaToast("卡片已保存",
                    string.IsNullOrEmpty(path) ? "保存失败，再试一次" : path);
            }, delaySeconds: 0.5f);
        }).CallDeferred();
    }

    private void OnBackPressed()
    {
        GameManager.Instance.ReturnToMainMenu();
    }
}

/// <summary>
/// 成长曲线图（数值策划线）：逐章累计点连成折线，阶段线压在后面——
/// 一眼能看见自己在哪一章跨进了下一阶段。
/// </summary>
public partial class GrowthChart : Control
{
    public System.Collections.Generic.List<int> Values = new();
    public System.Collections.Generic.List<(int Min, string Title)> Thresholds = new();
    public int MaxY = 170;

    public override void _Draw()
    {
        if (Values.Count == 0)
            return;
        var size = Size;
        float padL = 14f, padR = 14f, padT = 18f, padB = 26f;
        float w = size.X - padL - padR;
        float h = size.Y - padT - padB;
        if (w <= 10 || h <= 10)
            return;

        var axis = new Color(0.62f, 0.55f, 0.42f, 0.55f);
        var faint = new Color(0.62f, 0.55f, 0.42f, 0.22f);
        var lineColor = new Color(0.92f, 0.74f, 0.42f);
        var font = GetThemeDefaultFont();
        int fontSize = 15;

        float YFor(int v) => padT + h - Mathf.Clamp(v / (float)System.Math.Max(1, MaxY), 0f, 1f) * h;

        // 阶段参考线（虚线感：分段画）+ 阶段名压在左端
        foreach (var (min, title) in Thresholds)
        {
            float y = YFor(min);
            for (float x = padL; x < padL + w - 8; x += 14)
                DrawLine(new Vector2(x, y), new Vector2(x + 8, y), faint, 1f);
            DrawString(font, new Vector2(padL + 4, y - 4), title, HorizontalAlignment.Left, -1, fontSize, faint);
        }

        // 底轴
        DrawLine(new Vector2(padL, padT + h), new Vector2(padL + w, padT + h), axis, 1.5f);

        // 折线与点
        var pts = new Vector2[Values.Count];
        for (int i = 0; i < Values.Count; i++)
        {
            float x = Values.Count == 1 ? padL + w / 2f : padL + w * i / (Values.Count - 1);
            pts[i] = new Vector2(x, YFor(Values[i]));
        }
        if (pts.Length > 1)
            DrawPolyline(pts, lineColor, 2.5f, true);
        for (int i = 0; i < pts.Length; i++)
        {
            bool last = i == pts.Length - 1;
            DrawCircle(pts[i], last ? 6f : 4f, lineColor);
            DrawString(font, pts[i] + new Vector2(-8, -10), Values[i].ToString(),
                HorizontalAlignment.Left, -1, fontSize, new Color(0.85f, 0.8f, 0.7f));
        }
    }
}

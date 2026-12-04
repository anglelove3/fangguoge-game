using Godot;

/// <summary>
/// 时光机（主菜单）：章节里只玩过一次的小交互，在这里可以随时重玩。
/// 擦亮窗雾（第二章）/ 那只手（第四章）/ 打水漂（第七章）——走过对应章节才解锁，
/// 成绩单独记账（tm_*），不碰任何剧情账。调性还是那句：没有分数，只有手感。
/// </summary>
public static class TimeMachine
{
    private class GameDef
    {
        public string Id = "";
        public string Name = "";
        public string Note = "";
        public string Hint = "";
        public int UnlockChapter;
        public string RecordText = "";
    }

    public static void Show(Control host)
    {
        if (host.GetNodeOrNull<Control>("TimeMachineLayer") != null)
            return;
        var gm = GameManager.Instance;
        if (gm == null)
            return;

        var layer = new Control { Name = "TimeMachineLayer", MouseFilter = Control.MouseFilterEnum.Stop };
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
        panel.OffsetLeft = -400; panel.OffsetRight = 400;
        panel.OffsetTop = -330; panel.OffsetBottom = 330;
        layer.AddChild(panel);

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 10);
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

        col.AddChild(Make("时光机 · 再玩一会儿", 28, new Color(0.95f, 0.88f, 0.68f), true));
        col.AddChild(Make("有些下午，值得回去坐一会儿。成绩记在时光机里，不碰故事。", 19, new Color(0.60f, 0.62f, 0.68f, 0.9f), true));

        int reached = gm.FurthestChapter >= 99 ? 99 : gm.FurthestChapter;
        var games = new[]
        {
            new GameDef
            {
                Id = "fog", Name = "擦亮窗雾", UnlockChapter = 2,
                Note = "第二章 · 把两座城连起来",
                Hint = "从这头的名字按住，拖到那头——雾上会留下一条线。",
                RecordText = gm.GetChoice("tm_fog_count") > 0 ? $"擦亮过 {gm.GetChoice("tm_fog_count")} 次" : "还没擦过",
            },
            new GameDef
            {
                Id = "tug", Name = "那只快要滑走的手", UnlockChapter = 4,
                Note = "第四章 · 抓住，或者松开",
                Hint = "按住鼠标追着那只手。松开，是你自己松的；滑脱，是没追上。",
                RecordText = gm.GetChoice("tm_tug_count") > 0
                    ? $"回去过 {gm.GetChoice("tm_tug_count")} 次 · 主动松开 {gm.GetChoice("tm_tug_release")} 次"
                    : "还没回去过",
            },
            new GameDef
            {
                Id = "stone", Name = "打水漂", UnlockChapter = 7,
                Note = "第七章 · 江边的那个下午",
                Hint = "按住蓄力，松手扔出去。力度落在金色那一段，弹得最远。",
                RecordText = gm.GetChoice("tm_stone_best") >= 0 ? $"最好的一次 · {gm.GetChoice("tm_stone_best")} 下" : "还没扔过",
            },
        };

        foreach (var def in games)
        {
            bool unlocked = reached >= def.UnlockChapter || reached >= 99;
            var btn = new Button
            {
                Text = unlocked ? $"{def.Name} —— {def.Note}（{def.RecordText}）" : $"{def.Name} —— 还没走到那一章",
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                Alignment = HorizontalAlignment.Left,
                Disabled = !unlocked,
                CustomMinimumSize = new Vector2(0, 64),
            };
            btn.AddThemeFontSizeOverride("font_size", 21);
            btn.AddThemeColorOverride("font_color", new Color(0.88f, 0.86f, 0.80f));
            btn.AddThemeColorOverride("font_disabled_color", new Color(0.55f, 0.55f, 0.58f, 0.7f));
            var sb = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.05f) };
            sb.SetCornerRadiusAll(8);
            btn.AddThemeStyleboxOverride("normal", sb);
            btn.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = new Color(0.90f, 0.80f, 0.55f, 0.18f) });
            btn.AddThemeStyleboxOverride("pressed", sb);
            btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            if (unlocked)
            {
                var captured = def;
                btn.Pressed += () =>
                {
                    layer.QueueFree();
                    Play(host, captured);
                };
            }
            col.AddChild(btn);
        }

        var close = new Button
        {
            Text = "合上",
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        close.AddThemeFontSizeOverride("font_size", 20);
        close.AddThemeColorOverride("font_color", new Color(0.45f, 0.34f, 0.22f));
        var closeSb = new StyleBoxFlat { BgColor = new Color(0.93f, 0.88f, 0.74f) };
        closeSb.SetCornerRadiusAll(10);
        close.AddThemeStyleboxOverride("normal", closeSb);
        close.AddThemeStyleboxOverride("hover", closeSb);
        close.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        close.Pressed += () => layer.QueueFree();
        col.AddChild(close);
    }

    // ==================== 开玩 ====================

    private static void Play(Control host, GameDef def)
    {
        var gm = GameManager.Instance;
        var layer = new Control { Name = "TimeMachinePlayLayer", MouseFilter = Control.MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(layer);

        // 底：不同小游戏配不同的"天色"，手和涟漪都看得清
        var back = new ColorRect
        {
            Color = def.Id == "stone" ? new Color(0.36f, 0.52f, 0.62f, 1f) : new Color(0.05f, 0.06f, 0.10f, 0.97f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        back.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(back);

        var hint = new Label
        {
            Text = def.Hint,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        hint.AddThemeFontSizeOverride("font_size", 21);
        hint.AddThemeColorOverride("font_color", new Color(0.95f, 0.93f, 0.85f, 0.9f));
        hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        hint.OffsetTop = 26;
        layer.AddChild(hint);

        // 随时能走：先不玩了
        var quit = new Button
        {
            Text = "先不玩了",
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        quit.AddThemeFontSizeOverride("font_size", 20);
        quit.AddThemeColorOverride("font_color", new Color(0.45f, 0.34f, 0.22f));
        var qsb = new StyleBoxFlat { BgColor = new Color(0.93f, 0.88f, 0.74f) };
        qsb.SetCornerRadiusAll(10);
        quit.AddThemeStyleboxOverride("normal", qsb);
        quit.AddThemeStyleboxOverride("hover", qsb);
        quit.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        quit.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        quit.OffsetLeft = -150; quit.OffsetRight = -24; quit.OffsetTop = 20; quit.OffsetBottom = 62;
        layer.AddChild(quit);

        bool done = false;
        void Finish(string toastTitle, string toastBody)
        {
            if (done)
                return;
            done = true;
            if (GodotObject.IsInstanceValid(layer))
                layer.QueueFree();
            DialogueManager.Instance?.ShowMetaToast(toastTitle, toastBody);
            Show(host);
        }
        quit.Pressed += () =>
        {
            done = true;
            layer.QueueFree();
            Show(host);
        };

        switch (def.Id)
        {
            case "fog":
            {
                var fog = new WindowFog();
                layer.AddChild(fog);
                layer.MoveChild(fog, 1); // 在底色之上、提示之下
                fog.TreeExited += () =>
                {
                    if (done)
                        return;
                    gm?.RecordChoice("tm_fog_count", (gm?.GetChoice("tm_fog_count") ?? 0) + 1);
                    Finish("擦亮了", "两座城又连起来了一次。");
                };
                break;
            }
            case "tug":
            {
                var tug = new TugOfWar(released =>
                {
                    gm?.RecordChoice("tm_tug_count", (gm?.GetChoice("tm_tug_count") ?? 0) + 1);
                    if (released)
                        gm?.RecordChoice("tm_tug_release", (gm?.GetChoice("tm_tug_release") ?? 0) + 1);
                    Finish("那只手", released ? "这一次，是你自己松开的。" : "这一次，它还是滑走了。");
                });
                layer.AddChild(tug);
                layer.MoveChild(tug, 1);
                break;
            }
            case "stone":
            {
                var stone = new SkippingStone(bounces =>
                {
                    int best = gm?.GetChoice("tm_stone_best") ?? -1;
                    if (bounces > best)
                        gm?.RecordChoice("tm_stone_best", bounces);
                    else if (best < 0)
                        gm?.RecordChoice("tm_stone_best", bounces);
                    Finish("打水漂", bounces > 0 ? $"弹了 {bounces} 下。水面记下了。" : "沉了。也好，水底清静。");
                });
                layer.AddChild(stone);
                layer.MoveChild(stone, 1);
                break;
            }
        }
    }
}

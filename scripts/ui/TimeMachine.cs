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

    /// <summary>玩法轨直开某一组件（可忽略章节解锁，不改剧情账）。</summary>
    public static void Launch(Control host, string id, bool ignoreUnlock = false)
    {
        if (host == null || string.IsNullOrEmpty(id))
            return;
        var gm = GameManager.Instance;
        if (gm == null)
            return;
        int reached = gm.Cleared || gm.FurthestChapter >= 99 ? 99 : gm.FurthestChapter;
        var def = DefFor(id, gm);
        if (def == null)
            return;
        if (!ignoreUnlock && reached < 99 && !ChapterJump.IsUnlocked(def.UnlockChapter, reached))
        {
            DialogueManager.Instance?.ShowMetaToast("还没走到", $"走到第 {def.UnlockChapter} 章后，时光机里会解锁。");
            return;
        }
        Play(host, def);
    }

    private static GameDef DefFor(string id, GameManager gm)
    {
        foreach (var d in BuildDefs(gm))
            if (d.Id == id)
                return d;
        return null;
    }

    private static GameDef[] BuildDefs(GameManager gm) => new[]
    {
        new GameDef
        {
            Id = "fog", Name = "擦亮窗雾", UnlockChapter = 2,
            Note = "第二章 · 窗上连城",
            Hint = "从这头的名字按住，拖到那头——雾上会留下一条线。",
            RecordText = gm.GetChoice("tm_fog_count") > 0 ? $"擦亮过 {gm.GetChoice("tm_fog_count")} 次" : "还没擦过",
        },
        new GameDef
        {
            Id = "tug", Name = "那只快要滑走的手", UnlockChapter = 4,
            Note = "第四章 · 抓住或松开",
            Hint = "按住鼠标追着那只手。松开，是你自己松的；滑脱，是没追上。",
            RecordText = gm.GetChoice("tm_tug_count") > 0
                ? $"回去过 {gm.GetChoice("tm_tug_count")} 次 · 主动松开 {gm.GetChoice("tm_tug_release")} 次"
                : "还没回去过",
        },
        new GameDef
        {
            Id = "stone", Name = "打水漂", UnlockChapter = 7,
            Note = "第七章 · 江边下午",
            Hint = "按住蓄力，松手扔出去。力度落在金色那一段，弹得最远。",
            RecordText = gm.GetChoice("tm_stone_best") >= 0 ? $"最好的一次 · {gm.GetChoice("tm_stone_best")} 下" : "还没扔过",
        },
        new GameDef
        {
            Id = "ride", Name = "再骑一程", UnlockChapter = 12,
            Note = "第十二章 · 公路轻操作",
            Hint = "←→ / A D 挪车把。电量慢慢掉，撑过这一小段就行。",
            RecordText = gm.GetChoice("tm_ride_count") > 0 ? $"回去骑过 {gm.GetChoice("tm_ride_count")} 次" : "还没再骑过",
        },
        new GameDef
        {
            Id = "cold", Name = "再守一桌", UnlockChapter = 18,
            Note = "约会章 · 练习桌（不刷剧情奖）",
            Hint = "五波冷场保卫战。成绩可记卡册，不推进约会。",
            RecordText = gm.GetChoice("tm_cold_count") > 0 ? $"练习过 {gm.GetChoice("tm_cold_count")} 次" : "还没练过",
        },
        new GameDef
        {
            Id = "montage", Name = "蒙太奇回看", UnlockChapter = 16,
            Note = "第十六章 · 点屏加速",
            Hint = "点屏幕加速。六个日子再闪一遍。",
            RecordText = gm.GetChoice("tm_montage_count") > 0 ? $"回看过 {gm.GetChoice("tm_montage_count")} 次" : "还没回看过",
        },
    };

    public static void Show(Control host)
    {
        if (host.GetNodeOrNull<Control>("TimeMachineLayer") != null)
            return;
        var gm = GameManager.Instance;
        if (gm == null)
            return;

        var layer = new Control { Name = "TimeMachineLayer", MouseFilter = Control.MouseFilterEnum.Stop };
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
            l.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
            l.AddThemeColorOverride("font_color", color);
            return l;
        }

        col.AddChild(Make("时光机 · 再玩一会儿", 28, PaperUi.Ink, true));
        col.AddChild(Make("有些下午，值得回去坐一会儿。成绩记在时光机里，不碰故事。右上「先这样」随时能走。", 19, PaperUi.Muted, true));
        col.AddChild(Make("组件图例 · 窗雾 / 拉扯 / 水漂 / 骑行 / 冷场 / 蒙太奇（台球·开黑·旅行纸笺在章节与玩法里）", 15, PaperUi.Muted, true));

        // 通关后时光机常开；二周目 Furthest 归零不把小游戏锁回去
        int reached = gm.Cleared || gm.FurthestChapter >= 99 ? 99 : gm.FurthestChapter;
        var games = BuildDefs(gm);

        foreach (var def in games)
        {
            // 跟选章同一套故事序：终章 17 不会把旅行后已解锁的小游戏误锁回去
            bool unlocked = reached >= 99 || ChapterJump.IsUnlocked(def.UnlockChapter, reached);
            var btn = new Button
            {
                Text = unlocked ? $"{def.Name} —— {def.Note}（{def.RecordText}）" : $"{def.Name} —— 还没走到那一章",
                Alignment = HorizontalAlignment.Left,
                Disabled = !unlocked,
                CustomMinimumSize = new Vector2(0, 64),
            };
            PaperUi.StyleDrawerRow(btn, 21);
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

        var close = new Button { Text = "合上" };
        PaperUi.StylePrimaryButton(close, 20);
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

        // 底：尽量贴章内气氛（宿舍窗 / 海边 / 广场暗场），再叠一层轻罩
        Control back = MakePlayBackdrop(def.Id);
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
        // 提示看一眼就收，别整段压在演出上
        var hintFade = layer.CreateTween();
        hintFade.TweenInterval(2.6f);
        hintFade.TweenProperty(hint, "modulate:a", 0f, 0.55f);

        // 随时能走：与纸笺局同一套「先这样」
        var quit = new Button { Text = "先这样" };
        PaperUi.StylePrimaryButton(quit, 20);
        quit.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        quit.OffsetLeft = -150; quit.OffsetRight = -24; quit.OffsetTop = 20; quit.OffsetBottom = 62;
        layer.AddChild(quit);

        bool done = false;
        void Finish(string toastTitle, string toastBody)
        {
            if (done)
                return;
            done = true;
            void End()
            {
                if (GodotObject.IsInstanceValid(layer))
                    layer.QueueFree();
                DialogueManager.Instance?.ShowMetaToast(toastTitle, toastBody);
                Show(host);
            }
            if (!GodotObject.IsInstanceValid(layer))
            {
                End();
                return;
            }
            var fade = layer.CreateTween();
            fade.TweenProperty(layer, "modulate:a", 0f, 0.48f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
            fade.TweenCallback(Callable.From(End));
        }
        quit.Pressed += () =>
        {
            if (done)
                return;
            done = true;
            if (GodotObject.IsInstanceValid(layer))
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
                // 底景用海滩图时，提示尽快让开，别挡水面
                if (hint != null)
                    hint.Text = "按住蓄力，松手扔出去 · 甜区在中间";
                break;
            }
            case "ride":
            {
                var ride = new RideTrack { MouseFilter = Control.MouseFilterEnum.Stop };
                layer.AddChild(ride);
                layer.MoveChild(ride, 1);
                var roadTex = GD.Load<Texture2D>("res://assets/art/backgrounds/ch12_road_v3.jpg")
                    ?? GD.Load<Texture2D>("res://assets/art/backgrounds/ch12_road_v3.jpg");
                if (roadTex != null)
                    ride.SetBackground(roadTex);
                ride.SetTint("noon");
                ride.FadeIn(0.6f);
                ride.Start(-16f);
                // SetBattery 按 0~100；旧码传 1f 会被当成 1% 满电出门
                ride.SetBattery(100f, "满电出门");
                ride.SetObjective("练习程 · 看电量告急节奏（不改剧情账）");
                ride.AddSign("服务区 3 km", 2f);
                ride.AddSign("关卡组件 · 与第十二章同路", 0.35f);
                ride.AddFlavor("电台里在放很老的歌", 5f);
                ride.ShowBanner("江晚萤", "练习程：电量见底就会停。稳一点。");
                DialogueManager.Instance?.ShowMetaToast(
                    "组件 · 公路练习",
                    "与第十二章同一套 RideTrack。耗电收束，不改剧情账。");
                float battery = 100f;
                bool lowTold = false;
                async void Drain()
                {
                    for (int i = 0; i < 24 && !done; i++)
                    {
                        await host.ToSignal(host.GetTree().CreateTimer(0.5), SceneTreeTimer.SignalName.Timeout);
                        if (done || !GodotObject.IsInstanceValid(ride))
                            return;
                        battery = Mathf.Max(8f, battery - 3.5f);
                        ride.SetBattery(battery, battery < 25f ? "电量告急" : "");
                        if (!lowTold && battery < 28f)
                        {
                            lowTold = true;
                            ride.AddFlavor("该找桩了——练习程到这儿也会停", 0.2f);
                        }
                    }
                    if (done || !GodotObject.IsInstanceValid(ride))
                        return;
                    ride.Stop(0.8f);
                    gm?.RecordChoice("tm_ride_count", (gm?.GetChoice("tm_ride_count") ?? 0) + 1);
                    Finish("再骑一程", "与第十二章同组件。风还是那个味道，电量见底，你停了下来。");
                }
                Drain();
                break;
            }
            case "cold":
            {
                done = true;
                if (GodotObject.IsInstanceValid(layer))
                    layer.QueueFree();
                ColdPlay.LaunchPractice(host, () =>
                {
                    gm?.RecordChoice("tm_cold_count", (gm?.GetChoice("tm_cold_count") ?? 0) + 1);
                    Show(host);
                });
                break;
            }
            case "montage":
            {
                var reel = new MontageReel();
                layer.AddChild(reel);
                layer.MoveChild(reel, 1);
                reel.Finished += () =>
                {
                    gm?.RecordChoice("tm_montage_count", (gm?.GetChoice("tm_montage_count") ?? 0) + 1);
                    Finish("蒙太奇", "六个日子又闪了一遍。台风还没来。");
                };
                reel.Begin();
                break;
            }
        }
    }

    /// <summary>时光机底景：有章内图就用图，没有再退回纯色。</summary>
    private static Control MakePlayBackdrop(string id)
    {
        string texPath = id switch
        {
            "fog" => "res://assets/art/backgrounds/dorm_tidy_night_v4.jpg",
            "stone" => "res://assets/art/backgrounds/beach_day_v1.png",
            "tug" => "res://assets/art/backgrounds/dorm_after_night_v3.jpg",
            "montage" => "res://assets/art/backgrounds/day_lab_v4.jpg",
            _ => "",
        };
        if (!string.IsNullOrEmpty(texPath) && ResourceLoader.Exists(texPath))
        {
            var root = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
            root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            var tex = new TextureRect
            {
                Texture = GD.Load<Texture2D>(texPath),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            tex.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            root.AddChild(tex);
            var veil = new ColorRect
            {
                Color = id switch
                {
                    "stone" => new Color(0.20f, 0.35f, 0.48f, 0.22f),
                    "fog" => new Color(0.04f, 0.05f, 0.08f, 0.22f), // 窗雾要看得见哈气圈
                    _ => new Color(0.04f, 0.05f, 0.08f, 0.42f),
                },
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            veil.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            root.AddChild(veil);
            return root;
        }

        var flat = new ColorRect
        {
            Color = id == "stone" ? new Color(0.36f, 0.52f, 0.62f, 1f) : new Color(0.05f, 0.06f, 0.10f, 0.97f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        flat.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return flat;
    }
}

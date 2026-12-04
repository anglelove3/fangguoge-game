using Godot;
using System;

/// <summary>
/// 主菜单脚本
/// 挂在 main_menu.tscn 的根节点上
///
/// 【Day 2 知识点 - 信号绑定】
/// Godot 中按钮点击会发出 "pressed" 信号，
/// C# 中用 += 把这个信号连接到我们的方法上。
/// 就像：当门铃响了(pressed)，就去开门(OnXxxPressed)。
///
/// 【第二轮视觉升级 - 氛围层】
/// 除了功能逻辑，这里还负责给主菜单"加点氛围"：
///   - 背景缓慢呼吸（放大缩小），静态图不再死板
///   - 标题光晕明暗脉动，像烛光一样
///   - 暖金浮尘粒子（前后两层，制造景深）
///   - 按钮果冻动效（悬停放大 / 按下缩小）
/// 全部用代码生成，不增加任何美术素材。
/// </summary>
public partial class MainMenu : Control
{
    // 声明继续游戏按钮（可能不存在，取决于有没有存档）
    private Button continueButton;

    public override void _Ready()
    {
        // 回到标题画面：把音乐换回主题曲（第三章/第五章各有专属 BGM，不切就会一直响着）
        AudioManager.Instance?.PlayBgm(AudioManager.BgmGym1, -14f, 1.4f);

        // 获取按钮节点
        var startButton = GetNode<Button>("VBoxContainer/StartButton");

        var settingsButton = GetNode<Button>("VBoxContainer/SettingsButton");
        var quitButton = GetNode<Button>("VBoxContainer/QuitButton");

        // 检查是否有存档，决定"继续游戏"按钮是否可用
        continueButton = GetNodeOrNull<Button>("VBoxContainer/ContinueButton");
        if (continueButton != null)
        {
            if (GameManager.Instance.HasSaveFile())
            {
                continueButton.Visible = true;
                continueButton.Pressed += OnContinueGamePressed;
            }
            else
            {
                continueButton.Visible = false;
            }
        }

        // 自由挑战入口：约会章打过冷场保卫战之后，主菜单常驻一个可反复打开的挑战
        // （菜单阶段先把存档读进来，解锁判定和成长加成才有账可查；继续游戏会再读一次，无碍）
        if (GameManager.Instance.HasSaveFile())
            GameManager.Instance.LoadGame();

        // 继续按钮带上"玩到哪了"：章名 + 成长阶段，不用点进去猜
        if (continueButton != null && continueButton.Visible)
        {
            var gm = GameManager.Instance;
            int at = gm.CurrentChapter >= 99 ? ChapterJump.LastChapter : gm.CurrentChapter;
            continueButton.Text = $"继续游戏 · {ChapterJump.DisplayName(at)} · {gm.GrowthStageTitle}";
        }

        // 通关痕迹：走到过后来的人，菜单左下角留一行小字（不点开也知道这一路算数）
        {
            var gm = GameManager.Instance;
            int endingsSeen = 0;
            for (int i = 0; i < 4; i++)
                if (gm.HasChoice($"ending_seen_{i}"))
                    endingsSeen++;
            if (endingsSeen > 0)
            {
                string traceText = $"已经历 {endingsSeen} 种后来 · 回廊里留着这一路的画";
                // 满贯的痕迹也留一行：成就全齐、回廊全亮，都值得被菜单记住
                if (gm.AchievementCount >= Achievements.All.Count)
                    traceText += $" · {Achievements.All.Count} 枚成就一枚不缺";
                if (gm.FurthestChapter >= 99)
                    traceText += " · 回廊的画全亮了";
                var trace = new Label
                {
                    Text = traceText,
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                trace.AddThemeFontSizeOverride("font_size", 19);
                trace.AddThemeColorOverride("font_color", new Color(0.42f, 0.30f, 0.16f, 0.75f));
                trace.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
                trace.OffsetLeft = 36; trace.OffsetTop = -52; trace.OffsetRight = 700; trace.OffsetBottom = -20;
                AddChild(trace);
            }
        }
        // 时间问候：按本机时间在左上角留一句话，深夜打开的人会被轻轻问一句
        {
            int hour = Time.GetTimeDictFromSystem()["hour"].AsInt32();
            string greet = hour switch
            {
                >= 5 and < 8 => "早上好。今天也慢慢来。",
                >= 8 and < 12 => "上午好。",
                >= 12 and < 14 => "中午了。吃过饭，再继续。",
                >= 14 and < 18 => "下午好。",
                >= 18 and < 23 => "晚上好。",
                _ => "夜深了。慢慢看，不赶时间。",
            };
            var greetLabel = new Label
            {
                Text = greet,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            greetLabel.AddThemeFontSizeOverride("font_size", 19);
            greetLabel.AddThemeColorOverride("font_color", new Color(0.42f, 0.30f, 0.16f, 0.75f));
            greetLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
            greetLabel.OffsetLeft = 36; greetLabel.OffsetTop = 26; greetLabel.OffsetRight = 760; greetLabel.OffsetBottom = 58;
            AddChild(greetLabel);

            // 深夜打开游戏这件事，成就墙记得（「夜里听歌的人」那一枚）
            if (hour >= 23 || hour < 5)
                GameManager.Instance?.RecordChoice("opened_late_night", 1);
        }
        if (GameManager.Instance.HasChoice("ch18_cold"))
        {
            int coldBest = GameManager.Instance.GetChoice("cold_free_best");
            int coldBestEasy = GameManager.Instance.GetChoice("cold_free_best_easy");
            string GradeLetter(int g) => g == 0 ? "S" : g == 1 ? "A" : "B";
            string coldText = coldBest >= 0
                ? $"冷场保卫战 · 自由挑战（最佳 {GradeLetter(coldBest)}）"
                : coldBestEasy >= 0
                    ? $"冷场保卫战 · 自由挑战（轻松最佳 {GradeLetter(coldBestEasy)}）"
                    : "冷场保卫战 · 自由挑战（还没上过桌）";
            var coldBtn = new Button
            {
                Text = coldText,
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 54),
            };
            coldBtn.AddThemeFontSizeOverride("font_size", 26);
            var vbox = GetNode<VBoxContainer>("VBoxContainer");
            vbox.AddChild(coldBtn);
            int anchor = continueButton != null ? continueButton.GetIndex() : 0;
            vbox.MoveChild(coldBtn, anchor + 1);
            coldBtn.Pressed += OnColdFreePressed;
            WireButtonJuice(coldBtn);

            // 今日饭局：日期种子的固定局，全服同一天同一副牌序，过天就换
            var today = Time.GetDateDictFromSystem();
            int ty = today["year"].AsInt32(), tm = today["month"].AsInt32(), td = today["day"].AsInt32();
            bool dailyDone = GameManager.Instance.HasChoice($"daily_done_{ty:D4}{tm:D2}{td:D2}");
            var dailyBtn = new Button
            {
                Text = dailyDone
                    ? $"今日饭局 · {tm}月{td}日（今天守住了 ✓）"
                    : $"今日饭局 · {tm}月{td}日（还没打）",
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 54),
            };
            dailyBtn.AddThemeFontSizeOverride("font_size", 26);
            vbox.AddChild(dailyBtn);
            vbox.MoveChild(dailyBtn, coldBtn.GetIndex() + 1);
            dailyBtn.Pressed += OnDailyPressed;
            WireButtonJuice(dailyBtn);
        }

        // 回廊入口：走过的章节原画在这里回看（没存档也能进，只是全暗着）
        {
            var galleryBtn = new Button
            {
                Text = "回廊 · 走过的地方",
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 54),
            };
            galleryBtn.AddThemeFontSizeOverride("font_size", 26);
            var vbox = GetNode<VBoxContainer>("VBoxContainer");
            vbox.AddChild(galleryBtn);
            vbox.MoveChild(galleryBtn, settingsButton.GetIndex());
            galleryBtn.Pressed += () => GalleryPanel.Show(this);
            WireButtonJuice(galleryBtn);
        }

        // 存档槽入口：3 个手动槽（读/存），放在设置按钮上面
        {
            var slotsBtn = new Button
            {
                Text = "存档槽",
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 54),
            };
            slotsBtn.AddThemeFontSizeOverride("font_size", 26);
            var vbox = GetNode<VBoxContainer>("VBoxContainer");
            vbox.AddChild(slotsBtn);
            vbox.MoveChild(slotsBtn, settingsButton.GetIndex());
            slotsBtn.Pressed += () => SaveSlots.ShowPanel(this);
            WireButtonJuice(slotsBtn);
        }

        // 留声机入口：一路上的 BGM 逐个试听，放在设置按钮上面
        {
            var jukeBtn = new Button
            {
                Text = "留声机 · 这一路的旋律",
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 54),
            };
            jukeBtn.AddThemeFontSizeOverride("font_size", 26);
            var vbox = GetNode<VBoxContainer>("VBoxContainer");
            vbox.AddChild(jukeBtn);
            vbox.MoveChild(jukeBtn, settingsButton.GetIndex());
            jukeBtn.Pressed += () => Jukebox.Show(this);
            WireButtonJuice(jukeBtn);
        }

        // 「这一路」总览：成就/成长/结局/收集一页看全（成就墙从此不用等通关）
        {
            var journeyBtn = new Button
            {
                Text = "这一路 · 走过的都算数",
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 54),
            };
            journeyBtn.AddThemeFontSizeOverride("font_size", 26);
            var vbox = GetNode<VBoxContainer>("VBoxContainer");
            vbox.AddChild(journeyBtn);
            vbox.MoveChild(journeyBtn, settingsButton.GetIndex());
            journeyBtn.Pressed += () => JourneyPanel.Show(this);
            WireButtonJuice(journeyBtn);
        }

        // 时光机：章节里玩过的小游戏（打水漂/拔河/擦窗雾）在这里重玩，成绩单独记账
        {
            var tmBtn = new Button
            {
                Text = "时光机 · 再玩一会儿",
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 54),
            };
            tmBtn.AddThemeFontSizeOverride("font_size", 26);
            var vbox = GetNode<VBoxContainer>("VBoxContainer");
            vbox.AddChild(tmBtn);
            vbox.MoveChild(tmBtn, settingsButton.GetIndex());
            tmBtn.Pressed += () => TimeMachine.Show(this);
            WireButtonJuice(tmBtn);
        }

        // 台球自由局：第九章在罗曼蒂克上过桌之后，菜单里随时能再打一局
        // （自由局只记胜场，不写第九章的剧情账、不发勇气——就是手痒了打一杆）
        if (GameManager.Instance.HasChoice("ch09_billiard"))
        {
            int cueWins = Math.Max(0, GameManager.Instance.GetChoice("billiard_free_wins"));
            int seriesWins = Math.Max(0, GameManager.Instance.GetChoice("billiard_series_wins"));
            var cueBtn = new Button
            {
                Text = seriesWins > 0
                    ? $"台球 · 三局两胜（系列赛已赢 {seriesWins} 场）"
                    : cueWins > 0 ? $"台球 · 随便打一局（已赢 {cueWins} 局）" : "台球 · 随便打一局",
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 54),
            };
            cueBtn.AddThemeFontSizeOverride("font_size", 26);
            var vbox = GetNode<VBoxContainer>("VBoxContainer");
            vbox.AddChild(cueBtn);
            vbox.MoveChild(cueBtn, settingsButton.GetIndex());
            cueBtn.Pressed += OnCuePressed;
            WireButtonJuice(cueBtn);
        }

        // 绑定按钮事件
        startButton.Pressed += OnStartGamePressed;
        settingsButton.Pressed += OnSettingsPressed;
        quitButton.Pressed += OnQuitPressed;

        // 给所有按钮挂上"悬停/点击"音效
        UiSounds.WireAll(this);

        // 氛围层：光晕、浮尘、按钮果冻
        SetupAtmosphere(startButton, settingsButton, quitButton);

        GD.Print("主菜单已加载");
    }


    // ==================== 氛围层（纯代码生成） ====================

    /// <summary>
    /// 给主菜单铺上氛围：呼吸背景 + 脉动光晕 + 两层浮尘 + 按钮果冻
    /// </summary>
    private void SetupAtmosphere(Button startButton, Button settingsButton, Button quitButton)
    {
        // 1) 背景缓慢呼吸：6 秒放大 3%，再 6 秒缩回，循环
        var bg = GetNode<TextureRect>("Background");
        bg.PivotOffset = new Vector2(960, 540); // 从屏幕中心缩放
        var bgTween = CreateTween().SetLoops();
        bgTween.TweenProperty(bg, "scale", new Vector2(1.03f, 1.03f), 6.0)
               .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        bgTween.TweenProperty(bg, "scale", Vector2.One, 6.0)
               .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);

        // 2) 标题光晕明暗脉动：3.5 秒一个来回
        var halo = GetNode<TextureRect>("TitleHalo");
        var haloTween = CreateTween().SetLoops();
        haloTween.TweenProperty(halo, "modulate:a", 0.55f, 1.75)
                 .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        haloTween.TweenProperty(halo, "modulate:a", 0.95f, 1.75)
                 .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);

        // 3) 纸面浮尘：回忆册背景已经很满，粒子只留一层很淡的，避免盖住照片和左侧文字
        GetNode<Node2D>("FxBehind").AddChild(MakeDustLayer(28, 0.04f, 0.12f, 0.16f, -1.5f));

        // 旧主菜单的咖啡杯蒸汽对着左下角的杯子。回忆册左侧是空白纸面，蒸汽会挡标题，不再生成。

        // 4) 按钮果冻反馈
        WireButtonJuice(startButton);
        WireButtonJuice(settingsButton);
        WireButtonJuice(quitButton);
        if (continueButton != null && continueButton.Visible)
            WireButtonJuice(continueButton);
    }

    /// <summary>
    /// 生成一层暖金浮尘粒子（向上慢慢飘，像阳光里的灰尘）
    /// </summary>
    /// <param name="amount">粒子数量</param>
    /// <param name="minScale">最小尺寸倍率</param>
    /// <param name="maxScale">最大尺寸倍率</param>
    /// <param name="alpha">整体透明度（远层淡、近层亮）</param>
    /// <param name="gravity">Y 重力（负数 = 往上飘）</param>
    private static CpuParticles2D MakeDustLayer(int amount, float minScale, float maxScale, float alpha, float gravity)
    {
        return new CpuParticles2D
        {
            Name = "WarmDust",
            Amount = amount,
            Lifetime = 9.0,
            Preprocess = 5.0, // 提前"热身"5 秒，进菜单就能看到已有粒子
            Randomness = 0.65f,
            LifetimeRandomness = 0.6f,
            Position = new Vector2(960, 540), // 屏幕中心
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
            EmissionRectExtents = new Vector2(1020, 600), // 铺满整个画面
            Direction = new Vector2(0, -1),
            Spread = 180.0f, // 全方位散开
            Gravity = new Vector2(0, gravity),
            InitialVelocityMin = 3.0f,
            InitialVelocityMax = 13.0f,
            ScaleAmountMin = minScale,
            ScaleAmountMax = maxScale,
            Color = new Color(1f, 0.89f, 0.68f, alpha),
            Texture = GetDustTexture(),
            ColorRamp = GetDustRamp(),
            // 加法混合：亮部叠加，像发光的尘埃
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
            Seed = GD.Randi(),
        };
    }

    /// <summary>浮尘贴图：中间亮、边缘透明的白色小圆（染色靠粒子 Color）</summary>
    private static Texture2D GetDustTexture()
    {
        var gradient = new Gradient();
        gradient.Offsets = new float[] { 0f, 0.4f, 1f };
        gradient.Colors = new Color[]
        {
            Colors.White,
            new Color(1, 1, 1, 0.5f),
            new Color(1, 1, 1, 0),
        };
        return new GradientTexture2D
        {
            Gradient = gradient,
            Width = 64,
            Height = 64,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1f, 0.5f),
        };
    }

    /// <summary>粒子生命周期曲线：淡入 → 保持 → 淡出（避免粒子突然出现/消失）</summary>
    private static Gradient GetDustRamp()
    {
        var gradient = new Gradient();
        gradient.Offsets = new float[] { 0f, 0.3f, 0.75f, 1f };
        gradient.Colors = new Color[]
        {
            new Color(1, 1, 1, 0f),
            new Color(1, 1, 1, 1f),
            new Color(1, 1, 1, 0.9f),
            new Color(1, 1, 1, 0f),
        };
        return gradient;
    }

    /// <summary>
    /// 按钮果冻动效：悬停微微放大，按下缩一点点，松开弹回
    /// </summary>
    private static void WireButtonJuice(Button button)
    {
        bool hovered = false;

        button.MouseEntered += () =>
        {
            hovered = true;
            TweenButtonScale(button, 1.04f, 0.12f);
        };
        button.MouseExited += () =>
        {
            hovered = false;
            TweenButtonScale(button, 1.0f, 0.14f);
        };
        button.ButtonDown += () => TweenButtonScale(button, 0.97f, 0.06f);
        button.ButtonUp += () => TweenButtonScale(button, hovered ? 1.04f : 1.0f, 0.1f);
    }

    /// <summary>把按钮缩放到指定倍率（先杀掉上一次动画，避免打架）</summary>
    private static void TweenButtonScale(Button button, float scale, float duration)
    {
        // 减弱动效：直接到位，不弹
        if (GameSettings.Instance?.ReduceMotion == true)
        {
            if (button.HasMeta("juice_tw"))
                button.GetMeta("juice_tw").As<Tween>()?.Kill();
            button.PivotOffset = button.Size / 2f;
            button.Scale = new Vector2(scale, scale);
            return;
        }
        if (button.HasMeta("juice_tw"))
            button.GetMeta("juice_tw").As<Tween>()?.Kill();

        button.PivotOffset = button.Size / 2f; // 从按钮中心缩放
        var tween = button.CreateTween();
        button.SetMeta("juice_tw", tween);
        tween.TweenProperty(button, "scale", new Vector2(scale, scale), duration)
             .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    // ==================== 按钮功能 ====================

    /// <summary>
    /// 点击"开始游戏"→ 备份旧存档 + 重置数据，进入序章
    ///
    /// 【第十一轮改动（试玩反馈 A1）】
    /// 原来一点"开始游戏"就当场 ResetGame()，上一局进度连个招呼都不打就没了。
    /// 现在：有存档 → 先弹二次确认，同意后把旧档备份成 savegame_prev.json 再清零。
    /// </summary>
    private void OnStartGamePressed()
    {
        if (GameManager.Instance.HasSaveFile())
        {
            ConfirmHost.Ask("confirm.newgame_title", "confirm.newgame_body",
                StartNewGame, okKey: "confirm.newgame_yes", cancelKey: "confirm.newgame_no");
            return;
        }

        StartNewGame();
    }

    /// <summary>真正开始新的一局（确认框点"重新开始"之后走这里）</summary>
    private void StartNewGame()
    {
        GD.Print("→ 开始新游戏");
        GameManager.Instance.BeginNewGame();
        GameManager.Instance.ChangeSceneWithTransition(
            "res://scenes/chapters/prologue/prologue.tscn",
            chapterIndex: 0
        );
    }

    /// <summary>
    /// 点击"继续游戏"→ 读取存档，进入对应章节
    ///
    /// 【第十一轮改动（试玩反馈 C2）】
    /// 存档里的章节号可能是 99（已经通关到结束页），直接跳过去只会看到"感谢试玩"，
    /// 相当于这一局再也续不上。现在把 99 翻译成"重玩最后一章"，至少还有东西可玩。
    /// （r13：第四→第五→第七章接成链路；r14：第八章上线；r18：第十章《置顶》上线；r19：第十一章《向南》上线；r20：第十二章《十里长亭》上线，重玩落点后移到第十二章）
    /// </summary>
    private void OnContinueGamePressed()
    {
        GD.Print("→ 继续游戏（先弹章节选择）");
        bool loaded = GameManager.Instance.LoadGame();
        if (!loaded)
            return;

        // 第三轮反馈 9：点继续游戏 → 在已经玩过的章节里自己选（不用只从存档那一章续）
        // 解锁上限看"最远玩到过哪章"，不是当前停在哪章——重玩早期章节不该把入口冲掉
        int furthest = GameManager.Instance.FurthestChapter;
        int maxChapter = furthest >= 99 ? 99 : furthest;
        ChapterJump.ShowPanel(this, maxChapter);
    }

    /// <summary>台球系列赛（三局两胜）：局间报比分，拿下系列赛点亮回廊隐藏格</summary>
    private int seriesMe, seriesHer;
    private bool seriesRunning;

    private void OnCuePressed()
    {
        if (seriesRunning)
            return;
        seriesRunning = true;
        seriesMe = 0;
        seriesHer = 0;
        DialogueManager.Instance?.ShowMetaToast("系列赛 · 三局两胜", "先拿两局的人赢。认输算输一局。");
        LaunchSeriesGame();
    }

    private void LaunchSeriesGame()
    {
        if (!IsInsideTree())
        {
            seriesRunning = false;
            return;
        }
        var game = new BilliardGame { FreePlay = true, Name = "BilliardSeries" };
        AddChild(game);
        game.Closed += async () =>
        {
            int r = game.LastResult;
            game.QueueFree();
            if (r < 0)
            {
                seriesRunning = false;
                return;
            }
            if (r == 0) seriesMe++;
            else if (r == 1) seriesHer++;
            var gm = GameManager.Instance;
            string score = $"{seriesMe} : {seriesHer}";
            if (seriesMe >= 2 || seriesHer >= 2)
            {
                seriesRunning = false;
                if (seriesMe >= 2)
                {
                    gm.RecordChoice("billiard_series_wins",
                        Math.Max(0, gm.GetChoice("billiard_series_wins")) + 1);
                    DialogueManager.Instance?.ShowMetaToast("系列赛拿下",
                        $"总比分 {score}。回廊里亮了一格新的画。");
                }
                else
                {
                    DialogueManager.Instance?.ShowMetaToast("系列赛",
                        $"总比分 {score}。她收了杆，下次再约。");
                }
                return;
            }
            DialogueManager.Instance?.ShowMetaToast("系列赛",
                r == 2 ? $"平局不算分。{score}，再来一局。"
                       : $"{(r == 0 ? "这一局你拿下了" : "这一局她拿下了")}。{score}，继续。");
            await ToSignal(GetTree().CreateTimer(1.6f), SceneTreeTimer.SignalName.Timeout);
            if (IsInstanceValid(this) && seriesRunning)
                LaunchSeriesGame();
        };
        game.Open();
    }

    private static ulong TodaySeed()
    {
        var t = Time.GetDateDictFromSystem();
        return (ulong)(t["year"].AsInt32() * 10000 + t["month"].AsInt32() * 100 + t["day"].AsInt32());
    }

    private static string TodayKey()
    {
        var t = Time.GetDateDictFromSystem();
        return $"{t["year"].AsInt32():D4}{t["month"].AsInt32():D2}{t["day"].AsInt32():D2}";
    }

    private void OnDailyPressed()
    {
        var cold = new ColdTable { DailyMode = true, DailySeed = TodaySeed() };
        cold.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(cold);
        cold.Finished += result =>
        {
            if (GodotObject.IsInstanceValid(cold))
                cold.QueueFree();
            OnDailyFinished(result);
        };
    }

    private void OnDailyFinished(ColdTable.Result result)
    {
        var gm = GameManager.Instance;
        foreach (var cardId in result.CardsUsed)
            gm.RecordChoice($"ch18_card_{cardId}", 1);

        string gradeName = result.Grade switch { 0 => "S", 1 => "A", _ => "B" };
        if (result.Waves >= 5)
        {
            // 今日饭局守住才记账：同一天再打，只留更好的评级
            string key = $"daily_done_{TodayKey()}";
            int prev = gm.GetChoice(key);
            if (prev < 0 || result.Grade < prev)
                gm.RecordChoice(key, result.Grade);
            DialogueManager.Instance?.ShowMetaToast("今日饭局", $"守住了 · 评级 {gradeName}。明天换一桌。");
        }
        else
        {
            DialogueManager.Instance?.ShowMetaToast("今日饭局", $"守到第 {result.Waves} 波。今天这桌有点难，明天再来。");
        }
    }

    /// <summary>自由挑战：五波之后冷场返场，直到气氛见底；最佳评级与卡册、成长补差额都记账</summary>
    private void OnColdFreePressed()
    {
        var cold = new ColdTable { Endless = true };
        cold.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(cold);
        cold.Finished += result =>
        {
            if (GodotObject.IsInstanceValid(cold))
                cold.QueueFree();
            OnColdFreeFinished(result);
        };
    }

    private void OnColdFreeFinished(ColdTable.Result result)
    {
        var gm = GameManager.Instance;

        // 轻松和标准两本账：轻松打出的评级不占标准的位置，S 级成就也只认标准
        string bestKey = result.Easy ? "cold_free_best_easy" : "cold_free_best";
        int prevBest = gm.GetChoice(bestKey);
        if (prevBest < 0 || result.Grade < prevBest)
            gm.RecordChoice(bestKey, result.Grade);
        foreach (var cardId in result.CardsUsed)
            gm.RecordChoice($"ch18_card_{cardId}", 1);

        // 无尽最深波数（成就「守到第八波」看它）
        if (result.Waves > Math.Max(0, gm.GetChoice("cold_endless_best_wave")))
            gm.RecordChoice("cold_endless_best_wave", result.Waves);

        // 成长只按最佳评级补差额，且轻松模式不发：反复挑战能练手、能补卡册，但不能刷成长
        if (!result.Easy)
        {
            int want = NumericData.BattleAward(result.Grade);
            int already = Math.Max(0, gm.GetChoice("cold_free_growth_awarded"));
            if (want > already)
            {
                gm.AddGrowth(want - already);
                gm.RecordChoice("cold_free_growth_awarded", want);
            }
        }

        string gradeName = result.Grade switch { 0 => "S", 1 => "A", _ => "B" };
        DialogueManager.Instance?.ShowMetaToast("自由挑战战报",
            $"评级 {gradeName} · 守住了 {result.Waves} 波{(result.Easy ? "（轻松）" : "")}");
    }

    /// <summary>
    /// 点击"设置"→ 打开设置界面
    /// </summary>
    private void OnSettingsPressed()
    {
        GD.Print("→ 打开设置");
        GameManager.Instance.ChangeSceneWithTransition("res://scenes/ui/settings/settings.tscn");
    }

    /// <summary>
    /// 点击"退出游戏"
    /// </summary>
    private void OnQuitPressed()
    {
        GD.Print("→ 退出游戏");
        GetTree().Quit();
    }

}

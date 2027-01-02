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
        // 回到标题画面：主题曲接手，并把章节氛围音淡掉（避免夜市/风雨垫底）
        AudioManager.Instance?.PlayBgm(AudioManager.BgmGym1, -14f, 1.4f);
        AudioManager.Instance?.PlayAmbience("", 0f, 1.2f);
        AudioManager.Instance?.SetPhoneDuck(false);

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

        if (HasSecondRun())
            startButton.Text = "开始二周目";

        // 有存档时「继续」排在最前，左页只留四颗主按钮
        var menuBox = GetNode<VBoxContainer>("VBoxContainer");
        if (continueButton != null && continueButton.Visible)
            menuBox.MoveChild(continueButton, startButton.GetIndex());

        // 继续按钮带上"玩到哪了"：章名 + 成长阶段；二周目开局写明，避免误以为档丢了
        if (continueButton != null && continueButton.Visible)
        {
            var gm = GameManager.Instance;
            bool atEnding = gm.CurrentChapter >= 99;
            int at = atEnding ? ChapterJump.LastChapter : gm.CurrentChapter;
            string prefix = HasSecondRun() && (gm.HasChoice("ng_plus") || at <= 2)
                ? "继续二周目"
                : "继续游戏";
            continueButton.Text = atEnding
                ? $"{prefix} · 后来"
                : $"{prefix} · {ChapterJump.DisplayName(at)}";
            continueButton.TooltipText = $"{gm.GrowthStageTitle} · 成长 {gm.Growth}";
            AddContinueHint(gm);
        }

        // 通关痕迹：走到过后来的人，菜单左下角留一行小字（不点开也知道这一路算数）
        {
            var gm = GameManager.Instance;
            int endingsSeen = 0;
            for (int i = 1; i <= 4; i++)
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
        // 左页主按钮改成无框暖墨字；次要入口收到左页底栏一行
        bool continueVisible = continueButton != null && continueButton.Visible;
        StyleDiaryInkButton(continueButton, primary: continueVisible);
        StyleDiaryInkButton(startButton, primary: !continueVisible);
        StyleDiaryInkButton(settingsButton, primary: false);
        StyleDiaryInkButton(quitButton, primary: false);
        BuildSecondaryNav();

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

    public void OpenStoryTree() => StoryTree.Show(this);
    public void OpenMemoryGallery() => MemoryGallery.Show(this);
    public void OpenAchievements() => AchievementsScreen.Show(this);


    // ==================== 氛围层（纯代码生成） ====================

    /// <summary>
    /// 给主菜单铺上氛围：呼吸背景 + 脉动光晕 + 两层浮尘 + 按钮果冻
    /// </summary>
    private void SetupAtmosphere(Button startButton, Button settingsButton, Button quitButton)
    {
        bool calm = GameSettings.Instance?.ReduceMotion == true;
        // 1) 背景缓慢呼吸：减弱动效时静帧
        var bg = GetNode<TextureRect>("Background");
        bg.PivotOffset = new Vector2(960, 540); // 从屏幕中心缩放
        if (!calm)
        {
            var bgTween = CreateTween().SetLoops();
            bgTween.TweenProperty(bg, "scale", new Vector2(1.03f, 1.03f), 6.0)
                   .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            bgTween.TweenProperty(bg, "scale", Vector2.One, 6.0)
                   .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        }

        // 2) 标题光晕明暗脉动
        var halo = GetNode<TextureRect>("TitleHalo");
        if (!calm)
        {
            var haloTween = CreateTween().SetLoops();
            haloTween.TweenProperty(halo, "modulate:a", 0.55f, 1.75)
                     .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            haloTween.TweenProperty(halo, "modulate:a", 0.95f, 1.75)
                     .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        }

        // 3) 纸面浮尘（减弱动效跳过）
        if (!calm)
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
            TweenButtonScale(button, 1.02f, 0.12f);
        };
        button.MouseExited += () =>
        {
            hovered = false;
            TweenButtonScale(button, 1.0f, 0.14f);
        };
        button.ButtonDown += () => TweenButtonScale(button, 0.98f, 0.06f);
        button.ButtonUp += () => TweenButtonScale(button, hovered ? 1.02f : 1.0f, 0.1f);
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
    private void OpenPlayDrawer()
    {
        var gm = GameManager.Instance;
        var entries = new System.Collections.Generic.List<MenuDrawer.Entry>
        {
            new() { Text = "10 分钟玩法轨 · 少对白先摸系统", Action = OpenPlayTrack },
            new() { Text = "作品集 · 90 秒演示轨", Action = OpenDemoReel },
        };

        // 通关后 / 钥匙跨周目带走：二周目开局货架也亮着。跳章越过约会或第九章，也按最远章打开。
        bool coldOpen = gm.HasChoice("ch18_cold") || gm.Cleared
            || ChapterJump.StoryRank(gm.FurthestChapter) >= ChapterJump.StoryRank(ChapterJump.DateChapter);
        bool cueOpen = gm.HasChoice("ch09_billiard") || gm.Cleared
            || ChapterJump.StoryRank(gm.FurthestChapter) >= ChapterJump.StoryRank(9);

        if (coldOpen)
        {
            int coldBest = gm.GetChoice("cold_free_best");
            int coldBestEasy = gm.GetChoice("cold_free_best_easy");
            int coldEfficiency = gm.GetChoice("cold_free_efficiency_best");
            int coldEfficiencyEasy = gm.GetChoice("cold_free_efficiency_best_easy");
            string GradeLetter(int g) => g == 0 ? "S" : g == 1 ? "A" : "B";
            string coldText = coldBest >= 0
                ? $"冷场 · 自由挑战（插话令可用 · 最佳 {GradeLetter(coldBest)}{(coldEfficiency >= 0 ? $" · 效率 {coldEfficiency}" : "")}）"
                : coldBestEasy >= 0
                    ? $"冷场 · 自由挑战（插话令可用 · 轻松最佳 {GradeLetter(coldBestEasy)}{(coldEfficiencyEasy >= 0 ? $" · 效率 {coldEfficiencyEasy}" : "")}）"
                    : "冷场 · 自由挑战（布阵后可插话 · 还没上过桌）";
            entries.Add(new MenuDrawer.Entry { Text = coldText, Action = OnColdFreePressed });

            var today = Time.GetDateDictFromSystem();
            int ty = today["year"].AsInt32(), tm = today["month"].AsInt32(), td = today["day"].AsInt32();
            bool dailyDone = gm.HasChoice($"daily_done_{ty:D4}{tm:D2}{td:D2}");
            bool dailyContract = gm.HasChoice($"daily_contract_{ty:D4}{tm:D2}{td:D2}");
            entries.Add(new MenuDrawer.Entry
            {
                Text = dailyContract
                    ? $"今日饭局 · {tm}/{td}（规则+旁契 ✓）"
                    : dailyDone
                        ? $"今日饭局 · {tm}/{td}（已赴约 · 旁契未成）"
                        : $"今日饭局 · {tm}/{td}（规则牌+旁契，还没赴约）",
                Action = OnDailyPressed,
            });

            int lastGrade = gm.GetChoice("cold_last_grade");
            int lastWaves = gm.GetChoice("cold_last_waves");
            if (lastGrade >= 0 && lastWaves > 0)
            {
                string g = lastGrade == 0 ? "S" : lastGrade == 1 ? "A" : "B";
                entries.Add(new MenuDrawer.Entry
                {
                    Text = $"上一局战报 · {g} · 守到第 {lastWaves} 波（点开再看）",
                    Action = () => DialogueManager.Instance?.ShowMetaToast("上一局战报",
                        $"评级 {g}，守到第 {lastWaves} 波。想再打，点上面的自由挑战或今日饭局。"),
                });
            }
        }
        else
        {
            entries.Add(new MenuDrawer.Entry { Text = "冷场保卫战 · 本周目走到约会章才会解锁", Enabled = false });
        }

        if (cueOpen)
        {
            int cueWins = Math.Max(0, gm.GetChoice("billiard_free_wins"));
            int seriesWins = Math.Max(0, gm.GetChoice("billiard_series_wins"));
            int goalWins = Math.Max(0, gm.GetChoice("billiard_goal_wins"));
            int puzzleClears = 0;
            foreach (var puzzle in BilliardData.Data.Puzzles)
                if (gm.HasChoice($"billiard_puzzle_{puzzle.Id}"))
                    puzzleClears++;
            BilliardAiTier aiTier = CurrentBilliardAiTier();
            entries.Add(new MenuDrawer.Entry
            {
                Text = $"台球 · 对局 AI 手感：{AiTierName(aiTier)}（自由 / 目标 / 系列赛，点换）",
                Action = () =>
                {
                    var next = (BilliardAiTier)(((int)aiTier + 1) % 3);
                    gm.RecordChoice("billiard_ai_tier", (int)next);
                    Callable.From(OpenPlayDrawer).CallDeferred();
                },
            });
            entries.Add(new MenuDrawer.Entry
            {
                Text = cueWins > 0 ? $"台球 · 随便打一局（已赢 {cueWins} 局）" : "台球 · 随便打一局",
                Action = OnCueFreePressed,
            });
            entries.Add(new MenuDrawer.Entry
            {
                Text = puzzleClears > 0
                    ? $"台球 · 残局簿（已解 {puzzleClears} / {BilliardData.Data.Puzzles.Count}）"
                    : "台球 · 残局簿（六页待解）",
                Action = OnCuePuzzleBookPressed,
            });
            entries.Add(new MenuDrawer.Entry
            {
                Text = goalWins > 0
                    ? $"台球 · 目标局（先赢这一局 · 已达成 {goalWins}）"
                    : "台球 · 目标局（先赢这一局）",
                Action = OnCueGoalPressed,
            });
            entries.Add(new MenuDrawer.Entry
            {
                Text = seriesWins > 0
                    ? $"台球 · 三局两胜（系列赛已赢 {seriesWins} 场）"
                    : "台球 · 三局两胜",
                Action = OnCueSeriesPressed,
            });
        }
        else
        {
            entries.Add(new MenuDrawer.Entry { Text = "台球 · 本周目走到第九章才会解锁", Enabled = false });
        }

        entries.Add(new MenuDrawer.Entry { Text = "时光机 · 再玩一会儿", Action = () => TimeMachine.Show(this) });

        MenuDrawer.Show(this, "玩法",
            "练习轨 / 作品集在最上。下面是冷场、台球、时光机——章内也有目标清单。", entries);
    }

    private void OpenLifeDrawer()
    {
        var gm = GameManager.Instance;
        if (gm != null && gm.HasSaveFile())
            gm.LoadGame();
        Cultivate.EnsureDay(gm);
        Economy.EnsureWallet(gm);
        Economy.GrantDailyStipend(gm);
        var entries = new System.Collections.Generic.List<MenuDrawer.Entry>
        {
            new() { Text = "自由活动日 · 手绘地图上过一天", Action = () => CityMapFreeDayOverlay.Show(this) },
            new() { Text = $"日常兼职 · {Economy.CurrencyName} {Economy.LivingAllowance}", Action = () => JobsAppPage.Show(this) },
            new() { Text = "晚风小卖部 · 礼物 / 冷场牌 / 壁纸 / 陈列", Action = () => ShopAppPage.Show(this) },
            new() { Text = $"书桌陈列柜 · 已收集 {Economy.DeskProgress().Owned} / {Economy.DeskProgress().Total}", Action = () => DeskShowcase.Show(this) },
            new() { Text = SidePlay.BarOpen ? "酒吧驻唱 · 跟拍上台" : $"酒吧驻唱 · 走到第 {SidePlay.Bar.FromChapter} 章后开门", Action = () => BarSingGame.Show(this), Enabled = SidePlay.BarOpen },
            new() { Text = SidePlay.LetterOpen ? "深夜听雨写信" : $"深夜听雨写信 · 走到第 {SidePlay.Letter.FromChapter} 章后可写", Action = () => RainLetterGame.Show(this), Enabled = SidePlay.LetterOpen },
        };
        MenuDrawer.Show(this, "生活", "自由活动日可以自己安排。兼职攒生活费，小卖部把日子过具体，书桌把留下的东西摆好。", entries);
    }

    private void OpenMemoryDrawer()
    {
        var entries = new System.Collections.Generic.List<MenuDrawer.Entry>
        {
            new() { Text = "这一路 · 进度 / 节奏 / 下一步", Action = () => JourneyPanel.Show(this) },
            new() { Text = "剧情树 · 章节与四种后来", Action = () => StoryTree.Show(this) },
            new() { Text = "回忆画廊 · 画面 / 后来 / 歌 / 信 / 备忘", Action = () => MemoryGallery.Show(this) },
            new() { Text = "没发出去的青春 · 深夜备忘汇总", Action = () => MidnightMemoAppPage.ShowArchive(this) },
            new() { Text = "成就 · 这一路点亮的印子", Action = () => AchievementsScreen.Show(this) },
            new() { Text = "回廊 · 走过的画面", Action = () => GalleryPanel.Show(this) },
            new() { Text = "留声机 · 这一路的旋律", Action = () => Jukebox.Show(this) },
            new() { Text = SidePlay.HasLetter ? "深夜的信 · 再读一遍" : "深夜的信 · 还没有写完的信", Action = () => RainLetterGame.ShowArchive(this) },
        };
        MenuDrawer.Show(this, "回忆", "总览、画廊、歌单——这一路留下的，都在这儿。", entries);
    }

    private void OpenArchiveDrawer()
    {
        var entries = new System.Collections.Generic.List<MenuDrawer.Entry>
        {
            new() { Text = "存档槽 · 手动读档 / 存档", Action = () => SaveSlots.ShowPanel(this) },
            new() { Text = "选择章节 · 跳到走过的章（含旅行篇）", Action = () =>
            {
                var g = GameManager.Instance;
                int max = g.Cleared || g.FurthestChapter >= 99 ? 99 : g.FurthestChapter;
                ChapterJump.ShowPanel(this, max);
            } },
        };
        MenuDrawer.Show(this, "档案", "继续直进当前章；想重玩某一段，从这里选章。剧情树在「回忆」纸签里。", entries);
    }

    /// <summary>
    /// R1·H3：10 分钟玩法轨——少对白，直接摸冷场 / 骑行 / 台球 / 窗雾 / 手机。
    /// 练习入口可忽略章节锁，不改剧情账。
    /// </summary>
    private void OpenPlayTrack()
    {
        var entries = new System.Collections.Generic.List<MenuDrawer.Entry>
        {
            new()
            {
                Text = "① 冷场保卫战 · 练习桌（约 3 分钟）",
                Action = () => ColdPlay.LaunchPractice(this),
            },
            new()
            {
                Text = "② 公路骑行 · 练习程（约 2 分钟）",
                Action = () => TimeMachine.Launch(this, "ride", ignoreUnlock: true),
            },
            new()
            {
                Text = "③ 台球 · 随便打一局",
                Action = OnCueFreePressed,
            },
            new()
            {
                Text = "④ 窗雾连城 · 拖一把就懂",
                Action = () => TimeMachine.Launch(this, "fog", ignoreUnlock: true),
            },
            new()
            {
                Text = "⑤ 手机社交 · 从背包掏出来",
                Action = () =>
                {
                    var bag = new Backpack();
                    AddChild(bag);
                    bag.Open();
                },
            },
            new()
            {
                Text = "⑥ 时光机 · 自己挑一段",
                Action = () => TimeMachine.Show(this),
            },
        };
        MenuDrawer.Show(this, "10 分钟玩法轨",
            "给面试和试玩：先摸系统，少听对白。练习桌 / 骑行 / 窗雾不改正式剧情进度。",
            entries);
    }

    /// <summary>E1：作品集口播脊骨——先 90 秒五步，再展开长分镜。</summary>
    private void OpenDemoReel()
    {
        var gs = GameSettings.Instance;
        if (gs != null && !gs.ShowcaseHints)
        {
            gs.ShowcaseHints = true;
            gs.Save();
        }

        void Jump(int chapter)
        {
            var gm = GameManager.Instance;
            if (gm == null)
                return;
            if (gm.HasSaveFile())
                gm.LoadGame();
            gm.ChangeSceneWithTransition(ChapterJump.ScenePath(chapter), chapter);
        }

        var liveReady = CharacterLive2D.HasOfficialModel(CharacterLive2D.Who.Jie)
            || CharacterLive2D.HasOfficialModel(CharacterLive2D.Who.Luxun);
        string coldLabel = liveReady
            ? "⑥ 冷场保卫战 · 约会章（Live2D 已挂）"
            : "⑥ 冷场保卫战 · 约会章（旁观者 L2；Live2D 槽已接）";

        var entries = new System.Collections.Generic.List<MenuDrawer.Entry>
        {
            // —— 90 秒主轨 ——
            new()
            {
                Text = "① 90s · 跳章图例（组件标签）",
                Action = () =>
                {
                    int max = GameManager.Instance?.FurthestChapter ?? 99;
                    if (max < 0) max = 99;
                    ChapterJump.ShowPanel(this, max >= 99 ? 99 : Math.Max(max, 18));
                },
            },
            new()
            {
                Text = "② 90s · 公路目标条（练习程）",
                Action = () => TimeMachine.Launch(this, "ride", ignoreUnlock: true),
            },
            new()
            {
                Text = "③ 90s · 冷场练习桌（分账 / S / 公式）",
                Action = () => ColdPlay.LaunchPractice(this),
            },
            new()
            {
                Text = "④ 90s · 这一路（回声 / 今日 / 可刷口）",
                Action = () => JourneyPanel.Show(this),
            },
            new()
            {
                Text = "⑤ 90s · 关系养成（今日一屏）",
                Action = () => CultivatePanel.Show(this),
            },
            // —— 长分镜 ——
            new() { Text = "— 以下为加长分镜 —", Action = () => { }, Enabled = false },
            new() { Text = "⑥ QQ 空间 · 第五章", Action = () => Jump(5) },
            new() { Text = "⑦ 台球 · 第九章", Action = () => Jump(9) },
            new() { Text = "⑧ 公路剧情 · 第十二章", Action = () => Jump(12) },
            new() { Text = "⑨ 开黑 · 第十五章", Action = () => Jump(15) },
            new() { Text = "⑩ 蒙太奇 · 第十六章", Action = () => Jump(16) },
            new() { Text = coldLabel.Replace("⑥", "⑪"), Action = () => Jump(18) },
            new() { Text = "⑫ 旅行南昌 · 第十九章", Action = () => Jump(19) },
            new() { Text = "⑬ 潮水 / 合订 · 第二十一章", Action = () => Jump(21) },
            new()
            {
                Text = TravelScrapbook.HasAnyPage(GameManager.Instance)
                    ? "合订手账 · 直接翻"
                    : "合订手账 · 走完旅行后解锁",
                Action = () => TravelScrapbook.Open(this, markRead: false),
                Enabled = TravelScrapbook.HasAnyPage(GameManager.Instance),
            },
            new()
            {
                Text = "设置 · 作品集演示开关",
                Action = () => GameManager.Instance.ChangeSceneWithTransition("res://scenes/ui/settings/settings.tscn"),
            },
        };
        MenuDrawer.Show(this, "作品集 · 90 秒 + 加长",
            "已打开结构/组件旁白。前五步约 90 秒口播；后面是加长分镜。建议录前另开档。",
            entries);
    }

    private void OnStartGamePressed()
    {
        if (GameManager.Instance.HasSaveFile())
        {
            bool secondRun = HasSecondRun();
            ConfirmHost.Ask(
                secondRun ? "confirm.ngplus_title" : "confirm.newgame_title",
                secondRun ? "confirm.ngplus_body" : "confirm.newgame_body",
                StartNewGame,
                okKey: secondRun ? "confirm.ngplus_yes" : "confirm.newgame_yes",
                cancelKey: "confirm.newgame_no");
            return;
        }

        StartNewGame();
    }

    private static bool HasSecondRun()
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return false;
        if (gm.Cleared)
            return true;
        for (int i = 1; i <= 4; i++)
            if (gm.HasChoice($"ending_seen_{i}"))
                return true;
        return false;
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
    /// 点击"继续游戏"→ 读取存档，直接回到上次停下的章节。
    /// 已经走到结算页的存档，则回到结算页；章节重玩仍从玩法里的时光机进入。
    /// </summary>
    private void OnContinueGamePressed()
    {
        GD.Print("→ 继续游戏");
        var gm = GameManager.Instance;
        bool loaded = gm.LoadGame();
        if (!loaded)
        {
            DialogueManager.Instance?.ShowMetaToast("没读到存档", "存档可能坏了。可以开始新的一局，或从档案里换一个槽。");
            return;
        }

        if (gm.CurrentChapter == 99)
        {
            // 通关档：合订 / 时光机抢前排，结局页与演示轨垫后
            bool hasScrap = TravelScrapbook.HasAnyPage(gm);
            var entries = new System.Collections.Generic.List<MenuDrawer.Entry>
            {
                new()
                {
                    Text = hasScrap ? "★ 旅行合订 · 再翻一页" : "旅行合订（尚无页）",
                    Action = () => TravelScrapbook.Open(this, markRead: false),
                    Enabled = hasScrap,
                },
                new() { Text = "★ 时光机 · 挑一段再玩", Action = () => TimeMachine.Show(this) },
                new()
                {
                    Text = "重看结局页",
                    Action = () => gm.ChangeSceneWithTransition("res://scenes/ui/demo_end/demo_end.tscn", 99),
                },
                new() { Text = "作品集 · 90 秒演示轨", Action = OpenDemoReel },
            };
            MenuDrawer.Show(this, "这一路已经走到后来",
                "合订与时光机在上面。也可以重看结局，或按演示轨再走关键段。", entries);
            return;
        }
        gm.ChangeSceneWithTransition(ChapterJump.ScenePath(gm.CurrentChapter), gm.CurrentChapter);
    }

    /// <summary>台球系列赛（三局两胜）：局间报比分，拿下系列赛点亮回廊隐藏格</summary>
    private int seriesMe, seriesHer;
    private bool seriesRunning;

    /// <summary>随便打一局：只记自由局胜场，不进系列赛</summary>
    private void OnCueFreePressed()
    {
        if (seriesRunning)
            return;
        var game = new BilliardGame
        {
            Mode = BilliardMode.Free,
            AiTier = CurrentBilliardAiTier(),
            Name = "BilliardFree",
        };
        AddChild(game);
        game.Closed += () =>
        {
            int r = game.LastResult;
            game.QueueFree();
            if (r < 0)
                return;
            if (r == 0)
            {
                var gm = GameManager.Instance;
                gm?.RecordChoice("billiard_free_wins", Math.Max(0, gm.GetChoice("billiard_free_wins")) + 1);
            }
            string line = r switch
            {
                0 => "这一杆你拿下了。想再打，随时再约。",
                1 => "这一杆她收了。再来一杆？",
                _ => "平局。再约一桌？",
            };
            DialogueManager.Instance?.ShowMetaToast("台球 · 随便打一局", line);
        };
        game.Open();
    }

    /// <summary>目标局：单局明确目标「先赢这一局」，达成才记账</summary>
    private void OnCueGoalPressed()
    {
        if (seriesRunning)
            return;
        DialogueManager.Instance?.ShowMetaToast("目标局", "这一局只许赢。平了、输了都不算达成。");
        var game = new BilliardGame
        {
            Mode = BilliardMode.Goal,
            AiTier = CurrentBilliardAiTier(),
            Name = "BilliardGoal",
        };
        AddChild(game);
        game.Closed += () =>
        {
            int r = game.LastResult;
            game.QueueFree();
            if (r < 0)
                return;
            if (r == 0)
            {
                var gm = GameManager.Instance;
                gm?.RecordChoice("billiard_goal_wins", Math.Max(0, gm.GetChoice("billiard_goal_wins")) + 1);
                DialogueManager.Instance?.ShowMetaToast("目标达成", "这一局你先把桌面清明白了。");
            }
            else
            {
                DialogueManager.Instance?.ShowMetaToast("目标局",
                    r == 1 ? "她先收了。再约一次。" : "平局不算。再来。");
            }
        };
        game.Open();
    }

    private void OnCueSeriesPressed()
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
        var game = new BilliardGame
        {
            Mode = BilliardMode.Series,
            AiTier = CurrentBilliardAiTier(),
            Name = "BilliardSeries",
        };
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
                        $"总比分 {score}。回廊里亮了一格新的画。想再约，玩法抽屉里还有。");
                }
                else
                {
                    DialogueManager.Instance?.ShowMetaToast("系列赛",
                        $"总比分 {score}。她收了杆。想再约，玩法抽屉里还有。");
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

    private BilliardAiTier CurrentBilliardAiTier()
    {
        int saved = GameManager.Instance?.GetChoice("billiard_ai_tier") ?? -1;
        return saved is >= 0 and <= 2 ? (BilliardAiTier)saved : BilliardAiTier.Skilled;
    }

    private static string AiTierName(BilliardAiTier tier) => tier switch
    {
        BilliardAiTier.Casual => "随手",
        BilliardAiTier.Expert => "认真",
        _ => "稳手",
    };

    private void OnCuePuzzleBookPressed() =>
        Callable.From(OpenCuePuzzleBook).CallDeferred();

    /// <summary>「这一路」等外部入口直开残局簿（不经过玩法抽屉）。</summary>
    public void OpenCuePuzzleBookFromOutside() =>
        Callable.From(OpenCuePuzzleBook).CallDeferred();

    private void OpenCuePuzzleBook()
    {
        var entries = new System.Collections.Generic.List<MenuDrawer.Entry>();

        foreach (var puzzle in BilliardData.Data.Puzzles)
        {
            var picked = puzzle;
            bool cleared = GameManager.Instance?.HasChoice($"billiard_puzzle_{picked.Id}") == true;
            entries.Add(new MenuDrawer.Entry
            {
                Text = $"{(cleared ? "✓ " : "　")}{picked.Difficulty} · {picked.Title} · {picked.GoalPreview}（限 {picked.ShotLimit} 杆）",
                Action = () => LaunchPuzzle(picked),
            });
        }

        MenuDrawer.Show(this, "台球残局簿",
            "胜负：限杆内清自己的球再收黑八。可反复刷手感，解完记进簿；不改剧情账。", entries);
    }

    private void LaunchPuzzle(BilliardData.Puzzle puzzle)
    {
        if (puzzle == null || seriesRunning)
            return;
        var game = new BilliardGame
        {
            Mode = BilliardMode.Puzzle,
            PuzzleId = puzzle.Id,
            AiTier = CurrentBilliardAiTier(),
            Name = "BilliardPuzzle",
        };
        AddChild(game);
        game.Closed += () =>
        {
            int r = game.LastResult;
            bool retry = game.RetryRequested;
            game.QueueFree();
            if (retry)
            {
                Callable.From(() => LaunchPuzzle(puzzle)).CallDeferred();
                return;
            }
            if (r == 0)
            {
                GameManager.Instance?.RecordChoice($"billiard_puzzle_{puzzle.Id}", 1);
                DialogueManager.Instance?.ShowMetaToast("残局解开了", $"《{puzzle.Title}》这一页，已经轻轻夹回簿里。");
            }
            else if (r == 1)
            {
                DialogueManager.Instance?.ShowMetaToast("这页还没解开",
                    $"《{puzzle.Title}》没有在规则内完成。回到残局簿就能再试。");
            }
            // 不论成败都回到残局簿，少绕「玩法 → 残局簿」一层
            Callable.From(OpenCuePuzzleBook).CallDeferred();
        };
        game.Open();
    }

    private void AddContinueHint(GameManager gm)
    {
        if (gm == null || continueButton == null)
            return;
        var box = continueButton.GetParent() as VBoxContainer;
        if (box == null || box.GetNodeOrNull("ContinueHint") != null)
            return;

        bool coldOpen = gm.HasChoice("ch18_cold") || gm.Cleared
            || ChapterJump.StoryRank(gm.FurthestChapter) >= ChapterJump.StoryRank(ChapterJump.DateChapter);
        bool cueOpen = gm.HasChoice("ch09_billiard") || gm.Cleared
            || ChapterJump.StoryRank(gm.FurthestChapter) >= ChapterJump.StoryRank(9);
        var today = Time.GetDateDictFromSystem();
        string day = $"{today["year"].AsInt32():D4}{today["month"].AsInt32():D2}{today["day"].AsInt32():D2}";
        int puzzleLeft = 0;
        if (cueOpen)
        {
            foreach (var puzzle in BilliardData.Data.Puzzles)
                if (!gm.HasChoice($"billiard_puzzle_{puzzle.Id}"))
                    puzzleLeft++;
        }
        var next = NumericData.NextStage(gm.Growth);

        string text;
        System.Action open;
        bool scrap = TravelScrapbook.HasAnyPage(gm);
        int ch = gm.CurrentChapter;
        bool cleared = gm.Cleared || ch >= 99;

        // 通关档：合订 / 时光机副文案抢眼
        if (cleared)
        {
            text = scrap
                ? "合订可翻 · 时光机也能再挑一段"
                : "时光机 · 挑一段再玩一会儿";
            open = scrap
                ? () => TravelScrapbook.Open(this, markRead: false)
                : () => TimeMachine.Show(this);
        }
        // 约会档
        else if (ch >= 17 && ch <= 18)
        {
            text = ch == 18
                ? "玻璃房子还亮着 · 点继续接着坐"
                : "约会还没走完 · 点继续接着去";
            open = OnContinueGamePressed;
        }
        // 旅行档
        else if (ch >= 19 && ch <= 21)
        {
            text = ch switch
            {
                19 => "南昌夜里还没散 · 点继续接着走",
                20 => "赣江还在等合影 · 点继续",
                _ => "潮水线还没走到头 · 点继续",
            };
            open = OnContinueGamePressed;
        }
        // 公路 / 十里长亭
        else if (ch >= 12 && ch <= 13)
        {
            text = ch == 12
                ? "省道还在往南 · 章内有目标可勾"
                : "十里长亭还没说完 · 点继续";
            open = OnContinueGamePressed;
        }
        // 探索向章节：点明「有可点目标」，别被当成纯对白
        else if (ch is 2 or 3 or 4 or 9)
        {
            text = ch switch
            {
                2 => "宿舍还有可点的地方 · 目标在左上",
                3 => "天平那一幕还在等 · 点继续",
                4 => "星月广场 · 先走一圈再见面",
                _ => "球房热点还开着 · 点继续",
            };
            open = OnContinueGamePressed;
        }
        // 合订可翻时给一句；作品集演示不再单占一颗主按钮（已收进「玩法」）
        else if (scrap)
        {
            text = "旅行合订可翻 · 玩法里还能再坐一会儿";
            open = () => TravelScrapbook.Open(this, markRead: false);
        }
        else if (coldOpen && !gm.HasChoice($"daily_done_{day}"))
        {
            text = "今天还没赴的饭局";
            open = OnDailyPressed;
        }
        else if (puzzleLeft > 0)
        {
            text = $"残局簿还剩 {puzzleLeft} 页";
            open = OpenCuePuzzleBook;
        }
        else if (next != null)
        {
            text = $"距《{next.Title}》还差 {next.Min - gm.Growth} 点";
            open = () => DialogueManager.Instance?.ShowMetaToast("成长", text);
        }
        else
        {
            return;
        }

        var hint = new Button
        {
            Name = "ContinueHint",
            Text = text,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(0, 24),
            Flat = true,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        };
        hint.AddThemeFontSizeOverride("font_size", 16);
        var quiet = new StyleBoxEmpty();
        hint.AddThemeStyleboxOverride("normal", quiet);
        hint.AddThemeStyleboxOverride("hover", quiet);
        hint.AddThemeStyleboxOverride("pressed", quiet);
        hint.AddThemeStyleboxOverride("focus", quiet);
        hint.AddThemeColorOverride("font_color", new Color(0.42f, 0.32f, 0.22f, 0.72f));
        hint.AddThemeColorOverride("font_hover_color", new Color(0.32f, 0.22f, 0.14f, 0.92f));
        hint.AddThemeColorOverride("font_pressed_color", new Color(0.32f, 0.22f, 0.14f, 0.92f));
        hint.Pressed += () => open();
        box.AddChild(hint);
        var subtitle = box.GetNodeOrNull<Label>("Subtitle");
        int insertAt = subtitle != null ? subtitle.GetIndex() + 1 : 2;
        box.MoveChild(hint, insertAt);
    }

    private static readonly Color DiaryInk = new(0x3A / 255f, 0x2F / 255f, 0x28 / 255f);
    private static readonly Color DiaryInkHover = new(0.16f, 0.11f, 0.08f);

    /// <summary>左页主菜单：无框暖墨字，悬停/焦点只留细下划线。</summary>
    private static void StyleDiaryInkButton(Button button, bool primary)
    {
        if (button == null)
            return;

        button.Flat = true;
        button.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        button.CustomMinimumSize = new Vector2(0, primary ? 50 : 46);
        button.MouseDefaultCursorShape = CursorShape.PointingHand;

        var empty = new StyleBoxEmpty
        {
            ContentMarginLeft = 18,
            ContentMarginRight = 18,
            ContentMarginTop = 8,
            ContentMarginBottom = 10,
        };
        foreach (string key in new[] { "normal", "hover", "pressed", "focus", "disabled" })
            button.AddThemeStyleboxOverride(key, empty);

        var idle = primary ? DiaryInk : new Color(DiaryInk.R, DiaryInk.G, DiaryInk.B, 0.86f);
        button.AddThemeColorOverride("font_color", idle);
        button.AddThemeColorOverride("font_hover_color", DiaryInkHover);
        button.AddThemeColorOverride("font_pressed_color", DiaryInkHover);
        button.AddThemeColorOverride("font_focus_color", DiaryInkHover);
        button.AddThemeFontSizeOverride("font_size", primary ? 32 : 28);
        WireInkUnderline(button);
    }

    /// <summary>悬停或键盘焦点时，在字下画出一条淡墨线。</summary>
    private static void WireInkUnderline(Button button)
    {
        if (button.GetNodeOrNull("InkUnderline") != null)
            return;

        var line = new ColorRect
        {
            Name = "InkUnderline",
            Color = new Color(0.45f, 0.34f, 0.22f, 0f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        button.AddChild(line);

        void LayoutLine()
        {
            float width = Mathf.Max(28f, button.Size.X - 28f);
            line.Size = new Vector2(width, 1.6f);
            line.Position = new Vector2((button.Size.X - width) * 0.5f, button.Size.Y - 7f);
        }

        void SetLineVisible(bool on)
        {
            var color = line.Color;
            color.A = on ? 0.72f : 0f;
            line.Color = color;
        }

        button.Resized += LayoutLine;
        LayoutLine();
        button.MouseEntered += () => SetLineVisible(true);
        button.MouseExited += () =>
        {
            if (!button.HasFocus())
                SetLineVisible(false);
        };
        button.FocusEntered += () => SetLineVisible(true);
        button.FocusExited += () =>
        {
            if (!button.IsHovered())
                SetLineVisible(false);
        };
    }

    /// <summary>左页底栏一行淡墨入口：玩法 / 养成 / 生活 / 回忆 / 档案。</summary>
    private void BuildSecondaryNav()
    {
        var row = new HBoxContainer
        {
            Name = "SecondaryNav",
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        row.AddThemeConstantOverride("separation", 8);
        row.SetAnchorsPreset(LayoutPreset.TopLeft);
        // 钉在左页纸面下沿，避开订口与页边
        row.AnchorLeft = 0.07f;
        row.AnchorRight = 0.43f;
        row.AnchorTop = 0.868f;
        row.AnchorBottom = 0.868f;
        row.OffsetLeft = 0;
        row.OffsetRight = 0;
        row.OffsetTop = 0;
        row.OffsetBottom = 42;
        AddChild(row);

        (string Label, System.Action Open)[] items =
        {
            ("玩法", OpenPlayDrawer),
            ("养成", () => CultivatePanel.Show(this)),
            ("生活", OpenLifeDrawer),
            ("回忆", OpenMemoryDrawer),
            ("档案", OpenArchiveDrawer),
        };

        for (int i = 0; i < items.Length; i++)
        {
            if (i > 0)
            {
                var dot = new Label
                {
                    Text = "·",
                    MouseFilter = MouseFilterEnum.Ignore,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                dot.AddThemeFontSizeOverride("font_size", 20);
                dot.AddThemeColorOverride("font_color", new Color(0.42f, 0.32f, 0.22f, 0.48f));
                row.AddChild(dot);
            }

            var spec = items[i];
            var item = new Button
            {
                Name = "Nav_" + spec.Label,
                Text = spec.Label,
                Flat = true,
                FocusMode = FocusModeEnum.All,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 36),
            };
            var empty = new StyleBoxEmpty
            {
                ContentMarginLeft = 6,
                ContentMarginRight = 6,
                ContentMarginTop = 4,
                ContentMarginBottom = 6,
            };
            foreach (string key in new[] { "normal", "hover", "pressed", "focus", "disabled" })
                item.AddThemeStyleboxOverride(key, empty);
            item.AddThemeFontSizeOverride("font_size", 20);
            item.AddThemeColorOverride("font_color", new Color(0.42f, 0.32f, 0.22f, 0.82f));
            item.AddThemeColorOverride("font_hover_color", DiaryInk);
            item.AddThemeColorOverride("font_pressed_color", DiaryInkHover);
            item.AddThemeColorOverride("font_focus_color", DiaryInk);
            item.Pressed += () => spec.Open();
            row.AddChild(item);
            WireInkUnderline(item);
        }
    }

    /// <summary>把「开始游戏」那套纸笺按钮样式抄给动态按钮，悬停不再掉进引擎默认深灰。</summary>
    private static void ApplyMenuButtonChrome(Button target, Button template)
    {
        if (target == null || template == null)
            return;
        foreach (string key in new[] { "normal", "hover", "pressed", "focus" })
        {
            var style = template.GetThemeStylebox(key);
            if (style != null)
                target.AddThemeStyleboxOverride(key, style);
        }
        var font = template.GetThemeFont("font");
        if (font != null)
            target.AddThemeFontOverride("font", font);
        target.AddThemeColorOverride("font_color", template.GetThemeColor("font_color"));
        target.AddThemeColorOverride("font_hover_color", template.GetThemeColor("font_hover_color"));
        target.AddThemeColorOverride("font_pressed_color", template.GetThemeColor("font_pressed_color"));
        target.AddThemeColorOverride("font_focus_color", template.GetThemeColor("font_focus_color"));
    }

    private void OnDailyPressed() => ColdPlay.LaunchDaily(this);

    /// <summary>自由挑战：五波之后冷场返场，直到气氛见底；最佳评级与卡册、成长补差额都记账</summary>
    private void OnColdFreePressed() => ColdPlay.LaunchFree(this);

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

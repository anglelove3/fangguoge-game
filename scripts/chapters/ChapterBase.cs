using Godot;
using System;

/// <summary>
/// 章节基类 —— 所有章节都继承这个类
///
/// 【Day 2 核心知识点 - C# 继承】
/// 继承就像"模板"：
///   - ChapterBase 定义了所有章节共有的功能（标题、返回按钮、自动存档）
///   - 具体章节（Prologue、Chapter01...）继承它，只需写自己特有的内容
///   - 就像"人类"定义了"会呼吸"，"学生"继承"人类"后还多了"会学习"
///
/// 使用方法：
///   1. 创建新章节脚本时，把 : Control 改成 : ChapterBase
///   2. 重写 OnChapterReady() 写章节特有逻辑
///   3. 在 .tscn 中设置 ChapterTitle 和 ChapterSubtitle
/// </summary>
public partial class ChapterBase : Control
{
    // ========== 可在编辑器中设置的参数 ==========
    // [Export] 让变量出现在 Godot 编辑器的属性面板中
    [Export]
    public string ChapterTitle { get; set; } = "";  // 章节标题

    [Export]
    public string ChapterSubtitle { get; set; } = ""; // 章节副标题

    [Export]
    public int ChapterIndex { get; set; } = 0;      // 章节编号

    // ========== 节点引用（子类可以访问） ==========
    protected Label titleLabel;    // 标题文字
    protected Label subtitleLabel; // 副标题
    private Tween titleCardTween;
    protected CanvasLayer hudLayer; // 常驻 HUD 层（返回/背包）——压在所有全屏模态之上
    protected Button backButton;   // 返回菜单按钮
    protected Button bagButton;    // 背包按钮（第十五轮：左上角常驻）

    // ========== Godot 生命周期 ==========

    /// <summary>顶部提示统一降调（第三轮 F7）：字号压到 19、降低描边、半透明白</summary>
    private void ApplyHintStyle()
    {
        var hint = GetNodeOrNull<Label>("HintLabel");
        if (hint == null)
            return;
        hint.AddThemeFontSizeOverride("font_size", 20);
        hint.AddThemeConstantOverride("outline_size", 8);
        hint.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.05f, 0.03f, 0.75f));
        hint.Modulate = new Color(1f, 0.96f, 0.88f, 0.92f);
    }

    // ==================== 镜头呼吸（第三轮沉浸感 S1） ====================
    // 对白进行中背景缓慢推近 3%（Ken Burns 式呼吸），对话结束缓缓拉回——
    // 静态画面立刻有「活着」的感觉。全章统一生效，不需要各章各写。
    private TextureRect breathBg;      // 被呼吸的背景（场景里的 Background 节点）
    private Tween breathTween;
    private bool breathIn;

    /// <summary>对白进行 → 缓缓推近；松开 → 拉回（基类统一每帧喂，子类不用管）</summary>
    protected void TickBreath()
    {
        if (breathBg == null)
        {
            breathBg = GetNodeOrNull<TextureRect>("Background");
            if (breathBg == null)
                return;
            // 以中心为缩放原点
            breathBg.PivotOffset = GetViewportRect().Size / 2f;
        }

        // 第三轮反馈：呼吸感只在关键章（天平/星月/还想再见/十里长亭/爱就梭哈）——所有章都晃会腻
        // 薄章（1/6/7）也给一点呼吸，减轻「纯点点点」的静止感
        // v1.27：长对白中段 ch08/10/11 也开呼吸，减轻死图感
        if (GameSettings.Instance?.ReduceMotion == true)
        {
            breathTween?.Kill();
            breathTween = null;
            breathIn = false;
            breathBg.Scale = Vector2.One;
            return;
        }
        bool breathChapter = ChapterIndex is 1 or 3 or 4 or 5 or 6 or 7 or 8 or 9 or 10 or 11 or 13 or 14 or 15 or 16 or 17 or 18 or 19 or 20 or 21;
        bool talking = breathChapter && DialogueManager.Instance != null && DialogueManager.Instance.IsBusy;
        if (talking != breathIn)
        {
            breathIn = talking;
            breathTween?.Kill();
            breathTween = CreateTween();
            breathTween.SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
            // 推近时慢（9 秒，不抢戏），拉回时更慢（12 秒）
            breathTween.TweenProperty(breathBg, "scale",
                talking ? new Vector2(1.03f, 1.03f) : Vector2.One,
                talking ? 9.0 : 12.0);
        }
    }

    // 第三轮沉浸感 S1：基类统一驱动镜头呼吸。
    // 子类若 override _Process 记得 base._Process（各章早就是这么写的）。
    public override void _Process(double delta)
    {
        TickBreath();
    }


    /// <summary>
    /// 章节主题 BGM（v1.25 双主打）：
    /// 前女友线=ExTheme / 撕裂=ExDark；重逢后=SunTheme；约会=SunDate；旅行=SunTravel。
    /// 章内剧情可自行覆盖（这份只是进章时的底）
    /// </summary>
    private void StartChapterBgm()
    {
        string bgm = BgmFor(ChapterIndex);
        if (!string.IsNullOrEmpty(bgm))
            AudioManager.Instance?.PlayBgm(bgm, -16f, 2.2f);
    }

    /// <summary>章号 → 进章时的底曲（抽成 static：预载下一章时也要用同一张表）</summary>
    public static string BgmFor(int chapterIndex) => chapterIndex switch
    {
        0 => AudioManager.BgmExTheme,       // 序章：立前女友主题
        1 => AudioManager.BgmExTheme,       // 寄居蟹：相遇日常
        2 => AudioManager.BgmExDark,        // 一千公里：深夜等消息
        3 => AudioManager.BgmExTheme,       // 天平：开场平静，后段章内切 ExDark
        4 => AudioManager.BgmExDark,        // 星月：告别
        5 => AudioManager.BgmExDark,        // 晚安：分手当夜
        6 => AudioManager.BgmExDark,        // 手滑：凌晨
        7 => AudioManager.BgmExTheme,       // 碧蓝蓝天：暗版收束前的透气
        8 => AudioManager.BgmExDark,        // 放过自己：碰杯后静默再接小太阳
        9 => AudioManager.BgmExDark,        // 三点水：雨夜旧伤
        10 => AudioManager.BgmExTheme,      // 还想再见：婚宴回忆，夜里再切 ExDark
        11 => AudioManager.BgmSunTheme,     // 置顶：正式接现女友线
        12 => AudioManager.BgmSunTravel,    // 向南：公路开阔
        13 => AudioManager.BgmSunTheme,     // 十里长亭：落地
        14 => AudioManager.BgmSunTheme,     // 爱就梭哈
        15 => AudioManager.BgmSunTheme,     // 那束光
        16 => AudioManager.BgmSunTheme,     // 今天天气晴
        17 => AudioManager.BgmSunTheme,     // 后来：向前看（可极轻 Ex 回声）
        18 => AudioManager.BgmSunDate,      // 约会：近、并肩
        19 => AudioManager.BgmSunTravel,    // 旅行·去南昌
        20 => AudioManager.BgmSunTravel,    // 旅行·赣江的夜
        21 => "",                           // 旅行·潮水：先海风，对白后再起小太阳
        _ => "",
    };

    /// <summary>
    /// 章节环境音映射（第三轮 S2）：这个房间的声音。
    /// 深夜章=虫鸣低吟；白天章=街道人气；雨章=雨声；骑行/送别=风。
    /// 音量统一压 -20dB 上下垫底（感受得到空间，不抢 BGM）。
    /// </summary>
    private void StartChapterAmbience()
    {
        // 空映射也要淡出旧氛围音，避免夜市/风雨垫到下一章或菜单底
        // 序章 BGM 偏轻，环境音再压一档，避免听成「歌里有杂音」
        string amb = AmbienceFor(ChapterIndex) ?? "";
        // 室内章把环境音再压一档，避免街道垫底糊住 BGM
        float ambDb = ChapterIndex switch
        {
            0 => -34f,
            1 => -36f,
            2 => -33f,
            _ => -27f,
        };
        AudioManager.Instance?.PlayAmbience(amb, ambDb, string.IsNullOrEmpty(amb) ? 1.2f : 2.5f);
    }

    /// <summary>夜章标题改成暖奶油/金色，并垫一层淡纸，避免深褐字叠在黑夜里看不清。</summary>
    private void ApplyNightTitleContrast()
    {
        if (ChapterIndex is not (0 or 2 or 9 or 15))
            return;
        var cream = new Color(1.00f, 0.94f, 0.78f, 1f);
        var gold = new Color(0.96f, 0.82f, 0.48f, 1f);
        if (titleLabel != null)
        {
            titleLabel.AddThemeColorOverride("font_color", cream);
            titleLabel.AddThemeColorOverride("font_outline_color", new Color(0.12f, 0.08f, 0.04f, 0.92f));
            titleLabel.AddThemeConstantOverride("outline_size", 10);
        }
        if (subtitleLabel != null)
        {
            subtitleLabel.AddThemeColorOverride("font_color", gold);
            subtitleLabel.AddThemeColorOverride("font_outline_color", new Color(0.10f, 0.07f, 0.04f, 0.88f));
            subtitleLabel.AddThemeConstantOverride("outline_size", 8);
        }
        if (GetNodeOrNull<ColorRect>("NightTitleScrim") != null)
            return;
        var scrim = new ColorRect
        {
            Name = "NightTitleScrim",
            Color = new Color(0.10f, 0.07f, 0.04f, 0.38f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        scrim.AnchorLeft = 0.5f;
        scrim.AnchorRight = 0.5f;
        scrim.AnchorTop = titleLabel?.AnchorTop ?? 0.42f;
        scrim.AnchorBottom = scrim.AnchorTop;
        scrim.OffsetLeft = -560;
        scrim.OffsetRight = 560;
        scrim.OffsetTop = (titleLabel?.OffsetTop ?? -130f) - 18f;
        scrim.OffsetBottom = (subtitleLabel?.OffsetBottom ?? 120f) + 18f;
        AddChild(scrim);
        if (titleLabel != null)
            MoveChild(scrim, titleLabel.GetIndex());
    }

    /// <summary>进章时标题像墨在纸上慢慢显影：先标题、副题稍后跟上。</summary>
    private void FadeInChapterTitles()
    {
        if (titleLabel == null && subtitleLabel == null)
            return;

        bool calm = GameSettings.Instance?.ReduceMotion == true;
        var scrim = GetNodeOrNull<CanvasItem>("NightTitleScrim");
        if (calm)
        {
            if (titleLabel != null)
                titleLabel.Modulate = Colors.White;
            if (subtitleLabel != null)
                subtitleLabel.Modulate = Colors.White;
            if (scrim != null)
                scrim.Modulate = Colors.White;
            return;
        }

        if (titleLabel != null)
            titleLabel.Modulate = new Color(1, 1, 1, 0);
        if (subtitleLabel != null)
            subtitleLabel.Modulate = new Color(1, 1, 1, 0);
        if (scrim != null)
            scrim.Modulate = new Color(1, 1, 1, 0);

        titleCardTween?.Kill();
        titleCardTween = CreateTween();
        titleCardTween.SetParallel(true);
        titleCardTween.SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Sine);
        if (titleLabel != null)
            titleCardTween.TweenProperty(titleLabel, "modulate:a", 1.0f, 0.78f);
        if (subtitleLabel != null)
            titleCardTween.TweenProperty(subtitleLabel, "modulate:a", 1.0f, 0.86f).SetDelay(0.18f);
        if (scrim != null)
            titleCardTween.TweenProperty(scrim, "modulate:a", 1.0f, 0.72f);

        AudioManager.Instance?.PlayPaperTurn(-18f);
    }

    /// <summary>章标题/副标题淡出；减弱动效时直接隐去。可选淡出后再回调（旅行章开场用）。</summary>
    protected void FadeOutChapterTitles(CanvasItem title, CanvasItem subtitle, float seconds = 2f, System.Action onDone = null)
    {
        titleCardTween?.Kill();
        bool calm = GameSettings.Instance?.ReduceMotion == true;
        var scrim = GetNodeOrNull<CanvasItem>("NightTitleScrim");
        if (calm)
        {
            if (title != null)
                title.Modulate = new Color(1, 1, 1, 0);
            if (subtitle != null)
                subtitle.Modulate = new Color(1, 1, 1, 0);
            if (scrim != null)
                scrim.Modulate = new Color(1, 1, 1, 0);
            if (onDone != null)
                GetTree().CreateTimer(0.05).Timeout += () => onDone();
            return;
        }

        // 各章常在 OnChapterReady 里立刻要求淡出。先把未显完的墨迹补完、停一拍，再缓缓收掉。
        float fade = Mathf.Max(seconds, 1.85f);
        var tw = CreateTween();
        tw.SetParallel(true);
        tw.TweenInterval(0.01f);
        if (title != null && title.Modulate.A < 0.99f)
            tw.TweenProperty(title, "modulate:a", 1.0f, 0.42f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        if (subtitle != null && subtitle.Modulate.A < 0.99f)
            tw.TweenProperty(subtitle, "modulate:a", 1.0f, 0.48f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        if (scrim != null && scrim.Modulate.A < 0.99f)
            tw.TweenProperty(scrim, "modulate:a", 1.0f, 0.40f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tw.Chain().TweenInterval(0.70f);
        tw.Chain();
        tw.SetParallel(true);
        if (title != null)
            tw.TweenProperty(title, "modulate:a", 0.0f, fade)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        if (subtitle != null)
            tw.TweenProperty(subtitle, "modulate:a", 0.0f, fade)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        if (scrim != null)
            tw.TweenProperty(scrim, "modulate:a", 0.0f, fade)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        if (onDone != null)
            tw.Chain().TweenCallback(Callable.From(onDone));
    }

    /// <summary>章号 → 环境音（同样抽成 static 给预载用）</summary>
    public static string AmbienceFor(int chapterIndex) => chapterIndex switch
    {
        0 => AudioManager.AmbNight,    // 序章·那首歌：深夜实验室（勿叠街道环，易像杂音）
        1 => AudioManager.AmbStreet,   // 寄居蟹：室内小馆，街道只留很轻的底
        2 => AudioManager.AmbNight,    // 一千公里：深夜宿舍室内
        3 => AudioManager.AmbNight,    // 天平：深夜
        4 => AudioManager.AmbStreet,   // 星月：广场深夜（喷泉+街道底噪）
        5 => AudioManager.AmbNight,    // 晚安：深夜
        6 => AudioManager.AmbNight,    // 手滑：凌晨
        7 => AudioManager.AmbWind,     // 碧蓝蓝天：海风
        8 => AudioManager.AmbMarket,   // 放过自己：夜市（人声+街道，2026-10-18 新增）
        9 => AudioManager.AmbRain,     // 三点水：雨夜实验室
        10 => AudioManager.AmbNight,   // 还想再见：夜里
        11 => AudioManager.AmbNight,   // 置顶：前夜
        12 => AudioManager.AmbWind,    // 向南：骑行风声
        13 => AudioManager.AmbWind,    // 十里长亭：风
        14 => AudioManager.AmbStreet,  // 爱就梭哈：校门口/校园/小馆（三月傍晚的人气）
        15 => AudioManager.AmbNight,   // 那束光：网咖通宵（夜里空调与键盘的底噪）
        16 => AudioManager.AmbRain,    // 今天天气晴：台风天的雨（尾声雨停，章内自己淡出）
        17 => AudioManager.AmbWind,    // 后来：阳台的风
        18 => AudioManager.AmbStreet,  // 约会：Moment 玻璃房子前
        19 => AudioManager.AmbStreet,  // 旅行篇·去南昌：站台与老街的人气
        20 => AudioManager.AmbStreet,  // 旅行篇·赣江的夜：清晨小馆先用人声，夜里再换江风
        21 => AudioManager.AmbWind,    // 旅行篇·潮水：海风
        _ => "",
    };

    // ==================== 下一章预载（2026-10-19 切章卡顿） ====================

    /// <summary>下一章该去哪个场景：最后一章之后是结束页</summary>
    /// <summary>故事上的下一章。约会章插在十三和十四之间，不占第十四章的编号。</summary>
    public static int NextChapterIndex(int chapterIndex) => chapterIndex switch
    {
        13 => 18,
        18 => 14,
        16 => 19,
        19 => 20,
        20 => 21,
        21 => 17,
        17 => 99,
        _ => chapterIndex + 1,
    };

    public static string NextScenePath(int chapterIndex)
    {
        int next = NextChapterIndex(chapterIndex);
        return next <= ChapterJump.LastChapter || next is 18 or 19 or 20 or 21
            ? ChapterJump.ScenePath(next)
            : "res://scenes/ui/demo_end/demo_end.tscn";
    }

    /// <summary>
    /// 进章 2.5 秒后，把"下一章"的场景 + 背景贴图 + BGM/环境音丢到后台线程解码。
    /// 这样玩家还在看本章剧情的时候，下一章已经热好了——切章那一刀就不会再卡。
    /// 用 CallDeferred 起 coroutine，避免和本章首帧的加载抢主线程。
    /// </summary>
    private async void PrefetchNextChapter()
    {
        try
        {
            await ToSignal(GetTree().CreateTimer(2.5), SceneTreeTimer.SignalName.Timeout);
        }
        catch (Exception)
        {
            return; // 等的时候本章已经被切走了（节点释放）——什么都不用做
        }

        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
            return;

        int next = NextChapterIndex(ChapterIndex);
        TransitionManager.Prefetch(NextScenePath(ChapterIndex));
        AudioManager.Instance?.PrefetchStreams(BgmFor(next), AmbienceFor(next));
    }

    /// <summary>
    /// _Ready：节点第一次出现时调用
    /// 这里做通用初始化，子类不需要重复写
    /// </summary>
    public override void _Ready()
    {
        // 查找场景中的节点（用 GetNodeOrNull 避免找不到时报错）
        titleLabel = GetNodeOrNull<Label>("ChapterTitle");
        subtitleLabel = GetNodeOrNull<Label>("ChapterSubtitle");
        backButton = GetNodeOrNull<Button>("BackButton");

        // 【第四轮反馈 2】第四、第五章的 .tscn 里压根没有 BackButton 节点，
        // 这两章永远回不了主界面。场景里没有就现造一个，样式和别章一致。
        if (backButton == null)
            backButton = BuildFallbackBackButton();

        // 设置标题文字
        if (titleLabel != null && !string.IsNullOrEmpty(ChapterTitle))
        {
            titleLabel.Text = ChapterTitle;
        }
        if (subtitleLabel != null && !string.IsNullOrEmpty(ChapterSubtitle))
        {
            subtitleLabel.Text = ChapterSubtitle;
        }
        ApplyNightTitleContrast();
        FadeInChapterTitles();

        // 绑定返回按钮
        if (backButton != null)
        {
            // 第三轮反馈：所有章的返回主界面统一右下角（各章 tscn 原位置不一）
            backButton.SetAnchorsPreset(LayoutPreset.BottomRight);
            backButton.OffsetLeft = -190; backButton.OffsetRight = -36;
            backButton.OffsetTop = -92; backButton.OffsetBottom = -36;
            backButton.Pressed += OnBackPressed;
            // 注册成"对话期间也能点"的白名单（试玩反馈 B2：对话中点返回没反应）
            DialogueManager.RegisterPriorityControl(backButton);
        }

        // 左上角的背包按钮（第十五轮：手机/捡到的东西随时能翻出来看）
        BuildBagButton();

        // 【第三轮反馈 2】返回/背包抬到独立的 CanvasLayer(85)。
        // 以前台球、手机这类全屏模态会把整个画面盖住，按钮"画得上去、点不进去"——
        // ZIndex 管不了跨层级的命中，只有换到更靠上的 CanvasLayer 才真正收得到点击。
        BuildHudLayer();

        // 第三轮：章节主题 BGM（七首轮换）+ 环境音垫底
        StartChapterBgm();
        StartChapterAmbience();

        // 2026-10-19：进章 2.5 秒后把"下一章"的场景与音频预热——切章那一刀不再卡
        PrefetchNextChapter();

        // 第三轮 F7：顶部交互提示统一降调（各章自己的字号设置完之后再覆盖——
        // 旧版 24 号白字带重描边直接飘在画面上，太抢戏）
        CallDeferred(nameof(ApplyHintStyle));

        // 更新章节编号（最远进度只进不退，重玩早期章节不冲掉继续游戏的落点）
        GameManager.Instance.MarkProgress(ChapterIndex);
        MemoryAlbum.Backfill();

        // 手机电量随章节同步（第二十轮 F4）：故事时间推移 = 掉电；剧情充电点回满。
        // 放在 SaveGame 之前，电量跟着章节号一起落盘。
        GameManager.Instance.SyncChapterBattery(ChapterIndex);

        GameManager.Instance.ActiveChapter = this;
        GameManager.Instance.ChapterSceneReady = false;

        // 自动存档（每章开始时保存一次）。章内进度要等 OnChapterReady 续上之后再允许覆盖。
        GameManager.Instance.SaveGame();

        GD.Print($"[章节] {ChapterTitle} 已加载 (第 {ChapterIndex} 章)");

        // 叙事章节用信纸对话框。手机和程序界面仍是各自的清晰界面。
        DialogueManager.Instance?.SetPaperDialogue(true);

        // 调用子类的自定义初始化（虚方法，子类可以重写）
        OnChapterReady();
        AttachWeatherAtmosphere();
        GameManager.Instance.ChapterSceneReady = true;
        GameManager.Instance.SaveGame();

        // 上手提示改由右上角「？」纸签自己点开，进章和标题卡期间不再自动弹 toast
        CallDeferred(nameof(AttachChapterTips));

        // 薄章闲笔提示：避开分手/晚安/海边等重锤章（4/5/7），只留真·薄场
        if (ChapterIndex is 1 or 6 or 17 or 19 or 20 or 21)
            CallDeferred(nameof(MaybeNudgeThinChapterFlavor));

        // 上镜：关键章本幕结构眉题（首次弹出，方便口播关卡骨架）
        CallDeferred(nameof(MaybeShowStructureEyebrow));

        // S2：章目标清单 + 本幕眉题常驻（有 JSON 的章才挂）
        CallDeferred(nameof(AttachChapterObjectives));
        // 养成软门控提示（不到不卡关，只改余韵口径）
        CallDeferred(nameof(MaybeCultivateSoftGate));
    }

    private void MaybeCultivateSoftGate()
    {
        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
            return;
        string tip = Cultivate.SoftGateToast(GameManager.Instance, ChapterIndex);
        if (string.IsNullOrEmpty(tip))
            return;
        GetTree().CreateTimer(1.6).Timeout += () =>
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
                return;
            DialogueManager.Instance?.ShowMetaToast("养成软门", tip);
        };
    }

    private void AttachChapterObjectives()
    {
        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
            return;
        ChapterObjectives.AttachToChapter(this);
    }

    private void AttachChapterTips()
    {
        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
            return;
        ChapterTipHud.Attach(this);
    }

    /// <summary>关卡骨架一句：只挂演示向关键章，首次进章轻提。</summary>
    private void MaybeShowStructureEyebrow()
    {
        string beat = StructureBeatFor(ChapterIndex);
        if (string.IsNullOrEmpty(beat))
            return;
        var gm = GameManager.Instance;
        if (gm == null)
            return;
        string key = $"structure_eyebrow_{ChapterIndex}";
        bool showcase = GameSettings.Instance?.ShowcaseHints == true;
        bool spine = IsDemoSpineChapter(ChapterIndex);
        // 前三章结构眉题默认收声（分手戏前少一层系统旁白）；作品集演示仍按脊骨规则弹
        if (!showcase && ChapterIndex <= 3)
            return;
        // 演示模式：骨架章每次可再弹；非骨架只首次，避免跳章连弹
        if (showcase)
        {
            if (!spine && gm.HasChoice(key))
                return;
            if (!spine)
                gm.RecordChoice(key, 1);
        }
        else
        {
            if (gm.HasChoice(key))
                return;
            gm.RecordChoice(key, 1);
        }
        GetTree().CreateTimer(1.1).Timeout += () =>
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
                return;
            DialogueManager.Instance?.ShowMetaToast("本幕结构", beat);
            // 错峰：给同幕稍后的组件旁白留窗口，避免连弹
            DialogueManager.Instance?.HoldMetaToasts(showcase ? 3.4f : 2.8f);
        };
    }

    /// <summary>作品集 120 秒口播脊骨章（演示开关下可反复弹结构眉题）。</summary>
    public static bool IsDemoSpineChapter(int chapter) =>
        chapter is 5 or 9 or 12 or 13 or 15 or 16 or 18 or 19 or 21;

    private static string StructureBeatFor(int chapter) => chapter switch
    {
        3 => "对白 → 钥匙 → 天平三幕",
        4 => "校园热点 → 拉扯 → 分手抉择",
        5 => "宿舍对白 → 手机 QQ 空间 → 发现演出 / 睡下",
        6 => "深夜聊天 → 打了又删 → 旧线余波",
        7 => "长亭对白 → 水漂组件 → 放下的那一下",
        8 => "河堤独白 → 倒酒 / 删除引导 → 碰杯交棒",
        9 => "球房热点 → 台球组件 → 包厢收束",
        10 => "婚宴桌席 → 接话节点 → 夜里私聊",
        11 => "实验室日常 → 置顶她 → 夜聊收束",
        12 => "宿舍热点 → 公路 RideTrack → 电量抉择节点",
        13 => "长亭对白 → 告别漂移 → 交棒约会章",
        14 => "校门等候 → 校园闲笔 → 心跳三选",
        15 => "网吧包间 → 开黑三拍 QTE → 靠肩余韵",
        16 => "蒙太奇组件 → 台风实验室 → 最终抉择",
        18 => "约会对白 → 冷场保卫战（卡牌）→ 评级余韵",
        19 => "行程对白 → 旅行手势纸笺 → 同框 / 行程牌",
        20 => "摩擦对白 → 创可贴手势 → 夜景行程牌",
        21 => "潮水同框 → 写沙手势 → 贝壳抉择 / 合订",
        _ => "",
    };


    private void MaybeNudgeThinChapterFlavor()
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return;
        string key = $"thin_flavor_nudge_{ChapterIndex}";
        if (gm.HasChoice(key))
            return;
        FlavorSpots.CountForChapter(ChapterIndex, gm, out int seen, out int total);
        // G5：中段 6/8/10/11 即使暂无闲笔表，也轻提「左上角目标 / 可点热点」
        bool midDense = ChapterIndex is 6 or 8 or 10 or 11;
        if (!midDense && (total <= 0 || seen > 0))
            return;
        if (midDense && seen > 0 && total > 0)
            return;
        gm.RecordChoice(key, 1);
        GetTree().CreateTimer(midDense ? 3.2 : 4.6).Timeout += () =>
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
                return;
            DialogueManager.Instance?.ShowMetaToast(
                midDense ? "这一章不只有下一句" : "这一页也能慢慢看",
                midDense
                    ? "左上角有本幕目标；发光热点可以点。对白密的地方，先完成勾选项再赶路。"
                    : "对白之外，角落里还有几处可以点的小东西。不赶路的时候，顺手点一点。");
        };
    }

    /// <summary>
    /// 子类重写这个方法，写章节特有的初始化逻辑
    /// 【Day 2 知识点 - virtual 虚方法】
    /// virtual = "这个方法子类可以覆盖成自己的版本"
    /// </summary>
    protected virtual void OnChapterReady()
    {
        // 基类什么都不做，留给子类实现
    }

    /// <summary>离开场景树（切章/回主菜单）时，把白名单里的返回按钮摘掉，避免留下野指针</summary>
    public override void _ExitTree()
    {
        DialogueManager.Instance?.SetPaperDialogue(false);
        if (backButton != null)
            DialogueManager.UnregisterPriorityControl(backButton);
        if (bagButton != null)
            DialogueManager.UnregisterPriorityControl(bagButton);
        if (GameManager.Instance != null && GameManager.Instance.ActiveChapter == this)
        {
            GameManager.Instance.ChapterSceneReady = false;
            GameManager.Instance.ActiveChapter = null;
        }
    }

    /// <summary>当前幕。无分幕的章保持 0。</summary>
    public virtual int CapturePhase() => 0;

    /// <summary>章内旗标（热点是否点过、行装是否收齐）。默认记一笔 scene，避免热点空等时被当成章首。</summary>
    public virtual System.Collections.Generic.Dictionary<string, int> CaptureFlags() =>
        new() { ["scene"] = 1 };

    /// <summary>按存档把场景摆回当时那一幕。返回 false 表示本章走对白快进续玩。</summary>
    public virtual bool RestoreChapterProgress(ChapterProgressSave progress) => false;

    /// <summary>读档后续上这一章。分幕章自己摆场景；其余章交给对白快进。</summary>
    protected bool TryResumeChapter()
    {
        var gm = GameManager.Instance;
        if (gm == null || !gm.TryConsumeResume(ChapterIndex, out var progress) || progress == null)
            return false;
        if (RestoreChapterProgress(progress))
        {
            ResumeSavedDialogue(progress);
            return true;
        }
        DialogueManager.Instance?.ArmResume(progress);
        return false;
    }

    /// <summary>分幕章续玩时，如果存档停在一段对白或选项上，从那一行接着播。</summary>
    protected void ResumeSavedDialogue(ChapterProgressSave progress)
    {
        var dm = DialogueManager.Instance;
        if (dm == null || progress == null)
            return;
        if (!string.IsNullOrEmpty(progress.choiceGroupId))
        {
            dm.ShowChoice(ChapterIdForResume(), progress.choiceGroupId, OnResumeChoice);
            return;
        }
        if (!string.IsNullOrEmpty(progress.sequenceId))
            dm.PlaySequenceFrom(ChapterIdForResume(), progress.sequenceId, progress.lineIndex, OnResumeSequenceFinished);
    }

    protected virtual string ChapterIdForResume() =>
        ChapterIndex <= 0 ? "prologue" : $"ch{ChapterIndex:00}";

    protected virtual void OnResumeChoice(int index) { }

    protected virtual void OnResumeSequenceFinished() { }

    /// <summary>电脑等全屏交互时藏起「返回菜单」，避免和「起身离开」叠在右下角。</summary>
    public void SetBackHudVisible(bool visible)
    {
        if (backButton != null && GodotObject.IsInstanceValid(backButton))
            backButton.Visible = visible;
    }

    // ========== 背包（第十五轮） ==========

    /// <summary>
    /// 左上角搭一个"背包"按钮：样式和右上角的返回按钮是一家（琥珀色圆角）。
    /// 注册进"对话期间也能点"的白名单 —— 手机是随时可看的物品，
    /// 对话播到一半也应该能翻背包（试玩反馈：手机要随时能拿出来）。
    /// 按钮右上角挂一个小红点：背包里有没看过的新东西时自己亮起来。
    /// </summary>
    /// <summary>场景里没配返回按钮时，按别章的样式现造一个（琥珀色圆角纸片）</summary>
    private Button BuildFallbackBackButton()
    {
        var btn = new Button
        {
            Name = "BackButton",
            Text = "返回菜单",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        StyleHudButton(btn);
        AddChild(btn);
        GD.Print("[章节] 场景里没有返回按钮，已自动补一个");
        return btn;
    }

    /// <summary>
    /// 章内季节天气氛围：挂在章节画面上，不挡点击。
    /// 手机、对白、HUD 都在更上层，打开手机时雨丝不会盖住屏幕。
    /// </summary>
    private void AttachWeatherAtmosphere()
    {
        if (GetNodeOrNull("WeatherAtmosphere") != null)
            return;
        var overlay = new WeatherAtmosphereOverlay
        {
            Name = "WeatherAtmosphere",
            ChapterIndex = ChapterIndex,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        overlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(overlay);
    }

    /// <summary>
    /// 常驻 HUD 层（第三轮反馈 2）：返回菜单 / 背包挂在 CanvasLayer(85) 上，
    /// 高于所有全屏模态（台球台面、手机、背包本身），低于确认弹窗（90）。
    /// 这样"任何时候都能回主界面"才是真的能点。
    /// </summary>
    private void BuildHudLayer()
    {
        hudLayer = new CanvasLayer { Name = "HudLayer", Layer = 85 };
        AddChild(hudLayer);

        if (backButton != null && IsInstanceValid(backButton))
        {
            backButton.Reparent(hudLayer, false);
            backButton.SetAnchorsPreset(LayoutPreset.BottomRight);
            backButton.OffsetLeft = -200; backButton.OffsetRight = -28;
            backButton.OffsetTop = -96; backButton.OffsetBottom = -32;
            StyleHudButton(backButton);
        }
        if (bagButton != null && IsInstanceValid(bagButton))
        {
            bagButton.Reparent(hudLayer, false);
            bagButton.SetAnchorsPreset(LayoutPreset.TopLeft);
            bagButton.OffsetLeft = 24; bagButton.OffsetTop = 24;
            bagButton.OffsetRight = 140; bagButton.OffsetBottom = 72;
            StyleHudButton(bagButton);
        }
    }

    private void BuildBagButton()
    {
        bagButton = new Button
        {
            Name = "BagButton", // 纯代码 new 默认叫 "@Button@N"，显式命名方便调试与自动化测试
            Text = DataStore.Text("bag.button"),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        bagButton.AnchorLeft = 0f; bagButton.AnchorRight = 0f;
        bagButton.AnchorTop = 0f; bagButton.AnchorBottom = 0f;
        bagButton.OffsetLeft = 24; bagButton.OffsetTop = 24;
        bagButton.OffsetRight = 132; bagButton.OffsetBottom = 68;
        StyleHudButton(bagButton);
        AddChild(bagButton);

        bagButton.Pressed += OpenBag;
        DialogueManager.RegisterPriorityControl(bagButton);
        UiSounds.Wire(bagButton);

        var dot = new ChapterHudDot();
        dot.Name = "BagNewDot";
        bagButton.AddChild(dot);
    }

    private static StyleBoxFlat HudButtonStyle(Color bg)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = new Color(0.36f, 0.24f, 0.12f, 0.55f),
            ShadowColor = new Color(0.08f, 0.04f, 0.02f, 0.42f),
            ShadowSize = 8,
            ShadowOffset = new Vector2(0, 3),
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
        };
        sb.SetBorderWidthAll(1);
        sb.SetCornerRadiusAll(12);
        return sb;
    }

    /// <summary>章内返回按钮若来自场景，也套上和背包同一套纸感，避免一深一浅。</summary>
    private void StyleHudButton(Button btn)
    {
        if (btn == null)
            return;
        btn.AddThemeFontSizeOverride("font_size", 18);
        btn.AddThemeColorOverride("font_color", new Color(0.22f, 0.14f, 0.07f));
        btn.AddThemeColorOverride("font_hover_color", new Color(0.16f, 0.10f, 0.05f));
        btn.AddThemeStyleboxOverride("normal", HudButtonStyle(new Color(0.90f, 0.74f, 0.52f)));
        btn.AddThemeStyleboxOverride("hover", HudButtonStyle(new Color(0.96f, 0.84f, 0.64f)));
        btn.AddThemeStyleboxOverride("pressed", HudButtonStyle(new Color(0.76f, 0.58f, 0.36f)));
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
    }

    /// <summary>
    /// 背包里点「打开手机」。这一章如果正等玩家拿手机推剧情，返回 true，背包就不再另开一只手机。
    /// </summary>
    public bool TryHandleBagPhone() => OnBagPhoneOpened();

    protected virtual bool OnBagPhoneOpened() => false;

    /// <summary>翻开背包（全屏面板；打开期间背景对话/热点被锁死，和手机一个待遇）</summary>
    protected void OpenBag()
    {
        if (DialogueManager.Instance?.IsUiSuppressed == true)
            return; // 手机/背包已经开着一个了

        var bag = new Backpack();
        AddChild(bag);
        bag.Open();
    }

    /// <summary>
    /// 返回按钮被按下时调用
    ///
    /// 【第十一轮改动】原来点一下就当场切回主菜单，试玩反馈里被吐槽"手滑一次进度演出全丢"。
    /// 现在先弹一个确认框（ConfirmHost），玩家真的想走才走。
    /// </summary>
    protected virtual void OnBackPressed()
    {
        ConfirmHost.Ask("confirm.back_title", "confirm.back_body", DoLeaveChapter);
    }

    /// <summary>确认离开之后真正做的事：停对话 → 存档 → 回主菜单</summary>
    private void DoLeaveChapter()
    {
        // 先存档再停对话，章内行号才写得进去
        GameManager.Instance.SaveGame();
        DialogueManager.Instance?.Stop();
        GameManager.Instance.ChapterSceneReady = false;
        GameManager.Instance.ActiveChapter = null;
        GameManager.Instance.ReturnToMainMenu();
    }

    // ========== 给子类提供的便捷方法 ==========

    /// <summary>
    /// 增加好感度（子类直接调用即可）
    /// </summary>
    protected void AddAffection(int value)
    {
        GameManager.Instance.AddAffection(value);
    }

    /// <summary>
    /// 增加勇气值
    /// </summary>
    protected void AddCourage(int value)
    {
        GameManager.Instance.AddCourage(value);
    }

    /// <summary>
    /// 记录一个选择
    /// </summary>
    protected void RecordChoice(string choiceId, int optionIndex)
    {
        GameManager.Instance.RecordChoice(choiceId, optionIndex);
    }

    /// <summary>
    /// 找到隐藏物品（itemId 对应 data/hidden_items.json；同一个 id 只记一次）
    /// </summary>
    protected void FindHiddenItem(string itemId = "")
    {
        GameManager.Instance.FoundHiddenItem(itemId);
    }

    /// <summary>
    /// 进入下一章（带过渡效果）
    /// </summary>
    /// <summary>
    /// 章末轻轻报一句"还有什么没看"（只报数、不剧透位置）：
    /// 这一幕没点开的闲笔 + 这一章没找到的隐藏物。只在第一次打完时说，免得重玩被念叨。
    /// </summary>
    private void NotifyChapterMissed()
    {
        int flavorMissed = 0;
        CountFlavorMissed(this, ref flavorMissed);

        int hiddenMissed = 0;
        var file = DataStore.LoadJson<HiddenItemsFile>("res://data/hidden_items.json");
        if (file?.Items != null)
            foreach (var item in file.Items)
                if (item.Chapter == ChapterIndex && !GameManager.Instance.HasHiddenItem(item.Id))
                    hiddenMissed++;

        var next = NumericData.NextStage(GameManager.Instance.Growth);
        string growth = next == null
            ? $"成长 {GameManager.Instance.Growth} · 《{NumericData.StageOf(GameManager.Instance.Growth).Title}》"
            : $"成长 {GameManager.Instance.Growth} · 距《{next.Title}》还差 {next.Min - GameManager.Instance.Growth} 点";

        var parts = new System.Collections.Generic.List<string> { growth };
        if (flavorMissed > 0)
            parts.Add($"这一幕还有 {flavorMissed} 处小地方没点开");
        if (hiddenMissed > 0)
            parts.Add($"这一章还有 {hiddenMissed} 件藏起来的东西没找到");
        if (flavorMissed > 0 || hiddenMissed > 0)
            parts.Add("菜单里选章，随时能回来慢慢看");
        DialogueManager.Instance?.ShowMetaToast("这一章走完了", string.Join("。", parts) + "。");
    }

    private static void CountFlavorMissed(Node node, ref int count)
    {
        if (node is FlavorSpots fs)
            count += fs.UnusedOnceCount;
        foreach (var child in node.GetChildren())
            CountFlavorMissed(child, ref count);
    }

    private class HiddenItemsFile
    {
        public System.Collections.Generic.List<HiddenItemEntry> Items { get; set; } = new();
    }

    private class HiddenItemEntry
    {
        public string Id { get; set; } = "";
        public int Chapter { get; set; }
    }

    protected void GoToNextChapter(string nextScenePath, int nextChapterIndex)
    {
        // 成长曲线（数值策划线）：打完一章给一次成长，按章去重；曲线点记累计值，回顾页画图用。
        var gm = GameManager.Instance;
        // 纸卡压到下一章淡入之后，别盖住开场对白
        DialogueManager.Instance?.HoldMetaToasts(3.4f);
        bool firstClear = !gm.HasChoice($"growth_done_{ChapterIndex}");
        if (!gm.HasChoice($"growth_done_{ChapterIndex}"))
        {
            gm.AddGrowth(NumericData.ChapterAward(ChapterIndex));
            gm.RecordChoice($"growth_done_{ChapterIndex}", 1);
        }
        if (firstClear)
            NotifyChapterMissed();
        gm.RecordChoice($"growth_curve_{ChapterIndex}", gm.Growth);

        // 先把章节号写进内存再存档：不然存进去的还是"当前章"，
        // 通关标记（99）永远落不了盘，主菜单"继续游戏"只能靠兜底猜（r14 回归抓到）。
        // 只进不退：重玩早期章节打完，不能把进度落点冲回前面去。
        GameManager.Instance.MarkPageSeen($"walked_{ChapterIndex}");
        GameManager.Instance.ClearChapterProgress();
        GameManager.Instance.MarkProgress(nextChapterIndex);
        GameManager.Instance.SaveGame();
        void ContinueStory()
        {
            GameManager.Instance.ChangeSceneWithTransition(nextScenePath, nextChapterIndex);
        }
        if (ChapterIndex is 2 or 5 or 9 or 12)
            CityMapFreeDayOverlay.OfferBetweenChapters(this, ContinueStory);
        else
            ContinueStory();
    }
}

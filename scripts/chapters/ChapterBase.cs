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
        hint.AddThemeFontSizeOverride("font_size", 19);
        hint.AddThemeConstantOverride("outline_size", 6);
        hint.Modulate = new Color(1f, 1f, 1f, 0.82f);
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
        bool breathChapter = ChapterIndex is 3 or 4 or 9 or 13 or 14 or 15 or 16 or 17 or 18 or 19 or 20 or 21;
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
    /// 章节主题 BGM（第三轮反馈：别老是同一首）——七首轮换，各章有身份：
    /// 白天日常=Gym2 明亮 / 深夜孤独=Gym3 / 心碎=Heartbreaking / 苦涩转释然=PianoBetween / 公路=Road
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
        0 => AudioManager.BgmGym1,          // 序章·那首歌（主旋律）
        1 => AudioManager.BgmWarm,          // 寄居蟹：白天轻快（温暖变奏）
        2 => AudioManager.BgmHeartbreaking, // 一千公里：深夜等消息
        3 => AudioManager.BgmGym2,          // 天平：开场平静，后段切 SadTrio（章内自己切）
        4 => AudioManager.BgmSadTrio,       // 星月：告别
        5 => AudioManager.BgmHeartbreaking, // 晚安：分手当夜（换成更痛的）
        6 => AudioManager.BgmGym3,          // 手滑：凌晨
        7 => AudioManager.BgmWarm,          // 碧蓝蓝天：白天海边（温暖变奏）
        8 => AudioManager.BgmRelease,       // 放过自己：夜摊（释然变奏）
        9 => AudioManager.BgmHeartbreaking, // 三点水：雨夜心碎（换掉 Gym1）
        10 => AudioManager.BgmGym3,         // 还想再见：夜里回忆（换掉 Gym1）
        11 => AudioManager.BgmPianoBetween, // 置顶：前夜苦涩转释然（换掉 Gym1）
        12 => AudioManager.BgmRoad,         // 向南：公路
        13 => AudioManager.BgmRelease,      // 十里长亭：释然收尾（释然变奏）
        14 => AudioManager.BgmWarm,         // 爱就梭哈：她第一次来他的学校（温暖变奏，章内自己切）
        15 => AudioManager.BgmGym3,         // 那束光：网咖通宵（夜里最静的那首）
        16 => AudioManager.BgmPianoBetween, // 今天天气晴：台风天写信→放晴（苦涩转释然）
        17 => AudioManager.BgmGym1,         // 后来：那首歌回来，落在同一张桌上
        18 => AudioManager.BgmPianoBetween, // 约会：傍晚，两个人
        19 => AudioManager.BgmRoad,         // 旅行篇·去南昌：路上
        20 => AudioManager.BgmWarm,         // 旅行篇·赣江的夜：把日子过慢一点
        21 => AudioManager.BgmWarm,         // 旅行篇·潮水：海边白天
        _ => "",
    };

    /// <summary>
    /// 章节环境音映射（第三轮 S2）：这个房间的声音。
    /// 深夜章=虫鸣低吟；白天章=街道人气；雨章=雨声；骑行/送别=风。
    /// 音量统一压 -20dB 上下垫底（感受得到空间，不抢 BGM）。
    /// </summary>
    private void StartChapterAmbience()
    {
        string amb = AmbienceFor(ChapterIndex);
        if (!string.IsNullOrEmpty(amb))
            AudioManager.Instance?.PlayAmbience(amb, -27f, 2.5f);
    }

    /// <summary>章号 → 环境音（同样抽成 static 给预载用）</summary>
    public static string AmbienceFor(int chapterIndex) => chapterIndex switch
    {
        0 => AudioManager.AmbStreet,   // 序章·那首歌：傍晚街道
        1 => AudioManager.AmbStreet,   // 寄居蟹：白天校园外
        2 => AudioManager.AmbStreet,   // 一千公里：白天→深夜章内切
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
        20 => AudioManager.AmbWind,    // 旅行篇·赣江的夜：江风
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
        17 => 19,
        19 => 20,
        20 => 21,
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

        // 手机电量随章节同步（第二十轮 F4）：故事时间推移 = 掉电；剧情充电点回满。
        // 放在 SaveGame 之前，电量跟着章节号一起落盘。
        GameManager.Instance.SyncChapterBattery(ChapterIndex);

        // 自动存档（每章开始时保存一次）
        GameManager.Instance.SaveGame();

        GD.Print($"[章节] {ChapterTitle} 已加载 (第 {ChapterIndex} 章)");

        // 叙事章节用信纸对话框。手机和程序界面仍是各自的清晰界面。
        DialogueManager.Instance?.SetPaperDialogue(true);

        // 调用子类的自定义初始化（虚方法，子类可以重写）
        OnChapterReady();

        // 首局上手：进第一章时一次性轻提示（可关：看过就记 onboarding_tips）
        if (ChapterIndex == 1)
            CallDeferred(nameof(MaybeShowOnboardingTips));
    }

    private void MaybeShowOnboardingTips()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.HasChoice("onboarding_tips"))
            return;
        gm.RecordChoice("onboarding_tips", 1);
        // 错开半秒，别跟章标题抢
        GetTree().CreateTimer(0.6).Timeout += () =>
        {
            DialogueManager.Instance?.ShowMetaToast(
                "这一路可以这样走",
                "手机随时能翻 · H 回想说过的话 · S 跳过已读 · 背包里有捡到的东西。慢慢来就好。");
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
        btn.AddThemeFontSizeOverride("font_size", 18);
        btn.AddThemeColorOverride("font_color", new Color(0.24f, 0.16f, 0.08f));
        btn.AddThemeStyleboxOverride("normal", HudButtonStyle(new Color(0.831f, 0.647f, 0.455f)));
        btn.AddThemeStyleboxOverride("hover", HudButtonStyle(new Color(0.910f, 0.769f, 0.604f)));
        btn.AddThemeStyleboxOverride("pressed", HudButtonStyle(new Color(0.722f, 0.537f, 0.306f)));
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        AddChild(btn);
        GD.Print("[章节] 场景里没有返回按钮，已自动补一个");
        return btn;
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
            backButton.OffsetLeft = -190; backButton.OffsetRight = -36;
            backButton.OffsetTop = -92; backButton.OffsetBottom = -36;
        }
        if (bagButton != null && IsInstanceValid(bagButton))
        {
            bagButton.Reparent(hudLayer, false);
            bagButton.SetAnchorsPreset(LayoutPreset.TopLeft);
            bagButton.OffsetLeft = 24; bagButton.OffsetTop = 24;
            bagButton.OffsetRight = 132; bagButton.OffsetBottom = 68;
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
        bagButton.AddThemeFontSizeOverride("font_size", 18);
        bagButton.AddThemeStyleboxOverride("normal", HudButtonStyle(new Color(0.831f, 0.647f, 0.455f)));
        bagButton.AddThemeStyleboxOverride("hover", HudButtonStyle(new Color(0.910f, 0.769f, 0.604f)));
        bagButton.AddThemeStyleboxOverride("pressed", HudButtonStyle(new Color(0.722f, 0.537f, 0.306f)));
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
        return new StyleBoxFlat
        {
            BgColor = bg,
            CornerRadiusTopLeft = 12,
            CornerRadiusTopRight = 12,
            CornerRadiusBottomLeft = 12,
            CornerRadiusBottomRight = 12,
        };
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
        // 停掉可能正在播的对话，再存档返回
        DialogueManager.Instance?.Stop();
        GameManager.Instance.SaveGame();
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

        if (flavorMissed <= 0 && hiddenMissed <= 0)
            return;
        var parts = new System.Collections.Generic.List<string>();
        if (flavorMissed > 0)
            parts.Add($"这一幕还有 {flavorMissed} 处小地方没点开");
        if (hiddenMissed > 0)
            parts.Add($"这一章还有 {hiddenMissed} 件藏起来的东西没找到");
        string text = string.Join("，", parts) + "——菜单里选章，随时能回来慢慢看。";
        DialogueManager.Instance?.ShowMetaToast("这一章 · 还差一点", text);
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
        bool firstClear = !gm.HasChoice($"growth_done_{ChapterIndex}");
        if (firstClear)
            NotifyChapterMissed();
        if (!gm.HasChoice($"growth_done_{ChapterIndex}"))
        {
            gm.AddGrowth(NumericData.ChapterAward(ChapterIndex));
            gm.RecordChoice($"growth_done_{ChapterIndex}", 1);
        }
        gm.RecordChoice($"growth_curve_{ChapterIndex}", gm.Growth);

        // 先把章节号写进内存再存档：不然存进去的还是"当前章"，
        // 通关标记（99）永远落不了盘，主菜单"继续游戏"只能靠兜底猜（r14 回归抓到）。
        // 只进不退：重玩早期章节打完，不能把进度落点冲回前面去。
        GameManager.Instance.MarkProgress(nextChapterIndex);
        GameManager.Instance.SaveGame();
        GameManager.Instance.ChangeSceneWithTransition(nextScenePath, nextChapterIndex);
    }
}

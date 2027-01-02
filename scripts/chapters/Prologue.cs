using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 序章：那首歌
/// 继承 ChapterBase，自动拥有标题显示、返回菜单、自动存档等功能
///
/// 流程：标题卡 → 开场对白 → 探索三件物品（电脑/耳机/窗外）
///      → 齐了之后室友给外号起选项 → 选完的后续对白 → 进入第一章
///
/// 【第十五轮】电脑变成真的了：点开能开关机、翻数据、看论文、读邮件
/// （ComputerOverlay），而且随时可以再坐回去用。
///
/// 【知识点 - 回调链】
/// PlaySequence / ShowChoice 的最后一个参数是"结束后要做什么"，
/// 一层套一层形成流程链，就像多米诺骨牌一样一张推一张。
/// </summary>
public partial class Prologue : ChapterBase
{
    private const string ChapterId = "prologue"; // 对应 data/dialogues/prologue.json

    // 已经看过的物品（用 Set 防止重复触发）
    private readonly HashSet<string> foundItems = new();

    private Control hotspotsRoot;
    private Label hintLabel;
    private Control titleCard;

    // 每个热点的柔光层（itemId → 柔光 Control，发呆提示用）
    private readonly Dictionary<string, Control> glows = new();

    // 玩家上一次"有进展"的时间（毫秒），用来判断是不是发呆了
    private ulong lastActivityMsec;
    private const ulong IdleHintDelayMsec = 12000; // 12 秒没动静就给个微光提示

    // 开场钩子：intro_a 说到"循环到了副歌——"就停住，等玩家亲手点桌上的耳机再把歌听完
    private bool introHookPending;
    private ColorRect lampShade;
    private bool lampDim;

    public override void _Ready()
    {
        base._Ready(); // 基类负责找节点、绑定返回按钮、存档
    }

    public override void _ExitTree()
    {
        DialogueManager.Instance?.SetPaperDialogue(false);
        base._ExitTree();
    }

    /// <summary>
    /// 重写基类的虚方法，写序章特有的逻辑
    /// </summary>
    protected override void OnChapterReady()
    {
        GD.Print("序章：那首歌 —— 深夜实验室，循环播放《开始懂了》");
        DialogueManager.Instance?.SetPaperDialogue(true);

        hotspotsRoot = GetNode<Control>("Hotspots");
        hintLabel = GetNode<Label>("HintLabel");
        titleCard = GetNode<Control>("TitleCard");

        // 绑定主线热点 + 台灯 / 口琴小互动
        var computerBtn = GetNode<Button>("Hotspots/ComputerBtn");
        var earphonesBtn = GetNode<Button>("Hotspots/EarphonesBtn");
        var windowBtn = GetNode<Button>("Hotspots/WindowBtn");
        var lampBtn = GetNode<Button>("Hotspots/LampBtn");
        var kazooBtn = GetNode<Button>("Hotspots/KazooBtn");
        computerBtn.Pressed += () => OnHotspotPressed("computer", "Hotspots/ComputerBtn");
        earphonesBtn.Pressed += () => OnHotspotPressed("earphones", "Hotspots/EarphonesBtn");
        windowBtn.Pressed += () => OnHotspotPressed("window", "Hotspots/WindowBtn");
        lampBtn.Pressed += OnLampPressed;
        kazooBtn.Pressed += OnKazooPressed;

        glows["computer"] = HotspotGlow.Attach(computerBtn);
        glows["earphones"] = HotspotGlow.Attach(earphonesBtn);
        glows["window"] = HotspotGlow.Attach(windowBtn);
        HotspotGlow.Attach(lampBtn);
        HotspotGlow.Attach(kazooBtn);

        lampShade = new ColorRect
        {
            Name = "LampShade",
            Color = new Color(0.02f, 0.02f, 0.06f, 0f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        lampShade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var bg = GetNode<TextureRect>("Background");
        bg.GetParent().AddChild(lampShade);
        lampShade.MoveToFront();
        GetNode<Control>("Vignette")?.MoveToFront();
        hotspotsRoot.MoveToFront();
        hintLabel.MoveToFront();
        titleCard.MoveToFront();

        // v6：左耳机 · 中灯 · 右打开的笔记本 · 窗外上半
        ArtAnchor.TrackFraction(earphonesBtn, new Rect2(0.13f, 0.48f, 0.20f, 0.38f));
        ArtAnchor.TrackFraction(kazooBtn, new Rect2(0.318f, 0.655f, 0.122f, 0.13f));
        ArtAnchor.TrackFraction(lampBtn, new Rect2(0.30f, 0.00f, 0.23f, 0.52f));
        ArtAnchor.TrackFraction(computerBtn, new Rect2(0.475f, 0.30f, 0.415f, 0.52f));
        ArtAnchor.TrackFraction(windowBtn, new Rect2(0.625f, 0.00f, 0.365f, 0.295f));

        AddChild(FlavorSpots.Create(hotspotsRoot, "prologue"));
        lampBtn.MoveToFront();
        windowBtn.MoveToFront();
        computerBtn.MoveToFront();
        earphonesBtn.MoveToFront();
        kazooBtn.MoveToFront();

        // 标题卡：点任意位置开始
        var startOverlay = GetNode<Button>("TitleCard/StartOverlay");
        startOverlay.Pressed += BeginIntro;

        // 全场景按钮音效（热点悬停"嗒"、点击"咔"）
        UiSounds.WireAll(this);

        // 开场先藏起热点提示
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;

        if (TryResumeChapter() || DialogueManager.Instance?.ResumeArmed == true)
        {
            titleCard.Visible = false;
            if (titleLabel != null) titleLabel.Visible = false;
            if (subtitleLabel != null) subtitleLabel.Visible = false;
            BeginIntro();
        }
    }

    /// <summary>
    /// 每帧检查：玩家长时间没进展 & 没在看对话 → 让还没找到的热点轻轻呼吸一下
    /// </summary>
    public override void _Process(double delta)
    {
        base._Process(delta);
        var dm = DialogueManager.Instance;
        if (dm != null && dm.IsBusy)
        {
            // 正在看对话不算发呆，计时器跟着走
            lastActivityMsec = Time.GetTicksMsec();
            return;
        }

        if (!hotspotsRoot.Visible || foundItems.Count >= 3)
            return;

        // 开场钩子期间只给耳机呼吸，别把还没解锁的电脑和窗户也点亮
        if (introHookPending)
        {
            if (Time.GetTicksMsec() - lastActivityMsec >= IdleHintDelayMsec)
            {
                lastActivityMsec = Time.GetTicksMsec();
                HotspotGlow.Pulse(glows["earphones"], 0f);
            }
            return;
        }

        if (Time.GetTicksMsec() - lastActivityMsec < IdleHintDelayMsec)
            return;

        lastActivityMsec = Time.GetTicksMsec();
        PulseUnfoundHotspots();
    }

    private void PulseUnfoundHotspots()
    {
        float delay = 0f;
        foreach (var (itemId, glow) in glows)
        {
            if (foundItems.Contains(itemId))
                continue;
            HotspotGlow.Pulse(glow, delay);
            delay += 0.4f; // 错开闪，像波浪扫过去
        }
    }

    /// <summary>
    /// 标题卡淡出 → 播放开场对白
    /// </summary>
    private void BeginIntro()
    {
        var startOverlay = GetNode<Button>("TitleCard/StartOverlay");
        startOverlay.Disabled = true; // 防止连点触发两次

        bool calm = GameSettings.Instance?.ReduceMotion == true;
        AudioManager.Instance?.PlayPaperTurn(-17f);
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
        float fade = calm ? 0.12f : 0.95f;
        tween.TweenProperty(titleCard, "modulate:a", 0.0f, fade);
        tween.TweenProperty(titleLabel, "modulate:a", 0.0f, fade);
        tween.TweenProperty(subtitleLabel, "modulate:a", 0.0f, fade);
        var nightScrim = GetNodeOrNull<CanvasItem>("NightTitleScrim");
        if (nightScrim != null)
            tween.TweenProperty(nightScrim, "modulate:a", 0.0f, fade);
        tween.Chain().TweenCallback(Callable.From(() =>
        {
            titleCard.Visible = false;
            titleLabel.Visible = false;
            subtitleLabel.Visible = false;

            // 二周目专属开场：走到过任何一种后来的人，再坐回这张桌子，先听见这两句。
            // 每周目只播一次（choiceHistory 开新局会清，这个标记跟着一起重置）。
            var gm = GameManager.Instance;
            // ending_seen_1..4 对应 EndingType 枚举值（晴天/南风/寄居蟹/开始懂了）
            bool ngOpening = gm != null && !gm.HasChoice("ng_opening_shown")
                && (gm.HasChoice("ending_seen_1") || gm.HasChoice("ending_seen_2")
                    || gm.HasChoice("ending_seen_3") || gm.HasChoice("ending_seen_4"));
            if (ngOpening)
            {
                gm.RecordChoice("ng_opening_shown", 1);
                gm.RecordChoice("ng_plus", 1);
                DialogueManager.Instance.PlaySequence(ChapterId, "intro_ng", () =>
                {
                    // 轻提示：还没走到的后来（不报条件，只留念想）
                    var missing = new System.Collections.Generic.List<string>();
                    var hints = new (int Id, string Name, string Hint)[]
                    {
                        (1, "晴天", "听说，要先敢把话说出口。"),
                        (2, "南风", "有些路，是往南走出来的。"),
                        (3, "寄居蟹", "躲起来，也是一种过法。"),
                        (4, "开始懂了", "懂，从来不是算出来的。"),
                    };
                    foreach (var (id, name, hint) in hints)
                        if (!gm.HasChoice($"ending_seen_{id}"))
                            missing.Add($"《{name}》——{hint}");
                    if (missing.Count > 0)
                        DialogueManager.Instance?.ShowMetaToast("还没走到的后来", string.Join("\n", missing));
                    DialogueManager.Instance.PlaySequence(ChapterId, "intro_a", OnIntroHookReady);
                });
            }
            else
            {
                DialogueManager.Instance.PlaySequence(ChapterId, "intro_a", OnIntroHookReady);
            }
        }));
    }

    /// <summary>
    /// 开场钩子：歌刚循环到副歌，先让玩家自己点一下桌上的耳机——
    /// 开头三十秒就有一次亲手操作，而不是连点十二下对白。
    /// </summary>
    private void OnIntroHookReady()
    {
        introHookPending = true;
        hotspotsRoot.Visible = true;
        hintLabel.Visible = true;
        hintLabel.Text = "点一下桌上的耳机，把副歌听完。";
        GetNode<Button>("Hotspots/ComputerBtn").Disabled = true;
        GetNode<Button>("Hotspots/WindowBtn").Disabled = true;
        GetNode<Button>("Hotspots/LampBtn").Disabled = true;
        GetNode<Button>("Hotspots/KazooBtn").Disabled = true;
        HotspotGlow.Breathe(glows["earphones"], true);
        lastActivityMsec = Time.GetTicksMsec();
    }

    private void PlayIntroRest()
    {
        introHookPending = false;
        HotspotGlow.Breathe(glows["earphones"], false);
        GetNode<Button>("Hotspots/ComputerBtn").Disabled = false;
        GetNode<Button>("Hotspots/WindowBtn").Disabled = false;
        GetNode<Button>("Hotspots/LampBtn").Disabled = false;
        GetNode<Button>("Hotspots/KazooBtn").Disabled = false;
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;
        DialogueManager.Instance.PlaySequence(ChapterId, "intro_b", OnIntroFinished);
    }

    /// <summary>
    /// 开场对白播完 → 显示热点，进入探索阶段
    /// </summary>
    private void OnIntroFinished()
    {
        hotspotsRoot.Visible = true;
        hintLabel.Visible = true;
        lastActivityMsec = Time.GetTicksMsec();
        UpdateHint();
        RefreshExploreGlow();

        // "手机活起来"：探索的时候，手机自己震一下（她深夜发来一句）
        LiveEvents.Fire(this, "prologue", "prologue_baobao_night");
    }

    private void RefreshExploreGlow()
    {
        foreach (var id in new[] { "computer", "earphones", "window" })
            HotspotGlow.Breathe(glows[id], !foundItems.Contains(id));
    }

    private void UpdateHint()
    {
        int n = foundItems.Count;
        hintLabel.Text = n >= 3
            ? DataStore.Text("hint.prologue_done")
            : DataStore.Text("hint.prologue", n, 3);
    }

    /// <summary>
    /// 点击物品热点：播放对应的探索对白，看完后按钮失效
    /// （看不到"已看过"的框——这条线索是隐形的，进度看顶部提示）
    ///
    /// 【第十五轮】电脑不再"看完即封"：对白说完屏幕就亮起来，玩家在里面
    /// 翻数据、看论文、读邮件、还能关机再开机；之后随时想再坐回去都行。
    /// </summary>
    private void OnHotspotPressed(string itemId, string buttonPath)
    {
        // 开场钩子优先：这一下是"戴上耳机听完副歌"，不算探索计数
        if (introHookPending && itemId == "earphones")
        {
            PlayIntroRest();
            return;
        }

        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || dm.IsUiSuppressed)
            return; // 对话进行中 / 手机背包电脑开着一个 → 忽略

        bool alreadyFound = foundItems.Contains(itemId);
        if (alreadyFound && itemId != "computer")
            return; // 其他两样看过了就是看过了

        var btn = GetNode<Button>(buttonPath);
        lastActivityMsec = Time.GetTicksMsec();

        if (!alreadyFound)
        {
            foundItems.Add(itemId);

            // 点中的瞬间：指尖冒出两三颗小星光（"找到了！"的反馈，没有框）
            HotspotGlow.Sparkle(btn);
            if (itemId != "computer")
                btn.Disabled = true; // 耳机/窗户看过了封上；电脑不封，随时还能再开
            UpdateHint();
            RefreshExploreGlow();
        }

        if (itemId == "computer")
        {
            if (alreadyFound)
            {
                OpenComputer(null); // 再坐回去，直接开机
            }
            else
            {
                // 先说完那两句感慨，屏幕亮起来；等玩家起身离开，再看要不要进下一段
                dm.PlaySequence(ChapterId, "explore_computer", () => OpenComputer(() =>
                {
                    if (foundItems.Count >= 3)
                        PlayAllFound();
                }));
            }
            return;
        }

        dm.PlaySequence(ChapterId, $"explore_{itemId}", () =>
        {
            // 三样都看完 → 室友回来给外号选项
            if (foundItems.Count >= 3)
            {
                PlayAllFound();
            }
        });
    }

    /// <summary>打开电脑界面（全屏模态；和背包/手机共享输入抑制）</summary>
    private void OpenComputer(Action onClosed)
    {
        if (DialogueManager.Instance?.IsUiSuppressed == true)
            return;

        var pc = new ComputerOverlay();
        pc.Name = "ComputerOverlay"; // 显式命名：自动化测试/调试面板靠它找
        AddChild(pc);
        if (onClosed != null)
            pc.Closed += onClosed;
        pc.Open();
    }

    private void PlayAllFound()
    {
        foreach (var glow in glows.Values)
            HotspotGlow.Breathe(glow, false);
        DialogueManager.Instance.PlaySequence(ChapterId, "all_found", () =>
        {
            DialogueManager.Instance.ShowChoice(ChapterId, "nickname", OnNicknameChosen);
        });
    }

    /// <summary>
    /// 外号选完（index = 0/1/2）→ 各自的后续对白 → 尾声 → 第一章
    /// </summary>
    private void OnNicknameChosen(int index)
    {
        DialogueManager.Instance.PlaySequence(ChapterId, $"nickname_{index}", () =>
        {
            DialogueManager.Instance.PlaySequence(ChapterId, "outro", () =>
            {
                GoToNextChapter("res://scenes/chapters/ch01/ch01.tscn", 1);
            });
        });
    }

    private void OnLampPressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || dm.IsUiSuppressed || introHookPending)
            return;
        lastActivityMsec = Time.GetTicksMsec();
        lampDim = !lampDim;
        if (lampShade != null)
            lampShade.Color = new Color(0.02f, 0.02f, 0.06f, lampDim ? 0.38f : 0f);
        dm.PlaySequence(ChapterId, lampDim ? "spot_lamp_dim" : "spot_lamp_bright", null);
    }

    private void OnKazooPressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || dm.IsUiSuppressed || introHookPending)
            return;
        lastActivityMsec = Time.GetTicksMsec();
        dm.PlaySequence(ChapterId, "spot_kazoo", null);
    }
}

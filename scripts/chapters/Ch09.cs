using Godot;
using System.Collections.Generic;

/// <summary>
/// 第九章：三点水
///
/// 流程：周六傍晚的宿舍（群里在攒局「今天的局」）
///      → 收起手机出门 → 罗曼蒂克（台球房：第一次见到江洁）
///      → 上台真打一局台球（BilliardGame：中式黑八，清花色后收黑八）
///      → 皖江宴包厢（选座位：挨着她坐 or 靠门坐）
///      → 开席（师妹桌子底下递话的心声微选择）→ 三选一：第一段话说什么
///      → 散场的尾声（三点水三个字落地）→ 第九章《还想再见》
///
/// 【本章演出核心】
///   - 台球桌是"真"的：第十五轮换成了能瞄准、能拉杆、能进袋的一局物理台球。
///   - 两个场所的换场都是背景交叉淡入淡出 + 麻将声淡入淡出。
///   - 选座位不是选项框，是直接点包厢里那两张空椅子。
///   - 手机全程能开：打台球的时候，叶冰玉的婚礼请帖会悄悄到。
/// </summary>
public partial class Ch09 : ChapterBase
{
    private const string ChapterId = "ch09";
    private const string GroupChatFile = "ch09_plan"; // 对应 data/chat/ch09_plan.json

    private TextureRect bgDorm;
    private TextureRect bgRmt;
    private TextureRect bgWjy;

    private Control hotspotsRoot;
    private Control flavorDorm;
    private Control flavorRmt;
    private Control flavorWjy;
    private Label hintLabel;

    private Button phoneBtn;
    private Button tableBtn;
    private Button seatNearBtn;
    private Button seatFarBtn;

    private Control phoneGlow;
    private Control tableGlow;
    private Control seatNearGlow;
    private Control seatFarGlow;

    private AudioStreamPlayer mahjongPlayer;

    private enum Phase { Dorm, Rmt, Wjy }
    private Phase phase = Phase.Dorm;

    private bool phoneSeenOnce;   // 手机第一次看过（开场的引导走完）
    private bool chatSeenBefore;  // 群聊打开过（之后的打开走微信主页）
    private bool chatOpen;        // 手机界面是否开着
    private bool rmtStarted;      // 已经出门去罗曼蒂克
    private bool tableStarted;    // 台球局已经开始
    private bool cueDone;         // 台球局打完了
    private bool seated;          // 座位已经选过
    private bool finished;        // 尾声播放中

    private ulong lastActivityMsec;
    private const ulong IdleHintDelayMsec = 12000;

    protected override void OnChapterReady()
    {
        GD.Print("第九章：三点水 —— 朋友攒的局，和一个名字里有水的姑娘");

        // 让上一章小太阳在淡入里多停一拍，再接置顶的暗曲
        GetTree().CreateTimer(1.6).Timeout += () =>
        {
            if (!GodotObject.IsInstanceValid(this))
                return;
            AudioManager.Instance?.PlayBgm(AudioManager.BgmExDark, -14f, 2.2f);
        };

        bgDorm = GetNode<TextureRect>("Background");
        bgRmt = GetNode<TextureRect>("Luoman");
        bgWjy = GetNode<TextureRect>("Wanjiang");

        hotspotsRoot = GetNode<Control>("Hotspots");
        hintLabel = GetNode<Label>("HintLabel");

        phoneBtn = GetNode<Button>("Hotspots/PhoneBtn");
        tableBtn = GetNode<Button>("Hotspots/TableBtn");
        seatNearBtn = GetNode<Button>("Hotspots/SeatNearBtn");
        seatFarBtn = GetNode<Button>("Hotspots/SeatFarBtn");

        phoneBtn.Pressed += OnPhonePressed;
        tableBtn.Pressed += OnTablePressed;
        seatNearBtn.Pressed += () => OnSeatPressed(0);
        seatFarBtn.Pressed += () => OnSeatPressed(1);

        phoneGlow = HotspotGlow.Attach(phoneBtn);
        tableGlow = HotspotGlow.Attach(tableBtn);
        seatNearGlow = HotspotGlow.Attach(seatNearBtn);
        seatFarGlow = HotspotGlow.Attach(seatFarBtn);

        // 第十五轮：热点按"美术图坐标"登记（手机 = 宿舍美术实测位置）
        ArtAnchor.TrackFraction(phoneBtn, new Rect2(0.50f, 0.50f, 0.08f, 0.07f)); // 宿舍书桌上的手机
        ArtAnchor.TrackFraction(tableBtn, new Rect2(0.18f, 0.52f, 0.55f, 0.36f)); // 主台球桌台面
        ArtAnchor.TrackFraction(seatNearBtn, new Rect2(0.16f, 0.40f, 0.14f, 0.26f)); // 江晚萤左侧那把空椅
        ArtAnchor.TrackFraction(seatFarBtn, new Rect2(0.02f, 0.58f, 0.17f, 0.38f)); // 靠门拉开的空椅

        // "点万物有回应"：三个场景各一套，跟着阶段开关
        flavorDorm = MakeFlavorLayer("ch09_dorm");
        flavorRmt = MakeFlavorLayer("ch09_rmt");
        flavorWjy = MakeFlavorLayer("ch09_wjy");

        // "手机活起来"：手机热点右上角挂小红点
        LiveEvents.AttachPhoneDot(phoneBtn);

        // 麻将声：程序生成的 7 秒无缝循环，进罗曼蒂克时淡入、出门时淡出
        mahjongPlayer = new AudioStreamPlayer { VolumeDb = -60f };
        var mahjongStream = GD.Load<AudioStream>(AudioManager.SfxMahjongLoop);
        if (mahjongStream is AudioStreamWav wav)
        {
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            wav.LoopBegin = 0;
            wav.LoopEnd = wav.Data.Length / (wav.Stereo ? 4 : 2);
        }
        mahjongPlayer.Stream = mahjongStream;
        AddChild(mahjongPlayer);

        UiSounds.WireAll(this);

        // 开场：只有宿舍阶段能看
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;
        tableBtn.Visible = false;
        seatNearBtn.Visible = false;
        seatFarBtn.Visible = false;
        flavorRmt.Visible = false;
        flavorWjy.Visible = false;

        FadeOutChapterTitles(titleLabel, subtitleLabel);

        if (TryResumeChapter())
            return;

        var dm = DialogueManager.Instance;
        var gm = GameManager.Instance;
        bool ng = gm != null && (gm.HasChoice("ng_plus")
            || gm.HasChoice("ending_seen_1") || gm.HasChoice("ending_seen_2")
            || gm.HasChoice("ending_seen_3") || gm.HasChoice("ending_seen_4"));
        if (ng && gm != null && !gm.HasChoice("ch09_ng"))
        {
            gm.RecordChoice("ch09_ng", 1);
            dm.PlaySequence(ChapterId, "intro_ng", () =>
                dm.PlaySequence(ChapterId, "intro", OnIntroFinished));
        }
        else
        {
            dm.PlaySequence(ChapterId, "intro", OnIntroFinished);
        }
    }

    /// <summary>建一层风味热点（"点万物有回应"），挂到 Hotspots 下面</summary>
    private Control MakeFlavorLayer(string flavorId)
    {
        var layer = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hotspotsRoot.AddChild(layer);
        // 风味层垫到最底下：剧情主热区（台球桌、椅子……）永远优先接住点击。
        // 不垫的话，后加的"点万物"小点会盖在主热区上面
        // （r14 回归抓到：点里侧椅子被"河鲜区"小点整个吃掉了）
        hotspotsRoot.MoveChild(layer, 0);
        AddChild(FlavorSpots.Create(layer, flavorId));
        return layer;
    }

    /// <summary>发呆 12 秒 → 还没动过的地方轻轻呼吸</summary>
    public override void _Process(double delta)
    {
        base._Process(delta);
        if (chatOpen)
        {
            lastActivityMsec = Time.GetTicksMsec();
            return;
        }

        var dm = DialogueManager.Instance;
        if (!hotspotsRoot.Visible || finished)
            return;

        // H1/H6：对白中仍弱闪主热点
        bool talking = dm != null && dm.IsBusy;
        ulong gap = talking ? 4500u : IdleHintDelayMsec;
        if (Time.GetTicksMsec() - lastActivityMsec < gap)
            return;
        lastActivityMsec = Time.GetTicksMsec();

        float delay = 0f;
        if (phase == Phase.Dorm && !phoneSeenOnce && phoneGlow != null)
        {
            HotspotGlow.Pulse(phoneGlow, delay);
            delay += 0.4f;
            if (!talking)
                HotspotGlow.ShowIdleArrow(phoneBtn);
        }
        else if (phase == Phase.Rmt && !cueDone && tableStarted == false && tableGlow != null)
        {
            HotspotGlow.Pulse(tableGlow, delay);
            delay += 0.4f;
            if (!talking)
                HotspotGlow.ShowIdleArrow(tableBtn);
        }
        else if (phase == Phase.Wjy && !seated)
        {
            if (seatNearGlow != null)
            {
                HotspotGlow.Pulse(seatNearGlow, delay);
                delay += 0.4f;
            }
            if (seatFarGlow != null)
                HotspotGlow.Pulse(seatFarGlow, delay);
        }
    }

    private void OnIntroFinished()
    {
        // 第三轮：窗上下了一夜的雨（雨夜实验室的空间感）
        var rainFx = new RainWindow { Name = "RainWindowFx", ZIndex = 5 };
        AddChild(rainFx);

        hotspotsRoot.Visible = true;
        flavorDorm.Visible = true;
        flavorRmt.Visible = false;
        flavorWjy.Visible = false;
        hintLabel.Visible = true;
        lastActivityMsec = Time.GetTicksMsec();
        UpdateHint();
        ChapterObjectives.SetBeat(9, "先点手机，再去球房");
        HotspotGlow.AttachClickCue(phoneBtn, "click_cue_ch09_phone", "点这里");
    }

    private void UpdateHint()
    {
        if (finished)
        {
            hintLabel.Visible = false;
            return;
        }

        switch (phase)
        {
            case Phase.Dorm:
                if (phoneSeenOnce)
                {
                    hintLabel.Visible = false;
                    return;
                }
                hintLabel.Text = DataStore.Text("hint.ch09_phone");
                return;

            case Phase.Rmt:
                if (cueDone || tableStarted)
                {
                    hintLabel.Visible = false;
                    return;
                }
                hintLabel.Text = DataStore.Text("hint.ch09_cue");
                return;

            case Phase.Wjy:
                hintLabel.Text = DataStore.Text(seated ? "hint.ch09_done" : "hint.ch09_seat");
                return;
        }
    }

    // ==================== 手机 ====================

    private void OnPhonePressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || chatOpen || finished)
            return;

        lastActivityMsec = Time.GetTicksMsec();
        HotspotGlow.Sparkle(phoneBtn);

        if (!phoneSeenOnce)
        {
            phoneSeenOnce = true;
            UpdateHint();
            dm.PlaySequence(ChapterId, "open_phone", OpenGroupChat);
            return;
        }

        // 宿舍阶段再点还是进群；到了球房/饭店之后，打开的是微信主页
        // （叶冰玉的请帖那些"活"的消息，都在主页的会话列表里）
        if (phase == Phase.Dorm)
            OpenGroupChat();
        else
            OpenWechatMain();
    }

    /// <summary>打开「今天的局」（内容在 data/chat/ch09_plan.json）。第一次收起手机会出门。</summary>
    private void OpenGroupChat()
    {
        chatOpen = true;
        bool firstTime = !chatSeenBefore;
        chatSeenBefore = true;

        var overlay = GD.Load<PackedScene>("res://scenes/ui/chat/chat_overlay.tscn")
            .Instantiate<ChatOverlay>();
        AddChild(overlay);
        overlay.Closed += () =>
        {
            chatOpen = false;
            lastActivityMsec = Time.GetTicksMsec();
            if (firstTime && !rmtStarted)
            {
                rmtStarted = true;
                UpdateHint();
                DialogueManager.Instance.PlaySequence(ChapterId, "after_phone", StartRmt);
            }
        };
        overlay.Open(GroupChatFile);
    }

    /// <summary>打开微信主页（会话列表：能看见新来的消息）</summary>
    private void OpenWechatMain()
    {
        chatOpen = true;
        var overlay = GD.Load<PackedScene>("res://scenes/ui/chat/chat_overlay.tscn")
            .Instantiate<ChatOverlay>();
        AddChild(overlay);
        overlay.Closed += () =>
        {
            chatOpen = false;
            lastActivityMsec = Time.GetTicksMsec();
        };
        overlay.Open(""); // 空字符串 = 掏手机：先落在锁屏（叶冰玉那条消息在通知卡上挂着）
    }

    // ==================== 宿舍 → 罗曼蒂克 ====================

    /// <summary>出门：宿舍淡出，球房淡入，麻将声起</summary>
    private void StartRmt()
    {
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;
        CrossfadeTo(bgRmt, 1.1f);
        // 第三轮反馈 16：台球室是室内——窗外的雨不该跟进屋
        GetNodeOrNull<Control>("RainWindowFx")?.Hide();
        FadeMahjong(-22f, 2.2f);
        // 第二十四轮 F35：离开工位进会场——那点柔软收起来，理性冷静的《Gym2》回岗
        AudioManager.Instance?.PlayBgm(AudioManager.BgmExTheme, -15f, 2.5f);
        DialogueManager.Instance.PlaySequence(ChapterId, "arrive", EnterRmt);
    }

    private void EnterRmt()
    {
        phase = Phase.Rmt;
        // 离开宿舍后，手机不再钉在书桌上，改到画面左侧，避开右下角的返回菜单
        ArtAnchor.TrackFraction(phoneBtn, new Rect2(0.02f, 0.68f, 0.08f, 0.16f));
        hotspotsRoot.Visible = true;
        flavorDorm.Visible = false;
        flavorRmt.Visible = true;
        flavorWjy.Visible = false;
        tableBtn.Visible = true;
        seatNearBtn.Visible = false;
        seatFarBtn.Visible = false;
        hintLabel.Visible = true;
        lastActivityMsec = Time.GetTicksMsec();
        UpdateHint();
        ChapterObjectives.SetBeat(9, "球房里，点台面开打");
        HotspotGlow.AttachClickCue(tableBtn, "click_cue_ch09_table", "点台面");
    }

    // ==================== 台球桌 ====================

    private void OnTablePressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || chatOpen || finished || phase != Phase.Rmt || tableStarted)
            return;

        tableStarted = true;
        lastActivityMsec = Time.GetTicksMsec();
        HotspotGlow.Sparkle(tableBtn);
        ChapterObjectives.Complete(9, "spot");
        ChapterObjectives.SetBeat(9, "这一局台球：打完再走");
        UpdateHint();
        dm.PlaySequence(ChapterId, "table_intro", OnTableIntroDone);
    }

    /// <summary>台词说完（心声微选择也在里面选完了）——上台真打一局</summary>
    private void OnTableIntroDone()
    {
        if (!GodotObject.IsInstanceValid(this))
            return;

        var game = new BilliardGame { Name = "BilliardGame", Mode = BilliardMode.Story, AiTier = BilliardAiTier.Casual };
        AddChild(game);
        game.Closed += () =>
        {
            if (!GodotObject.IsInstanceValid(this))
                return;
            cueDone = true;
            ChapterObjectives.Complete(9, "cue");
            ChapterObjectives.ClearBeatOverride();
            UpdateHint();
            DialogueManager.Instance.PlaySequence(ChapterId, "table_done", () =>
            {
                DialogueManager.Instance.PlaySequence(ChapterId, "leave", StartWjy);
            });
        };
        game.Open();
    }

    // ==================== 罗曼蒂克 → 皖江宴 ====================

    /// <summary>转场：球房淡出，包厢淡入，麻将声淡出</summary>
    private void StartWjy()
    {
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;
        CrossfadeTo(bgWjy, 1.2f);
        FadeMahjong(-60f, 1.6f); // 出了球房，麻将声就留在门里了
        DialogueManager.Instance.PlaySequence(ChapterId, "arrive_wjy", EnterWjy);
    }

    private void EnterWjy()
    {
        phase = Phase.Wjy;
        tableBtn.Visible = false;
        hotspotsRoot.Visible = true;
        flavorRmt.Visible = false;
        flavorWjy.Visible = true;
        seatNearBtn.Visible = true;
        seatFarBtn.Visible = true;
        hintLabel.Visible = true;
        lastActivityMsec = Time.GetTicksMsec();
        UpdateHint();

        // "手机活起来"：饭吃到一半，叶冰玉的婚礼请帖悄悄到
        LiveEvents.Fire(this, ChapterId, "ch09_yebingyu_wedding");
    }

    // ==================== 选座位 ====================

    /// <summary>两张空椅子不是选项框，是直接点的（0 = 里侧，1 = 靠门）</summary>
    private void OnSeatPressed(int index)
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || chatOpen || finished || phase != Phase.Wjy || seated)
            return;

        seated = true;
        lastActivityMsec = Time.GetTicksMsec();
        HotspotGlow.Sparkle(index == 0 ? seatNearBtn : seatFarBtn);
        seatNearBtn.Visible = false;
        seatFarBtn.Visible = false;

        // 记一笔"坐哪儿"（结束页的选择回顾用；不加好感/勇气）
        RecordChoice("ch09_seat", index);
        UpdateHint();

        dm.PlaySequence(ChapterId, index == 0 ? "seat_near" : "seat_far", () =>
        {
            DialogueManager.Instance.PlaySequence(ChapterId, "dinner", () =>
            {
                DialogueManager.Instance.PlaySequence(ChapterId, "topic_intro", OnTopicIntroDone);
            });
        });
    }

    private void OnTopicIntroDone()
    {
        DialogueManager.Instance.ShowChoice(ChapterId, "topic", OnTopicChosen);
    }

    private void OnTopicChosen(int index)
    {
        DialogueManager.Instance.PlaySequence(ChapterId, $"topic_{index}", () =>
        {
            DialogueManager.Instance.PlaySequence(ChapterId, "topic_end", PlayOutro);
        });
    }

    // ==================== 尾声 ====================

    private void PlayOutro()
    {
        if (finished)
            return;
        finished = true;
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;

        DialogueManager.Instance.PlaySequence(ChapterId, "outro", () =>
        {
            GoToNextChapter("res://scenes/chapters/ch10/ch10.tscn", 10);
        });
    }

    // ==================== 小工具 ====================

    /// <summary>把一张背景图淡进来（盖在之前的背景上面，alpha 从 0 到 1）</summary>
    private void CrossfadeTo(TextureRect layer, float seconds)
    {
        var tw = CreateTween();
        tw.TweenProperty(layer, "modulate:a", 1.0f, seconds)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }

    /// <summary>麻将声淡入 / 淡出（toDb 高于静音阈值就先开始播）</summary>
    private void FadeMahjong(float toDb, float seconds)
    {
        if (mahjongPlayer == null)
            return;
        if (toDb > -59f && !mahjongPlayer.Playing)
            mahjongPlayer.Play();
        var tw = CreateTween();
        tw.TweenProperty(mahjongPlayer, "volume_db", toDb, seconds);
    }

    public override int CapturePhase() => (int)phase;

    public override Dictionary<string, int> CaptureFlags() => new()
    {
        ["phoneSeenOnce"] = phoneSeenOnce ? 1 : 0,
        ["chatSeenBefore"] = chatSeenBefore ? 1 : 0,
        ["rmtStarted"] = rmtStarted ? 1 : 0,
        ["tableStarted"] = tableStarted ? 1 : 0,
        ["cueDone"] = cueDone ? 1 : 0,
        ["seated"] = seated ? 1 : 0,
    };

    public override bool RestoreChapterProgress(ChapterProgressSave progress)
    {
        if (progress?.flags != null)
        {
            phoneSeenOnce = Flag(progress, "phoneSeenOnce");
            chatSeenBefore = Flag(progress, "chatSeenBefore");
            rmtStarted = Flag(progress, "rmtStarted");
            tableStarted = Flag(progress, "tableStarted");
            cueDone = Flag(progress, "cueDone");
            seated = Flag(progress, "seated");
        }
        phase = (Phase)progress.phase;
        if (phase == Phase.Dorm && !phoneSeenOnce)
            return false;

        if (phase == Phase.Rmt)
        {
            bgDorm.Modulate = new Color(1, 1, 1, 0);
            bgRmt.Modulate = new Color(1, 1, 1, 1);
            GetNodeOrNull<Control>("RainWindowFx")?.Hide();
            FadeMahjong(-22f, 0.1f);
            if (tableStarted && !cueDone)
                tableStarted = false; // 台球中途退出：回到球房再开一局
            EnterRmt();
            return true;
        }
        if (phase == Phase.Wjy)
        {
            bgDorm.Modulate = new Color(1, 1, 1, 0);
            bgRmt.Modulate = new Color(1, 1, 1, 0);
            bgWjy.Modulate = new Color(1, 1, 1, 1);
            EnterWjy();
            if (seated)
            {
                seatNearBtn.Visible = false;
                seatFarBtn.Visible = false;
            }
            return true;
        }

        OnIntroFinished();
        return true;
    }

    private static bool Flag(ChapterProgressSave progress, string key) =>
        progress.flags != null && progress.flags.TryGetValue(key, out int v) && v != 0;
}

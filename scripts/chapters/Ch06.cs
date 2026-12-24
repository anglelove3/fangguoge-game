using Godot;
using System.Collections.Generic;

/// <summary>
/// 第六章：最近还好吗
///
/// 流程：分手当夜凌晨的宿舍 → 打开旧聊天（只读 + 幽灵打字）
///      → 深夜三选一（出去走走 / 继续看手机 / 打电话给朋友）
///      → 天亮后实验室（换背景）→ 尾声 → DEMO 结束页
///
/// 【本章彩蛋】烟灰缸（可反复点，烟头数量递进）、旧耳机（隐藏物品）。
/// 【本章演出核心】旧聊天是"只读"的：输入框打不了字，
/// 却会自己一个字一个字打出「最近还好吗」，再一个字一个字删掉。
/// </summary>
public partial class Ch06 : ChapterBase
{
    private const string ChapterId = "ch06"; // 对应 data/dialogues/ch06.json

    private TextureRect background;
    private Control hotspotsRoot;
    private Label hintLabel;

    private bool phoneSeenOnce;   // 手机已看过一次（主线 1/1）
    private bool chatSeenBefore;  // 旧聊天打开过（之后的感想对白只播一次）
    private bool nightStarted;    // 深夜选择已经触发
    private bool finished;        // 尾声播放中
    private int ashtrayStage;     // 烟灰缸彩蛋递进
    private bool earphoneTaken;   // 旧耳机已收走
    private bool chatOpen;        // 聊天界面是否开着
    private HiddenPatch earphonePatch; // 桌上的旧耳机贴片（第二十轮 F1：收走后消失）

    private readonly Dictionary<string, Control> glows = new();

    private ulong lastActivityMsec;
    private const ulong IdleHintDelayMsec = 12000;

    protected override void OnChapterReady()
    {
        GD.Print("第六章：最近还好吗 —— 凌晨一点半，手滑点开了旧聊天");

        // 第十一轮 B4：这一章是深夜，换第三首吉姆诺佩蒂（更慢、更空）
        // 第十一轮 B4：这一章是深夜，换第三首吉姆诺佩蒂（更慢、更空）
        AudioManager.Instance?.PlayBgm(AudioManager.BgmExDark, -15f, 1.5f);

        background = GetNode<TextureRect>("Background");
        hotspotsRoot = GetNode<Control>("Hotspots");
        hintLabel = GetNode<Label>("HintLabel");

        var phoneBtn = GetNode<Button>("Hotspots/PhoneBtn");
        var ashtrayBtn = GetNode<Button>("Hotspots/AshtrayBtn");
        var earphoneBtn = GetNode<Button>("Hotspots/EarphoneBtn");
        phoneBtn.Pressed += OnPhonePressed;
        ashtrayBtn.Pressed += () => OnAshtrayPressed(ashtrayBtn);
        earphoneBtn.Pressed += () => OnEarphonePressed(earphoneBtn);

        glows["phone"] = HotspotGlow.Attach(phoneBtn);

        // 凌晨宿舍和整洁宿舍是同一间：耳机在桌左，手机在中间，烟灰缸靠吉他。
        ArtAnchor.TrackFraction(phoneBtn, new Rect2(0.685f, 0.555f, 0.045f, 0.045f));
        ArtAnchor.TrackFraction(earphoneBtn, new Rect2(0.625f, 0.52f, 0.06f, 0.07f));
        ArtAnchor.TrackFraction(ashtrayBtn, new Rect2(0.73f, 0.55f, 0.04f, 0.04f));
        earphonePatch = null;

        // "点万物有回应"：窗外的灯、柜门上的照片、那两桶泡面（data/flavor/ch06.json）
        AddChild(FlavorSpots.Create(hotspotsRoot, "ch06"));
        ashtrayBtn.MoveToFront();
        earphoneBtn.MoveToFront();
        phoneBtn.MoveToFront();

        // "手机活起来"：手机热点右上角挂小红点（有未读消息时自己亮起来）
        LiveEvents.AttachPhoneDot(phoneBtn);

        UiSounds.WireAll(this);

        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;

        FadeOutChapterTitles(titleLabel, subtitleLabel);

        if (TryResumeChapter())
            return;

        DialogueManager.Instance.PlaySequence(ChapterId, "intro", OnIntroFinished);
    }

    /// <summary>发呆 12 秒 → 手机热点轻轻呼吸（引导去看旧聊天）</summary>
    public override void _Process(double delta)
    {
        base._Process(delta);
        if (chatOpen)
        {
            lastActivityMsec = Time.GetTicksMsec();
            return;
        }

        var dm = DialogueManager.Instance;
        if (dm != null && dm.IsBusy)
        {
            lastActivityMsec = Time.GetTicksMsec();
            return;
        }

        if (!hotspotsRoot.Visible || nightStarted)
            return;

        if (Time.GetTicksMsec() - lastActivityMsec < 2800)
            return;

        lastActivityMsec = Time.GetTicksMsec();

        if (!phoneSeenOnce && glows.TryGetValue("phone", out var glow) && glow != null)
            HotspotGlow.Pulse(glow, 0f);
    }

    private void OnIntroFinished()
    {
        hotspotsRoot.Visible = true;
        hintLabel.Visible = true;
        lastActivityMsec = Time.GetTicksMsec();
        if (glows.TryGetValue("phone", out var phoneGlow) && phoneGlow != null)
            HotspotGlow.Pulse(phoneGlow, 0.3f);
        UpdateHint();

        // "手机活起来"：凌晨的宿舍里，li-lab 群有人还在报仪器空档
        LiveEvents.Fire(this, "ch06", "ch06_sanjin_lab");

        // 分手之后，宝宝那头迟到的两句收尾（对不起 / 照顾好自己）
        LiveEvents.Fire(this, "ch06", "ch06_baobao_sorry");
        LiveEvents.Fire(this, "ch06", "ch06_baobao_care");

        // 回声：那句晚安最后什么都没发，妈的灯也跟着亮到了后半夜（选了别的就不会来）
        LiveEvents.Fire(this, "ch06", "echo_ch06_ma_night");
    }

    private void UpdateHint()
    {
        if (nightStarted)
        {
            hintLabel.Visible = false;
            return;
        }
        hintLabel.Text = phoneSeenOnce
            ? DataStore.Text("hint.ch06_done")
            : DataStore.Text("hint.ch06", phoneSeenOnce ? 1 : 0, 1);
    }

    // ==================== 手机：打开旧聊天 ====================

    /// <summary>背包里打开手机，和点桌上那只走同一段旧聊天。</summary>
    protected override bool OnBagPhoneOpened()
    {
        if (finished || nightStarted || chatOpen || hotspotsRoot == null || !hotspotsRoot.Visible)
            return false;
        var dm = DialogueManager.Instance;
        if (dm != null && dm.IsBusy)
            return false;
        OnPhonePressed();
        return true;
    }

    private void OnPhonePressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || chatOpen)
            return;

        lastActivityMsec = Time.GetTicksMsec();
        var btn = GetNode<Button>("Hotspots/PhoneBtn");
        HotspotGlow.Sparkle(btn);

        if (!phoneSeenOnce)
        {
            phoneSeenOnce = true;
            ChapterObjectives.Complete(6, "phone");
            UpdateHint();
            dm.PlaySequence(ChapterId, "open_phone", OpenOldChat);
        }
        else
        {
            OpenOldChat();
        }
    }

    /// <summary>
    /// 打开和她的旧聊天（只读 + 幽灵打字，内容在 data/chat/ch06_old_chat.json）。
    /// 第一次收起手机后会播"打了又删"的感想，然后进入深夜选择。
    /// </summary>
    private void OpenOldChat()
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
            if (firstTime && !nightStarted)
            {
                nightStarted = true;
                UpdateHint();
                DialogueManager.Instance.PlaySequence(ChapterId, "after_chat", () =>
                {
                    // 第三轮：删不掉的合照——他翻到相册里他们的第一张照片，
                    // 按了删除。照片先裂开，然后整张碎掉。黑场一行字。
                    DialogueManager.Instance.PlaySequence(ChapterId, "photo_delete", () =>
                    {
                        AddChild(new ShatterPhoto(() =>
                        {
                            DialogueManager.Instance.PlaySequence(ChapterId, "after_shatter", () =>
                            {
                                DialogueManager.Instance.ShowChoice(ChapterId, "night", OnNightChosen);
                            });
                        }));
                    });
                });
            }
        };
        overlay.Open("ch06_old_chat");
    }

    // ==================== 彩蛋热点 ====================

    private void OnAshtrayPressed(Button btn)
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || chatOpen)
            return;

        lastActivityMsec = Time.GetTicksMsec();
        HotspotGlow.Sparkle(btn);
        ChapterObjectives.Complete(6, "flavor");
        ashtrayStage++;
        string seq = ashtrayStage switch
        {
            1 => "egg_ashtray_1",
            2 => "egg_ashtray_2",
            3 => "egg_ashtray_3",
            _ => "egg_ashtray_more",
        };
        dm.PlaySequence(ChapterId, seq, null);
    }

    private void OnEarphonePressed(Button btn)
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || chatOpen || earphoneTaken)
            return;

        lastActivityMsec = Time.GetTicksMsec();
        earphoneTaken = true;
        HotspotGlow.Sparkle(btn);
        btn.Disabled = true;
        dm.PlaySequence(ChapterId, "explore_earphone", () =>
        {
            FindHiddenItem("earphone");
            earphonePatch?.Disappear(); // 耳机从桌上消失（第二十轮 F1）
        });
    }

    // ==================== 深夜选择 → 天亮收尾 ====================

    private void OnNightChosen(int index)
    {
        ChapterObjectives.Complete(6, "night");
        DialogueManager.Instance.PlaySequence(ChapterId, $"night_{index}", PlayOutro);
    }

    /// <summary>天亮了：背景从深夜宿舍淡切到白天的实验室，再接尾声</summary>
    private void PlayOutro()
    {
        if (finished)
            return;
        finished = true;
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;

        var dayLab = GD.Load<Texture2D>("res://assets/art/backgrounds/day_lab_v4.jpg");
        // 天亮了：深夜那首退场，回到主题曲（跟着画面一起淡过来）
        AudioManager.Instance?.PlayBgm(AudioManager.BgmExTheme, -14f, 2.2f);
        var tw = CreateTween();
        tw.TweenProperty(background, "modulate:a", 0f, 0.8);
        tw.TweenCallback(Callable.From(() =>
        {
            background.Texture = dayLab;
            // 第二十轮 F1：天亮换到实验室，宿舍桌上的耳机贴片跟着夜色一起退场
            if (earphonePatch != null)
                earphonePatch.Visible = false;
        }));
        tw.TweenProperty(background, "modulate:a", 1f, 1.0);
        tw.TweenInterval(0.4);
        tw.TweenCallback(Callable.From(() =>
        {
            DialogueManager.Instance.PlaySequence(ChapterId, "outro", () =>
            {
                // r13：第五章之后不再是"试玩结束"，接上正式剧情 第六章《碧蓝蓝天》
                GoToNextChapter("res://scenes/chapters/ch07/ch07.tscn", 7);
            });
        }));
    }
}

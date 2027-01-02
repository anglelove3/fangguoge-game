using Godot;

/// <summary>
/// 第五章：晚安（第二十二轮新增——分手当夜）
///
/// 流程：咖啡馆出来（暮色）→ 摸黑回宿舍（室友不在，泡面碗还在）
///      → 掏手机，对着那个聊天框三选一（发「到家了吗」/ 打了又删 / 扣下洗脸）
///      → 妈的消息 → 关灯躺下，谁也没说晚安 → 凌晨，接第六章《手滑》
///
/// 【这一章是"空"的一章】没有数值起伏、没有新角色、甚至没有几句话——
/// 分手当夜本来就是这样：世界照常运转，只有你停下来了。
/// 三选一的正确答案不存在：发了没回、删了也好、洗脸也好，夜都得自己熬过去。
///
/// 【衔接】intro 紧接第三章咖啡馆分手（同一天深夜）；outro 的「睡不着」
/// 直接喂给第六章《手滑》的「凌晨一点半」。
/// </summary>
public partial class Ch05 : ChapterBase
{
    private const string ChapterId = "ch05";

    private TextureRect background;
    private Control hotspotsRoot;
    private Label hintLabel;
    private Button phoneBtn;
    private Button bedBtn;
    private Control phoneGlow;

    private bool phoneDone;  // 三选一做完了（妈的消息也跟着演完）
    private bool finished;   // 尾声播放中

    private ulong lastPhonePulse;
    private const ulong PhonePulseMsec = 2800;

    protected override void OnChapterReady()
    {
        GD.Print("第五章：晚安 —— 分手当夜，谁也没说晚安");

        AudioManager.Instance?.PlayBgm(AudioManager.BgmExDark, -15f, 2.0f); // 分手当夜——沉重比孤独更贴（第二十四轮 F35）

        background = GetNode<TextureRect>("Background");
        hotspotsRoot = GetNode<Control>("Hotspots");
        hintLabel = GetNode<Label>("HintLabel");
        phoneBtn = GetNode<Button>("Hotspots/PhoneBtn");
        bedBtn = GetNode<Button>("Hotspots/BedBtn");

        // 开场还在咖啡馆外的雨夜街口，回到宿舍再切回宿舍夜景。
        background.Texture = GD.Load<Texture2D>("res://assets/art/backgrounds/ch15_street_v4.jpg");

        phoneBtn.Pressed += OnPhonePressed;
        bedBtn.Pressed += OnBedPressed;

        phoneGlow = HotspotGlow.Attach(phoneBtn);
        HotspotGlow.Attach(bedBtn);

        // 手机在书桌前沿，屏幕亮着。床上那只已经盖掉。
        ArtAnchor.TrackFraction(phoneBtn, new Rect2(0.69f, 0.555f, 0.055f, 0.05f));
        ArtAnchor.TrackFraction(bedBtn, new Rect2(0.58f, 0.64f, 0.40f, 0.34f));    // 右侧那张床

        // "点万物有回应"：左边的床、桌上的灯、地上的拖鞋、衣柜（data/flavor/ch05.json）
        AddChild(FlavorSpots.Create(hotspotsRoot, "ch05"));
        phoneBtn.MoveToFront();
        bedBtn.MoveToFront();

        UiSounds.WireAll(this);

        // 开场先只有对白
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;
        bedBtn.Visible = false;

        FadeOutChapterTitles(titleLabel, subtitleLabel);

        if (TryResumeChapter())
            return;

        DialogueManager.Instance.PlaySequence(ChapterId, "intro", ShowDormThenArrive);
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || !hotspotsRoot.Visible || finished || phoneDone)
            return;

        if (Time.GetTicksMsec() - lastPhonePulse < PhonePulseMsec)
            return;

        lastPhonePulse = Time.GetTicksMsec();
        if (phoneGlow != null)
            HotspotGlow.Pulse(phoneGlow, 0f);
    }

    /// <summary>这一段正等他拿手机。背包里打开手机，和点桌上那只是同一段。</summary>
    protected override bool OnBagPhoneOpened()
    {
        if (finished || phoneDone || hotspotsRoot == null || !hotspotsRoot.Visible)
            return false;
        var dm = DialogueManager.Instance;
        if (dm != null && dm.IsBusy)
            return false;
        OnPhonePressed();
        return true;
    }

    private void ShowDormThenArrive()
    {
        ShowDormBackground();
        DialogueManager.Instance.PlayLines(new System.Collections.Generic.List<DialogueLine>
        {
            new() { Speaker = "我", Text = "（走到宿舍楼下的时候，脚有点沉。）" },
            new() { Speaker = "我", Text = "（先去阳台站一会儿。烟点着了，火很小。）" },
        }, () =>
        {
            AddChild(new BalconyLight(() =>
                DialogueManager.Instance.PlaySequence(ChapterId, "arrive", OnArriveFinished)));
        });
    }

    private void ShowDormBackground()
    {
        if (background == null)
            return;
        background.Texture = GD.Load<Texture2D>("res://assets/art/backgrounds/dorm_break_night_v4.jpg");
    }

    private void OnArriveFinished()
    {
        DialogueManager.Instance.PlaySequence(ChapterId, "phone_lead", () =>
        {
            hotspotsRoot.Visible = true;
            phoneBtn.Visible = true;
            lastPhonePulse = Time.GetTicksMsec();
            if (phoneGlow != null)
                HotspotGlow.Pulse(phoneGlow, 0.2f);
            UpdateHint();
        });
    }

    private void UpdateHint()
    {
        if (finished)
        {
            hintLabel.Visible = false;
            return;
        }
        hintLabel.Visible = true;
        hintLabel.Text = DataStore.Text(phoneDone ? "hint.ch05_sleep" : "hint.ch05");
    }

    // ==================== 手机：三选一 ====================

    private void OnPhonePressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || finished || phoneDone)
            return;

        lastPhonePulse = Time.GetTicksMsec();
        HotspotGlow.Sparkle(phoneBtn);
        hintLabel.Visible = false;

        // 限时 15 秒：什么都不点，光标闪到熄屏——沉默也是这一章的第四个选项
        DialogueManager.Instance.ShowChoice(ChapterId, "goodnight", OnGoodnightChosen, 15f, OnGoodnightTimeout);
    }

    private void OnGoodnightTimeout()
    {
        var dm = DialogueManager.Instance;
        // 沉默记账（99 = 没发出去的那一种），回顾册不收它，但存档认得
        GameManager.Instance.RecordChoice($"{ChapterId}_goodnight", 99);
        dm.PlaySequence(ChapterId, "choice_silence", () =>
        {
            dm.PlaySequence(ChapterId, "mom_msg", () =>
            {
                dm.PlaySequence(ChapterId, "qq_hint", OpenQqDiscovery);
            });
        });
    }

    private void OnGoodnightChosen(int index)
    {
        var dm = DialogueManager.Instance;
        // 勇气已由 DialogueManager.ShowChoice 按 ch05.json 结算，这里只走分支演出。

        // 第三轮 A1：选「删了」→ 先播逐字删除演出（那句话在屏幕上自己消失），再进对白
        System.Action playLines = () =>
        {
            dm.PlaySequence(ChapterId, $"choice_{index}", () =>
            {
                // 妈的消息：不管你选了哪条路，妈都会在这个点冒出来
                dm.PlaySequence(ChapterId, "mom_msg", () =>
                {
                    // 第三轮：出轨线的「发现时刻」——妈的消息之后，他睡不着，翻到她的 QQ 空间
                    dm.PlaySequence(ChapterId, "qq_hint", OpenQqDiscovery);
                });
            });
        };

        if (index == 1)
        {
            AddChild(new DraftErase("到家了吗", playLines));
        }
        else
        {
            playLines();
        }
    }

    /// <summary>
    /// 打开手机让他自己翻 QQ 空间（第三轮：伤害的发现由玩家亲手完成）——
    /// 点开 QQ → 空间 → 那张照片 → 发现演出 → 放下手机 → 台词「原来那天她说在加班」。
    /// </summary>
    private void OpenQqDiscovery()
    {
        var overlay = GD.Load<PackedScene>("res://scenes/ui/chat/chat_overlay.tscn")
            .Instantiate<ChatOverlay>();
        AddChild(overlay);
        overlay.Closed += () =>
        {
            lastPhonePulse = Time.GetTicksMsec();
            var dm = DialogueManager.Instance;
            string seq = QqSpaceView.DiscoveredOnce ? "qq_reveal" : "qq_skip";
            GameManager.Instance.RecordChoice("qq_discovered", QqSpaceView.DiscoveredOnce ? 1 : 0);
            dm.PlaySequence(ChapterId, seq, () =>
            {
                phoneDone = true;
                bedBtn.Visible = true;
                UpdateHint();
            });
        };
        // qq_hint 已说明要去看空间：直开 QQ，别先卡在锁屏
        DialogueManager.Instance?.ShowMetaToast(
            "系统 · QQ 空间",
            "社交模拟：动态三条 → 点开照片触发发现演出。伤害由玩家亲手翻出。");
        overlay.OpenPhoneApp("qq");
    }

    // ==================== 睡下：接《手滑》 ====================

    private void OnBedPressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || finished || !phoneDone)
            return;

        finished = true;
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;

        dm.PlaySequence(ChapterId, "outro", () =>
        {
            // 凌晨的宿舍——下一章《手滑》开场就是"凌晨一点半，手滑点开了旧聊天"
            GoToNextChapter("res://scenes/chapters/ch06/ch06.tscn", 6);
        });
    }
}

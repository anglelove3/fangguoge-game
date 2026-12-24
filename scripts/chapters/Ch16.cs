using Godot;
using System.Collections.Generic;

/// <summary>
/// 第十六章：今天天气晴
///
/// 流程（2026 年 7 月 19 日周日，台风过境）：
///   蒙太奇   —— 3~7 月六个日子快闪（网咖天亮 / 她路过往楼下 / 答辩 / 五月晴天约定 / 毕业还耳机 / 车票）
///   实验室   —— 台风天，她三条消息（18:42 台风 / 18:43 我妈问我什么时候回来 / 18:51 没事）
///   备忘录   —— 他写下「今天天气晴」（five 个字，回收五月的约定）
///   最终选择 —— final 三选一：发给她（好感+5/勇气+10）/ 改成别的（+1/+2）/ 删掉（勇气−3）
///   尾声     —— 台风过境天真的晴了 → 接旅行篇《去南昌》
///
/// 【这一章的重心】
/// 全流程最后一次大额加减。前面十五章攒下来的好感与勇气，在这里定生死——
/// 发出去的人，可能刚好跨过 85 的那条线；删掉的人，可能刚好掉到 60 以下。
/// 但这一章不告诉玩家阈值，只告诉玩家：那句话写出来了，光标在闪。
///
/// 【美术】TyphoonLabArt 程序绘制（台风天实验室 + 窗 + 雨 + 树），尾声推 Clear=1 放晴。
/// </summary>
public partial class Ch16 : ChapterBase
{
    private const string ChapterId = "ch16";

    // ==================== 章节参数（data/chapters/ch16.json） ====================

    private class ChapterConfig
    {
        public string JieContact { get; set; } = "";
        public string JieChat { get; set; } = "";
        public Dictionary<string, string> Gates { get; set; } = new();
    }

    private ChapterConfig cfg = new();

    private void UnlockGate(string key)
    {
        if (cfg.Gates != null && cfg.Gates.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v))
            RecordChoice(v, 0);
    }

    // ==================== 节点 ====================

    private TyphoonLabArt art;
    private TextureRect bgStorm;
    private TextureRect bgClear;
    private MontageReel montage;
    private Label hintLabel;

    private Control hotspotsRoot;
    private Control flavorLab;
    private Button phoneBtn;
    private Button windowBtn;
    private Control phoneGlow;
    private Control windowGlow;
    private Control phoneDot;   // 手机未读红点（她三条消息还热着）

    // ==================== 进度 ====================

    private enum Phase { Montage, Lab, Note, Final, Done }
    private Phase phase = Phase.Montage;

    private bool finished;
    private bool phoneOpened;   // 三条台风消息看过之后，才能去窗边写备忘录

    private ulong lastActivityMsec;
    private const ulong IdleHintDelayMsec = 12000;

    // ==================== 开场 ====================

    protected override void OnChapterReady()
    {
        GD.Print("第十六章：今天天气晴 —— 台风会过。话要说出去，才算数。");

        // 回声：第十五章靠肩那晚，她后来道谢外套
        LiveEvents.Fire(this, "ch16", "echo_ch15_jie_shoulder");

        cfg = DataStore.LoadJson<ChapterConfig>("res://data/chapters/ch16.json") ?? new ChapterConfig();

        art = GetNode<TyphoonLabArt>("Lab");
        bgStorm = GetNode<TextureRect>("Storm");
        bgClear = GetNode<TextureRect>("ClearSky");
        montage = GetNode<MontageReel>("Montage");
        hintLabel = GetNode<Label>("HintLabel");

        hotspotsRoot = GetNode<Control>("Hotspots");
        phoneBtn = GetNode<Button>("Hotspots/PhoneBtn");
        windowBtn = GetNode<Button>("Hotspots/WindowBtn");

        phoneBtn.Pressed += OnPhonePressed;
        windowBtn.Pressed += OnWindowPressed;
        phoneGlow = HotspotGlow.Attach(phoneBtn);
        windowGlow = HotspotGlow.Attach(windowBtn);

        // 手机右上角的未读红点（她三条消息还热着；开过手机就灭）
        phoneDot = new ChapterHudDot { Name = "PhoneNewDot" };
        phoneBtn.AddChild(phoneDot);

        flavorLab = MakeFlavorLayer("ch16_lab");

        UiSounds.WireAll(this);

        // 开场：台风正紧，屋里偏暗；蒙太奇先放
        StoryClock.ClearSegment();
        art.Storm = 1f;
        art.Clear = 0f;
        art.Dim = 0.45f;

        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;
        flavorLab.Visible = false;
        HideAllHotspots();

        montage.Visible = false;
        FadeOutChapterTitles(titleLabel, subtitleLabel);

        if (TryResumeChapter())
            return;

        // 先垫两句心声，再进蒙太奇，避免一开章直接黑底快闪
        DialogueManager.Instance.PlayLines(new List<DialogueLine>
        {
            new() { Speaker = "我", Text = "（台风还没来的那几个月，像被人快进过。）" },
            new() { Speaker = "我", Text = "（三月到七月。六个日子，闪过去。）" },
        }, () =>
        {
            montage.Finished += StartLab;
            montage.Begin();
        });
    }

    private Control MakeFlavorLayer(string flavorId)
    {
        var layer = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hotspotsRoot.AddChild(layer);
        hotspotsRoot.MoveChild(layer, 0);
        AddChild(FlavorSpots.Create(layer, flavorId));
        return layer;
    }

    private void HideAllHotspots()
    {
        if (phoneBtn != null) phoneBtn.Visible = false;
        if (windowBtn != null) windowBtn.Visible = false;
        if (phoneDot != null) phoneDot.Visible = false;
    }

    public override void _ExitTree()
    {
        StoryClock.ClearSegment();
        base._ExitTree();
    }

    // ==================== 发呆提示 ====================

    public override void _Process(double delta)
    {
        base._Process(delta);
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || dm.IsUiSuppressed)
        {
            lastActivityMsec = Time.GetTicksMsec();
            return;
        }

        if (!hotspotsRoot.Visible || finished)
            return;

        if (Time.GetTicksMsec() - lastActivityMsec < IdleHintDelayMsec)
            return;

        lastActivityMsec = Time.GetTicksMsec();
        float delay = 0f;
        if (phase == Phase.Lab)
        {
            HotspotGlow.Pulse(!phoneOpened ? phoneGlow : windowGlow, delay);
        }
    }

    // ==================== 蒙太奇 → 实验室 ====================

    private void StartLab()
    {
        phase = Phase.Lab;
        StoryClock.UseSegment("lab");

        // 她的三条台风消息这时候才在微信里可见（玩家开手机能看到）
        UnlockGate("storm");

        // 蒙太奇整体淡出（它自己铺着底色，淡掉之后实验室才露出来）
        if (montage != null && GodotObject.IsInstanceValid(montage))
        {
            var fade = CreateTween();
            fade.TweenProperty(montage, "modulate:a", 0.0f, 0.8f);
            fade.TweenCallback(Callable.From(() =>
            {
                if (montage != null && GodotObject.IsInstanceValid(montage))
                {
                    montage.Visible = false;
                    montage.QueueFree();
                }
            }));
        }

        var tw = CreateTween();
        tw.TweenProperty(art, "Dim", 0.22f, 1.6f)
          .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);

        void AfterLab()
        {
            DialogueManager.Instance.PlaySequence(ChapterId, "heart_storm", ShowLabIdle);
        }
        // 二周目轻认人：走过后来，台风夜再写那五个字前多一句
        var gm = GameManager.Instance;
        bool ng = gm != null && (gm.HasChoice("ng_plus")
            || gm.HasChoice("ending_seen_1") || gm.HasChoice("ending_seen_2")
            || gm.HasChoice("ending_seen_3") || gm.HasChoice("ending_seen_4"));
        if (ng && gm != null && !gm.HasChoice("ch16_ng_lab"))
        {
            gm.RecordChoice("ch16_ng_lab", 1);
            DialogueManager.Instance.PlaySequence(ChapterId, "lab_ng", () =>
                DialogueManager.Instance.PlaySequence(ChapterId, "lab", AfterLab));
        }
        else
        {
            DialogueManager.Instance.PlaySequence(ChapterId, "lab", AfterLab);
        }
    }

    /// <summary>实验室可自由看：点手机（微信三条）/ 点窗外（接着写备忘录）</summary>
    private void ShowLabIdle()
    {
        phase = Phase.Lab;
        hotspotsRoot.Visible = true;
        flavorLab.Visible = true;
        phoneBtn.Visible = true;
        windowBtn.Visible = true;
        phoneDot.Visible = true;
        lastActivityMsec = Time.GetTicksMsec();
        UpdateHint();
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
            case Phase.Lab:
                ShowHint("hint.ch16_lab");
                break;
            case Phase.Note:
                ShowHint("hint.ch16_note");
                break;
            default:
                hintLabel.Visible = false;
                break;
        }
    }

    private void ShowHint(string key)
    {
        hintLabel.Visible = true;
        hintLabel.Text = DataStore.Text(key);
    }

    // ==================== 点手机：看她的三条消息 ====================

    private void OnPhonePressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || dm.IsUiSuppressed || finished || phase != Phase.Lab)
            return;

        HotspotGlow.Sparkle(phoneBtn);
        OpenPhone(cfg.JieChat, () =>
        {
            if (!GodotObject.IsInstanceValid(this))
                return;
            phoneOpened = true;
            phoneDot.Visible = false;
            lastActivityMsec = Time.GetTicksMsec();
            UpdateHint();
        });
    }

    private void OpenPhone(string chatId, System.Action onClose)
    {
        if (string.IsNullOrEmpty(chatId))
            return;
        var overlay = GD.Load<PackedScene>("res://scenes/ui/chat/chat_overlay.tscn")
            .Instantiate<ChatOverlay>();
        AddChild(overlay);
        overlay.Closed += () => onClose?.Invoke();
        overlay.Open(chatId);
    }

    // ==================== 点窗外：写备忘录 ====================

    private void OnWindowPressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || dm.IsUiSuppressed || finished || phase != Phase.Lab)
            return;

        HotspotGlow.Sparkle(windowBtn);
        if (!phoneOpened)
        {
            DialogueManager.Instance?.ShowMetaToast("先看手机", "她那三条还热着。看过再去窗边写。");
            HotspotGlow.Pulse(phoneGlow, 0f);
            OnPhonePressed();
            return;
        }
        phase = Phase.Note;
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;
        flavorLab.Visible = false;

        StoryClock.UseSegment("note");
        var tw = CreateTween();
        tw.TweenProperty(art, "Dim", 0.34f, 1.2f)
          .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);

        dm.PlaySequence(ChapterId, "note", ShowFinal);
    }

    // ==================== 最终选择 ====================

    private void ShowFinal()
    {
        StoryClock.UseSegment("final");
        // 限时 18 秒：光标闪着也不点——沉默也是第四种落笔
        DialogueManager.Instance.ShowChoice(ChapterId, "final", OnFinalChosen, 18f, OnFinalTimeout);
    }

    private void OnFinalTimeout()
    {
        // 99 = 没发出去的那一种（和第五章晚安沉默同口径）
        GameManager.Instance.RecordChoice($"{ChapterId}_final", 99);
        UnlockGate("deleted");
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, "choice_silence", StartOutro);
    }

    private void OnFinalChosen(int index)
    {
        // 三个分支各埋各的钥匙：微信里的回声 + 备忘录 App 的三态都靠它
        UnlockGate(index switch
        {
            0 => "sent",
            1 => "soft",
            _ => "deleted",
        });

        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"beat_{index}", StartOutro);
    }

    // ==================== 尾声：台风过境，天晴 ====================

    private void StartOutro()
    {
        StoryClock.UseSegment("dawn");

        // 音乐跟着天晴走：苦涩转释然（PianoBetween）→ 主旋律回归（Gym1，序章那首歌）
        // 整章的情绪出口在这里——画面放晴、雨停，那首歌回来了。
        AudioManager.Instance?.PlayBgm(AudioManager.BgmSunTheme, -19f, 4.0f);

        // 雨停、天放晴、屋里亮起来（2.8 秒，慢，但看得见）
        var tw = CreateTween();
        tw.SetParallel(true);
        tw.TweenProperty(art, "Storm", 0f, 2.2f)
          .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tw.TweenProperty(art, "Clear", 1f, 2.8f)
          .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tw.TweenProperty(bgClear, "modulate:a", 1.0f, 2.8f)
          .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tw.TweenProperty(art, "Dim", 0.04f, 2.4f)
          .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);

        DialogueManager.Instance.PlaySequence(ChapterId, "outro", FinishChapter);
    }

    /// <summary>
    /// 自检专用：直接从最终选择开始跑（跳过蒙太奇与实验室），验证 beat_X → outro → 结局页跳转。
    /// 驱动脚本 scene.call("DebugRunFinal", branch) 调用。
    /// </summary>
    public void DebugRunFinal(int branch)
    {
        if (finished)
            return;
        GD.Print($"[自检] 直接起最终选择分支 {branch}");
        OnFinalChosen(branch);
    }

    private void FinishChapter()
    {
        if (finished)
            return;
        finished = true;
        phase = Phase.Done;
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;

        GameManager.Instance.RecordRelationshipEvent("jie", "ch16_final");

        // 天晴以后先出发——垫一句再切南昌，别台风一停就硬跳站台
        DialogueManager.Instance?.ShowMetaToast("先出发", "天晴了。先走过几段路，再回那间有阳台的屋子。");
        DialogueManager.Instance?.HoldMetaToasts(2.6f);
        GetTree().CreateTimer(1.1).Timeout += () =>
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
                return;
            GoToNextChapter("res://scenes/chapters/ch19/ch19.tscn", 19);
        };
    }

    public override int CapturePhase() => (int)phase;

    public override Dictionary<string, int> CaptureFlags() => new()
    {
        ["phoneOpened"] = phoneOpened ? 1 : 0,
    };

    public override bool RestoreChapterProgress(ChapterProgressSave progress)
    {
        phoneOpened = progress?.flags != null && progress.flags.TryGetValue("phoneOpened", out int p) && p != 0;
        phase = (Phase)progress.phase;
        if (phase == Phase.Montage)
            return false;
        montage.Visible = false;
        UnlockGate("storm");
        if (phase == Phase.Lab)
        {
            ShowLabIdle();
            if (phoneOpened) phoneDot.Visible = false;
            return true;
        }
        if (phase == Phase.Note || phase == Phase.Final)
        {
            hotspotsRoot.Visible = false;
            flavorLab.Visible = false;
            StoryClock.UseSegment(phase == Phase.Final ? "final" : "note");
            if (string.IsNullOrEmpty(progress.sequenceId) && string.IsNullOrEmpty(progress.choiceGroupId))
            {
                if (phase == Phase.Final)
                    ShowFinal();
                else
                    DialogueManager.Instance.PlaySequence(ChapterId, "note", ShowFinal);
            }
            return true;
        }
        return false;
    }
}

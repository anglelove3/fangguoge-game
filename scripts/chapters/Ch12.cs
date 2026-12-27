using Godot;
using System.Collections.Generic;

/// <summary>
/// 第十二章：向南
///
/// 流程（五幕，一天 + 前夜）：
///   第 1 幕 周六夜·宿舍 —— 她那句「出门全靠走」→ why 三选（告知 / 套话 / 保密）
///                          → 收拾行装（充电器 / 雨衣）→ 心声 → 睡
///   第 2 幕 周日清晨·国道 —— RideTrack 滚行启动 → 早点摊一碗面 → 电量节点（charge1：稳 / 赌）
///   第 3 幕 中午·充电小店 —— 老板、火腿肠、她的消息（按 why 线分流）→ 心声 → 出店
///   第 4 幕 下午·雨 —— rain 三选（继续骑 / 桥洞等 / 先问她）→ 雨停 → 第三次充电（按 charge1 分流）
///   第 5 幕 黄昏·临江 —— 路牌掠过 → 电量结算（A 骑到街口 / B 推 5km 坡道）→「我到了」→ 尾声
///
/// 【两个机制】
///   1. 全程三线分层：why 的选择决定她"知不知道他要来"，之后每一段聊天消息
///      都按 ch12_gate_{段落}_{线} 三份互斥钥匙放行——选哪条线，全程只看得见哪条线。
///   2. 电量跨章联动：charge1 的选择一路连锁到第三次充电（B 线排队只充到 80%），
///      最终决定黄昏"骑到街口"还是"推着车走完最后 5 公里"——联动到第十二章开场。
/// </summary>
public partial class Ch12 : ChapterBase
{
    private const string ChapterId = "ch12";

    // ==================== 章节参数（data/chapters/ch12.json） ====================

    private class ChapterConfig
    {
        public string JieContact { get; set; } = "";
        public string JieChat { get; set; } = "";
        public string ScooterSfx { get; set; } = "";
        public string GatePrefix { get; set; } = "ch12_gate_";
        public Dictionary<string, string> Gates { get; set; } = new();
    }

    private ChapterConfig cfg = new();

    /// <summary>why 选择 0/1/2 → 线字符 a/b/c（聊天分层钥匙的一部分）</summary>
    private static string LineChar(int whyIndex) => "abc"[Mathf.Clamp(whyIndex, 0, 2)].ToString();

    /// <summary>解锁一把"段落+线"组合钥匙：这一段的聊天里，只有玩家选中的那条线会渲染</summary>
    private void UnlockLineGate(string seg)
    {
        RecordChoice($"{cfg.GatePrefix}{seg}_{LineChar(whyIndex)}", 0);
    }

    /// <summary>解锁共通段钥匙（eve 段：她的到家消息不分线）</summary>
    private void UnlockGate(string key)
    {
        if (cfg.Gates != null && cfg.Gates.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v))
            RecordChoice(v, 0);
    }

    // ==================== 节点 ====================

    private TextureRect bgDorm;
    private TextureRect bgShop;
    private RideTrack ride;

    private Control hotspotsRoot;
    private Control flavorDorm;
    private Control flavorShop;
    private Label hintLabel;

    private Button phoneBtn;
    private Button bedBtn;
    private Button chargerBtn;
    private Button raincoatBtn;
    private Button shopPhoneBtn;
    private Button shopExitBtn;

    private Control phoneGlow;
    private Control bedGlow;
    private Control chargerGlow;
    private Control raincoatGlow;
    private Control shopPhoneGlow;
    private Control shopExitGlow;

    // ==================== 进度 ====================

    private enum Phase { Eve, Road1, Shop, Road2, Road3 }
    private Phase phase = Phase.Eve;

    private int whyIndex = -1;       // 第 1 幕：她知不知道（0 告知 / 1 套话 / 2 保密）
    private int packed;              // 第 1 幕：行装点了几件（0~2）
    private int chargeIndex = -1;    // 第 2 幕：电量选择（0 稳 / 1 赌）
    private bool shopMsgDone;        // 第 3 幕：她的消息看过了
    private int rainIndex = -1;      // 第 4 幕：雨的选择
    private bool finished;           // 尾声播放中

    private ulong lastActivityMsec;
    private const ulong IdleHintDelayMsec = 12000;

    // ==================== 开场 ====================

    protected override void OnChapterReady()
    {
        GD.Print("第十二章：向南 —— 99 公里");

        // 回声：「出门全靠走」你回得认真——她笑了好久（选择门控）
        LiveEvents.Fire(this, ChapterId, "echo_ch12_jie_why");

        cfg = DataStore.LoadJson<ChapterConfig>("res://data/chapters/ch12.json") ?? new ChapterConfig();

        AudioManager.Instance?.PlayBgm(AudioManager.BgmSunTheme, -16f, 1.5f);

        bgDorm = GetNode<TextureRect>("Background");
        bgShop = GetNode<TextureRect>("ShopLayer");
        ride = GetNode<RideTrack>("RideTrack");

        hotspotsRoot = GetNode<Control>("Hotspots");
        hintLabel = GetNode<Label>("HintLabel");

        phoneBtn = GetNode<Button>("Hotspots/PhoneBtn");
        bedBtn = GetNode<Button>("Hotspots/BedBtn");
        chargerBtn = GetNode<Button>("Hotspots/ChargerBtn");
        raincoatBtn = GetNode<Button>("Hotspots/RaincoatBtn");
        shopPhoneBtn = GetNode<Button>("Hotspots/ShopPhoneBtn");
        shopExitBtn = GetNode<Button>("Hotspots/ShopExitBtn");

        phoneBtn.Pressed += OnPhonePressed;
        bedBtn.Pressed += OnBedPressed;
        chargerBtn.Pressed += OnChargerPressed;
        raincoatBtn.Pressed += OnRaincoatPressed;
        shopPhoneBtn.Pressed += OnShopPhonePressed;
        shopExitBtn.Pressed += OnShopExitPressed;

        phoneGlow = HotspotGlow.Attach(phoneBtn);
        bedGlow = HotspotGlow.Attach(bedBtn);
        chargerGlow = HotspotGlow.Attach(chargerBtn);
        raincoatGlow = HotspotGlow.Attach(raincoatBtn);
        shopPhoneGlow = HotspotGlow.Attach(shopPhoneBtn);
        shopExitGlow = HotspotGlow.Attach(shopExitBtn);

        // 热点位置按"美术图比例"登记
        ArtAnchor.TrackFraction(phoneBtn, new Rect2(0.50f, 0.50f, 0.08f, 0.07f)); // 书桌上的手机
        ArtAnchor.TrackFraction(bedBtn, new Rect2(0.58f, 0.64f, 0.40f, 0.34f));    // 右侧那张床
        ArtAnchor.TrackFraction(chargerBtn, new Rect2(0.52f, 0.56f, 0.08f, 0.06f)); // 桌上的充电器
        ArtAnchor.TrackFraction(raincoatBtn, new Rect2(0.02f, 0.36f, 0.14f, 0.40f)); // 进门左侧
        ArtAnchor.TrackFraction(shopPhoneBtn, new Rect2(0.58f, 0.40f, 0.16f, 0.18f)); // 陆洵手边的碗和手机
        ArtAnchor.TrackFraction(shopExitBtn, new Rect2(0.72f, 0.28f, 0.27f, 0.48f));  // 小店右侧的国道

        // "点万物有回应"：宿舍 / 小店各一层
        flavorDorm = MakeFlavorLayer("ch12_dorm");
        flavorShop = MakeFlavorLayer("ch12_shop");

        // 骑行层：底图 + 电机声先备好（层默认隐藏）
        ride.SetBackground(GD.Load<Texture2D>("res://assets/art/ride/v2_99km/backdrop_morning_1080p.jpg"));
        if (!string.IsNullOrEmpty(cfg.ScooterSfx) && ResourceLoader.Exists(cfg.ScooterSfx))
            ride.SetEngineStream(GD.Load<AudioStream>(cfg.ScooterSfx));

        UiSounds.WireAll(this);

        // 第 1 幕用章节主时刻（1 月 17 日 周六 21:40）
        StoryClock.ClearSegment();

        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;
        HideAllHotspots();
        phoneBtn.Visible = true;
        flavorShop.Visible = false;

        FadeOutChapterTitles(titleLabel, subtitleLabel);

        if (TryResumeChapter())
            return;

        DialogueManager.Instance.PlaySequence(ChapterId, "intro", OnIntroFinished);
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
        foreach (var btn in new[] { phoneBtn, bedBtn, chargerBtn, raincoatBtn, shopPhoneBtn, shopExitBtn })
        {
            if (btn != null)
                btn.Visible = false;
        }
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
        if (dm == null || dm.IsUiSuppressed)
        {
            lastActivityMsec = Time.GetTicksMsec();
            return;
        }

        if (!hotspotsRoot.Visible || finished)
            return;

        // H1/H6：对白中仍弱闪待点热点
        bool talking = dm.IsBusy;
        ulong gap = talking ? 4500u : IdleHintDelayMsec;
        if (Time.GetTicksMsec() - lastActivityMsec < gap)
            return;
        lastActivityMsec = Time.GetTicksMsec();

        float delay = 0f;
        foreach (var spot in PendingSpots())
        {
            HotspotGlow.Pulse(spot, delay);
            delay += 0.4f;
        }
    }

    private List<Control> PendingSpots()
    {
        var list = new List<Control>();
        switch (phase)
        {
            case Phase.Eve:
                if (whyIndex < 0) break; // why 选项正摆在屏幕上
                if (packed < 2)
                {
                    Add(list, chargerGlow);
                    Add(list, raincoatGlow);
                }
                else
                    Add(list, bedGlow);
                break;

            case Phase.Shop:
                if (!shopMsgDone) Add(list, shopPhoneGlow);
                else Add(list, shopExitGlow);
                break;
        }
        return list;
    }

    private static void Add(List<Control> list, Control glow)
    {
        if (glow != null && GodotObject.IsInstanceValid(glow) && glow.IsVisibleInTree())
            list.Add(glow);
    }

    // ==================== 提示语 ====================

    private void OnIntroFinished()
    {
        hotspotsRoot.Visible = true;
        flavorDorm.Visible = true;
        lastActivityMsec = Time.GetTicksMsec();

        // 她到家的消息解锁（共通段），小红点亮起来
        UnlockGate("eve");
        LiveEvents.GiveUnread(cfg.JieContact, 2);

        // 为什么去 / 怎么回——第十一章的第一个选择，直接摊开
        DialogueManager.Instance.ShowChoice(ChapterId, "why", OnWhyChosen);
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
            case Phase.Eve:
                if (whyIndex < 0)
                    ShowHint("hint.ch12_pack");
                else if (packed < 2)
                    ShowHint("hint.ch12_pack");
                else
                    ShowHint("hint.ch12_pack_done");
                return;

            case Phase.Shop:
                ShowHint(shopMsgDone ? "hint.ch12_shop_done" : "hint.ch12_shop");
                return;

            case Phase.Road1:
            case Phase.Road2:
            case Phase.Road3:
                hintLabel.Visible = false; // 路上不提示——路牌就是提示
                return;
        }

        hintLabel.Visible = false;
    }

    private void ShowHint(string key)
    {
        hintLabel.Visible = true;
        hintLabel.Text = DataStore.Text(key);
    }

    // ==================== 手机 ====================

    private void OpenPhone(string chatId, System.Action onClose)
    {
        var overlay = GD.Load<PackedScene>("res://scenes/ui/chat/chat_overlay.tscn")
            .Instantiate<ChatOverlay>();
        AddChild(overlay);
        overlay.Closed += () =>
        {
            lastActivityMsec = Time.GetTicksMsec();
            onClose?.Invoke();
        };
        overlay.Open(chatId);
    }

    // ==================== 第 1 幕：周六夜，决定 ====================

    /// <summary>宿舍的手机是"随便翻"的：她到家的消息已经解锁，翻完放回来就行</summary>
    private void OnPhonePressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || dm.IsUiSuppressed || finished)
            return;

        Sparkle(phoneBtn);
        OpenPhone("", null);
    }

    private void OnWhyChosen(int index)
    {
        whyIndex = index;
        DialogueManager.Instance.PlaySequence(ChapterId, $"why_{index}", () =>
        {
            DialogueManager.Instance.PlaySequence(ChapterId, "pack_intro", () =>
            {
                chargerBtn.Visible = true;
                raincoatBtn.Visible = true;
                UpdateHint();
            });
        });
    }

    private void OnChargerPressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || dm.IsUiSuppressed || finished || chargerBtn.Visible == false)
            return;

        Sparkle(chargerBtn);
        if (chargerBtn.HasMeta("packed"))
            return;
        chargerBtn.SetMeta("packed", 1);
        packed++;
        hintLabel.Visible = false;
        dm.PlaySequence(ChapterId, "pack_charger", PackedStep);
    }

    private void OnRaincoatPressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || dm.IsUiSuppressed || finished || raincoatBtn.Visible == false)
            return;

        Sparkle(raincoatBtn);
        if (raincoatBtn.HasMeta("packed"))
            return;
        raincoatBtn.SetMeta("packed", 1);
        packed++;
        hintLabel.Visible = false;
        dm.PlaySequence(ChapterId, "pack_raincoat", PackedStep);
    }

    private void PackedStep()
    {
        if (packed >= 2)
        {
            bedBtn.Visible = true;
            UpdateHint();
        }
        else
        {
            lastActivityMsec = Time.GetTicksMsec();
        }
    }

    private void OnBedPressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || dm.IsUiSuppressed || finished)
            return;
        if (phase != Phase.Eve || whyIndex < 0 || packed < 2)
            return;

        bedBtn.Visible = false;
        chargerBtn.Visible = false;
        raincoatBtn.Visible = false;

        // decide 心声挂在 decide 序列里（heartChoice）
        dm.PlaySequence(ChapterId, "decide", () =>
        {
            ChapterObjectives.Complete(12, "pack");
            dm.PlaySequence(ChapterId, "sleep", StartRoad1);
        });
    }

    // ==================== 第 2 幕：清晨，国道 ====================

    private void StartRoad1()
    {
        phase = Phase.Road1;
        hotspotsRoot.Visible = false;
        flavorDorm.Visible = false;
        hintLabel.Visible = false;
        ChapterObjectives.SetBeat(12, "骑行：看路、看油表、看她的消息");

        // 骑行层上场：清晨天光 + 出发（0.8s 音画过渡；公路 BGM 接班，宿舍那首交出去）
        bgDorm.Modulate = new Color(1, 1, 1, 0);
        ride.Visible = true;
        ride.FadeIn();
        ride.SetTint("morning");
        ride.EnableRideGameplay();
        ride.SetDuskDrain(false);
        ride.SetBattery(100f, "满油出发");
        ride.Start();
        ride.SetObjective("本关目标 · 清晨省道：躲开水洼，油量会自己往下走");
        ride.AddSign("S211 往南", 1.2f);
        ride.AddFlavor("服务区的橘猫睡得四仰八叉", 5.5f);
        ride.AddFlavor("前车货车贴着：离我远点，拉着一车玻璃心", 11f);
        AudioManager.Instance?.PlayBgm(AudioManager.BgmRoad, -13f, 2.5f);

        StoryClock.UseSegment("road_morning");

        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, "road1_arrive", () =>
        {
            // 清晨段的聊天解锁（她的叮嘱 / 起哄 / 日常——按线）
            UnlockLineGate("road1");
            LiveEvents.GiveUnread(cfg.JieContact, 2);
            ride.ShowBanner(cfg.JieContact, "风大。骑慢点。"); // F19：骑行途中微信实时横幅

            dm.PlaySequence(ChapterId, "road1_ride", () =>
            {
                ride.PauseForChoice();
                ride.SetObjective("节点 · 加油抉择：稳，加满再走，或赌一把油量");
                ride.AddSign("关卡节点 · 加油抉择", 0.15f);
                ride.AddSign("临江 68 km", 1.4f, 1.1f);
                ride.AddFlavor("油表见底之前，先选稳一点还是赌一把", 0.4f);
                SoftFeedbackFx.PlayThought(this, "加油站就在前面。稳一点，还是赌一把？");
                dm.ShowMetaToast(
                    "公路 · 加油节点",
                    "稳，加满再走 / 赌一把油量——会连锁到雨后第三次加油。");
                dm.ShowChoice(ChapterId, "charge1", OnCharge1Chosen);
            });
        });
    }

    private void OnCharge1Chosen(int index)
    {
        chargeIndex = index;
        var dm = DialogueManager.Instance;

        dm.PlaySequence(ChapterId, $"charge1_{index}", () =>
        {
            ride.Resume();
            // 稳：充满。赌：带着上路时剩下的电继续骑，不再脚本跳到固定百分比。
            if (index == 0)
                ride.SetBattery(100f);
            else
                ride.SetBattery(Mathf.Max(8f, ride.BatteryPercent), ride.BatteryPercent < 20f ? "油量低" : "");

            dm.PlaySequence(ChapterId, "road1_end", StartShop);
        });
    }

    // ==================== 第 3 幕：中午，充电小店 ====================

    private void StartShop()
    {
        phase = Phase.Shop;
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;

        // 停车进店：滚行层 0.5s 淡出让位，小店背景淡入
        ride.Stop();
        ride.HideBattery();
        ride.FadeOut(0.5f);
        GetTree().CreateTimer(0.55).Timeout += () =>
        {
            if (GodotObject.IsInstanceValid(this))
                ride.Visible = false;
        };
        CrossfadeTo(bgShop, 1.0f);

        StoryClock.UseSegment("road_noon");

        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"shop_arrive_{chargeIndex}", () =>
        {
            hotspotsRoot.Visible = true;
            flavorShop.Visible = true;
            shopPhoneBtn.Visible = true;
            lastActivityMsec = Time.GetTicksMsec();

            // 中午段的聊天解锁
            UnlockLineGate("shop");
            LiveEvents.GiveUnread(cfg.JieContact, 3);

            UpdateHint();
        });
    }

    private void OnShopPhonePressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || dm.IsUiSuppressed || finished || phase != Phase.Shop || shopMsgDone)
            return;

        Sparkle(shopPhoneBtn);
        shopMsgDone = true;
        hintLabel.Visible = false;
        OpenPhone(cfg.JieChat, OnShopChatClosed);
    }

    private void OnShopChatClosed()
    {
        if (!GodotObject.IsInstanceValid(this) || !shopMsgDone)
            return;

        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy)
            return;

        // 她的消息按 why 线在聊天里看过了；这里补他的反应 + 心声
        dm.PlaySequence(ChapterId, $"shop_msg_{whyIndex}", () =>
        {
            dm.PlaySequence(ChapterId, "noodle", () =>
            {
                dm.PlaySequence(ChapterId, "shop_end", () =>
                {
                    shopExitBtn.Visible = true;
                    UpdateHint();
                });
            });
        });
    }

    private void OnShopExitPressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || dm.IsUiSuppressed || finished)
            return;
        if (phase != Phase.Shop || !shopMsgDone)
            return;

        Sparkle(shopExitBtn);
        StartRoad2();
    }

    // ==================== 第 4 幕：下午，雨 ====================

    private void StartRoad2()
    {
        phase = Phase.Road2;
        hotspotsRoot.Visible = false;
        flavorShop.Visible = false;
        hintLabel.Visible = false;

        // 回到公路：雨来（0.8s 音画过渡 + F19 雨天横幅与彩蛋）
        bgShop.Modulate = new Color(1, 1, 1, 0);
        ride.Visible = true;
        ride.FadeIn();
        ride.SetTint("rain");
        ride.SetRain(true);
        ride.EnableRideGameplay();
        ride.SetDuskDrain(false);
        // 小店充过一截：稳的人更满，赌的人仍紧，随后雨里继续耗
        ride.SetBattery(chargeIndex == 0
            ? Mathf.Max(ride.BatteryPercent, 86f)
            : Mathf.Clamp(Mathf.Max(ride.BatteryPercent, 48f), 36f, 68f));
        ride.Start();
        ride.SetObjective("本关目标 · 雨段：路更沉，躲开水洼，油量继续往下走");
        ride.AddSign("临江 35 km", 1.1f, 1.1f);
        ride.AddFlavor("FM 96.7：今晚到明晚，沿江地区有雾", 4f);
        ride.AddFlavor("路边小卖部的狗对你摇了摇尾巴", 9f);

        StoryClock.UseSegment("road_rain");

        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, "rain_arrive", () =>
        {
            UnlockLineGate("rain");
            LiveEvents.GiveUnread(cfg.JieContact, 2);
            ride.ShowBanner(cfg.JieContact, "雨那么大，你敢骑？？？"); // F19：雨天实时横幅

            ride.PauseForChoice();
            ride.SetObjective("节点 · 雨：继续骑 / 桥洞等 / 先问她");
            SoftFeedbackFx.PlayThought(this, "雨砸在头盔上。继续骑，还是先躲一躲？");
            dm.ShowMetaToast("公路 · 雨", "继续骑 / 桥洞等 / 先问她——这一拍也算数。");
            dm.ShowChoice(ChapterId, "rain", OnRainChosen);
        });
    }

    private void OnRainChosen(int index)
    {
        rainIndex = index;
        var dm = DialogueManager.Instance;

        dm.PlaySequence(ChapterId, $"rain_{index}", () =>
        {
            // 雨停：第三次充电（按 charge1 分流：A 桩空即充 / B 排队只到 80%）
            ride.Resume();
            ride.SetRain(false);
            ride.SetTint("dusk");

            dm.PlaySequence(ChapterId, "rain_end", () =>
            {
                ride.PauseForChoice();
                dm.PlaySequence(ChapterId, $"charge3_{chargeIndex}", () =>
                {
                    ride.Resume();
                    ride.SetBattery(chargeIndex == 0 ? 100f : 80f);

                    // burn 心声：雨停了，天边烧起来
                    dm.PlaySequence(ChapterId, "burn", StartRoad3);
                });
            });
        });
    }

    // ==================== 第 5 幕：黄昏，临江 ====================

    private void StartRoad3()
    {
        phase = Phase.Road3;
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;

        ride.SetTint("dusk");
        ride.EnableRideGameplay();
        ride.SetDuskDrain(chargeIndex == 1);
        StoryClock.UseSegment("road_dusk");

        var dm = DialogueManager.Instance;

        // 黄昏段的聊天解锁 + 到达路牌 + F19 黄昏横幅与彩蛋
        UnlockLineGate("dusk");
        LiveEvents.GiveUnread(cfg.JieContact, 2);
        ride.ShowBanner(cfg.JieContact, "到哪了？雨停了。");

        ride.SetObjective(chargeIndex == 0
            ? "本关目标 · 黄昏临江：油还够，骑到街口"
            : "本关目标 · 黄昏临江：油快见底，可能要推车");
        ride.AddSign("临江 12 km", 0.8f, 1.1f);
        ride.AddFlavor("远处广场舞的音乐，风里飘过来一半", 3f);

        dm.PlaySequence(ChapterId, "dusk_arrive", () =>
        {
            // 赌一把：黄昏电量见底就推车。若读档或节奏还没耗尽，也把最后一段交给推车，保证情绪落点。
            if (chargeIndex == 1)
                ride.BeginPushFinale();

            dm.PlaySequence(ChapterId, $"empty_{chargeIndex}", () =>
            {
                // 到达段（按 why 线分流：A 她在路口等 / B「糖水铺怎么查到我们市」/ C 纯炸弹）
                UnlockLineGate("arrive");
                LiveEvents.GiveUnread(cfg.JieContact, 4);

                ride.Stop(2.0f);
                ride.HideBattery();

                dm.PlaySequence(ChapterId, "arrive_intro", () =>
                {
                    dm.PlaySequence(ChapterId, $"arrive_{whyIndex}", () =>
                    {
                        ride.ShowBagCloseup();
                        dm.PlaySequence(ChapterId, "dusk_end", PlayOutro);
                    });
                });
            });
        });
    }

    private void PlayOutro()
    {
        if (finished)
            return;
        finished = true;
        hotspotsRoot.Visible = false;
        hintLabel.Visible = false;
        ChapterObjectives.Complete(12, "ride");
        ChapterObjectives.ClearBeatOverride();

        DialogueManager.Instance.PlaySequence(ChapterId, "outro", () =>
        {
            // r20：第十一章尾声改接第十二章《十里长亭》（demo_end 改由第十二章尾声进入）
            GoToNextChapter("res://scenes/chapters/ch13/ch13.tscn", 13);
        });
    }

    // ==================== 小工具 ====================

    private void Sparkle(Button btn)
    {
        lastActivityMsec = Time.GetTicksMsec();
        HotspotGlow.Sparkle(btn);
    }

    private void CrossfadeTo(TextureRect layer, float seconds)
    {
        var tw = CreateTween();
        tw.TweenProperty(layer, "modulate:a", 1.0f, seconds)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }

    public override int CapturePhase() => (int)phase;

    public override Dictionary<string, int> CaptureFlags() => new()
    {
        ["whyIndex"] = whyIndex,
        ["packed"] = packed,
        ["chargeIndex"] = chargeIndex,
        ["shopMsgDone"] = shopMsgDone ? 1 : 0,
        ["rainIndex"] = rainIndex,
        ["battery"] = ride != null ? Mathf.RoundToInt(ride.BatteryPercent) : 100,
        ["pushing"] = ride != null && ride.IsPushing ? 1 : 0,
    };

    public override bool RestoreChapterProgress(ChapterProgressSave progress)
    {
        if (progress?.flags != null)
        {
            whyIndex = progress.flags.TryGetValue("whyIndex", out int w) ? w : -1;
            packed = progress.flags.TryGetValue("packed", out int p) ? p : 0;
            chargeIndex = progress.flags.TryGetValue("chargeIndex", out int c) ? c : -1;
            shopMsgDone = Flag(progress, "shopMsgDone");
            rainIndex = progress.flags.TryGetValue("rainIndex", out int r) ? r : -1;
        }
        if (whyIndex < 0 && GameManager.Instance.HasChoice("ch12_why"))
            whyIndex = GameManager.Instance.GetChoice("ch12_why");
        if (chargeIndex < 0 && GameManager.Instance.HasChoice("ch12_charge1"))
            chargeIndex = GameManager.Instance.GetChoice("ch12_charge1");
        phase = (Phase)progress.phase;
        if (phase == Phase.Eve && whyIndex < 0)
            return false;

        switch (phase)
        {
            case Phase.Road1:
                RestoreRoad("morning", false, RestoreBattery(progress, chargeIndex < 0 ? 100f : (chargeIndex == 0 ? 100f : 18f)));
                if (string.IsNullOrEmpty(progress.sequenceId) && string.IsNullOrEmpty(progress.choiceGroupId))
                    DialogueManager.Instance.ShowChoice(ChapterId, "charge1", OnCharge1Chosen);
                break;
            case Phase.Shop:
                ride.Visible = false;
                ride.SetBattery(RestoreBattery(progress, ride.BatteryPercent));
                bgDorm.Modulate = new Color(1, 1, 1, 0);
                bgShop.Modulate = new Color(1, 1, 1, 1);
                StoryClock.UseSegment("road_noon");
                hotspotsRoot.Visible = true;
                flavorShop.Visible = true;
                shopPhoneBtn.Visible = true;
                if (shopMsgDone) shopExitBtn.Visible = true;
                UpdateHint();
                break;
            case Phase.Road2:
                RestoreRoad("rain", true, RestoreBattery(progress, chargeIndex == 0 ? 88f : 62f));
                StoryClock.UseSegment("road_rain");
                if (string.IsNullOrEmpty(progress.sequenceId) && rainIndex < 0)
                    DialogueManager.Instance.ShowChoice(ChapterId, "rain", OnRainChosen);
                break;
            case Phase.Road3:
                RestoreRoad("dusk", false, RestoreBattery(progress, chargeIndex == 0 ? 100f : 80f));
                ride.SetDuskDrain(chargeIndex == 1);
                if (chargeIndex == 1 && (Flag(progress, "pushing") || ride.BatteryPercent <= 0.5f))
                    ride.BeginPushFinale();
                break;
            default:
                hotspotsRoot.Visible = true;
                flavorDorm.Visible = true;
                phoneBtn.Visible = true;
                if (whyIndex >= 0)
                {
                    chargerBtn.Visible = packed < 2;
                    raincoatBtn.Visible = packed < 2;
                    if (packed >= 1) { chargerBtn.Visible = false; raincoatBtn.Visible = packed < 2; }
                    if (packed >= 2) bedBtn.Visible = true;
                }
                else
                    DialogueManager.Instance.ShowChoice(ChapterId, "why", OnWhyChosen);
                UpdateHint();
                break;
        }
        return true;
    }

    private void RestoreRoad(string tint, bool rain, float battery)
    {
        hotspotsRoot.Visible = false;
        flavorDorm.Visible = false;
        flavorShop.Visible = false;
        bgDorm.Modulate = new Color(1, 1, 1, 0);
        bgShop.Modulate = new Color(1, 1, 1, 0);
        ride.Visible = true;
        ride.FadeIn();
        ride.SetTint(tint);
        ride.SetRain(rain);
        ride.EnableRideGameplay();
        ride.SetBattery(battery);
        ride.Start();
    }

    private static float RestoreBattery(ChapterProgressSave progress, float fallback)
    {
        if (progress?.flags != null && progress.flags.TryGetValue("battery", out int b))
            return Mathf.Clamp(b, 0, 100);
        return fallback;
    }

    private static bool Flag(ChapterProgressSave progress, string key) =>
        progress.flags != null && progress.flags.TryGetValue(key, out int v) && v != 0;
}

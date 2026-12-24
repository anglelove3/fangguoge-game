using Godot;
using System.Collections.Generic;

/// <summary>
/// 公路滚行层（第二十二轮 F18 重做）：从"看演出"升级成"轻轻开车"。
///
/// 【重做前的问题（试玩反馈 #14）】
///   背景左右晃 = 在荡秋千不在骑车；掠过物是浮在半空的 UI 面板；进出场硬切。
///
/// 【重做后】
///   1. 伪 3D 公路：下半屏程序绘制的路面（灭点透视 + 中央虚线滚动 + 路边电线杆
///      从远处涌出），上半屏保留水彩底图当天空远景——速度感从这里来。
///   2. 骑手剪影：人和电动车在画面下方，←→ / A D 轻轻左右挪（无惩罚、无碰撞，
///      纯参与感——这条路没有对错，只有风）。
///   3. F19 骑行途中微信横幅：ShowBanner() 从顶部滑入，红点未读照常；到节点停车可读。
///   4. F19 聊天外彩蛋：AddFlavor() 暖黄小卡掠过（服务区橘猫 / 货车标语 / 电台 FM）。
///   5. 入出场 0.8 秒音画过渡：FadeIn() / FadeOut()。
///
/// 【与章节脚本的关系】Ch12 是导演，RideTrack 是舞台。
/// 旧 API（Start/Stop/SetTint/SetRain/SetBattery/AddSign/AddMarker/PauseForChoice/Resume）
/// 全部保留，章节脚本零破坏。
///
/// 【Module 3】EnableRideGameplay() 之后：电量随骑行连续下降；水洼/路障可躲，
/// 撞上只轻罚 -2% 并晃一下；雨天更慢、转向更沉。赌一把若黄昏电量耗尽，
/// 无缝切到推车前行，不弹失败重来。
/// </summary>
public partial class RideTrack : Control
{
    // ==================== 节点 ====================

    private TextureRect bg;            // 公路底图（上半屏远景）
    private Control passingRoot;       // 掠过物容器
    private ColorRect darken;          // 压暗层
    private ColorRect tintLayer;       // 天光染色层
    private GpuParticles2D rain;       // 雨幕
    private bool raining;              // D3：雨天减速用
    private AudioStreamPlayer engine;  // 电机声循环
    private RoadLayer road;            // 伪 3D 公路 + 骑手（第二十二轮重做）
    private Panel banner;              // F19 微信横幅
    private Label bannerName;
    private Label bannerText;
    private Tween bannerTween;

    // 电量 HUD
    private Control batteryHud;
    private Panel batteryFrame;
    private ColorRect batteryFill;
    private Label batteryLabel;
    private Label batteryHint;
    private Label objectiveLabel; // E1：本关目标条
    private Tween batteryLowTw;
    private float batteryPercent = 100f;

    // Module 3：真实骑行
    private bool rideGameplay;
    private bool pushing;
    private bool duskDrain;
    private bool practiceDrain;
    private bool roadMoving;
    private float wobbleT;
    private float splashT;
    private float hitLock;
    private float drainCarry;
    public float SteerClick;

    // ==================== 状态 ====================

    private bool running;
    private bool cornerHudHeld;
    private double spawnTimer;
    private double signCountdown = 6;
    private readonly System.Random rng = new();

    // ==================== 天光配方 ====================

    private static readonly Dictionary<string, (Color tint, Color dark)> Tints =
        new()
        {
            { "morning", (new Color(0.55f, 0.65f, 0.85f, 0.16f), new Color(0.10f, 0.12f, 0.22f, 0.10f)) },
            { "noon",    (new Color(1.00f, 0.95f, 0.82f, 0.08f), new Color(0.10f, 0.10f, 0.15f, 0.04f)) },
            { "rain",    (new Color(0.35f, 0.45f, 0.60f, 0.22f), new Color(0.05f, 0.08f, 0.16f, 0.28f)) },
            { "dusk",    (new Color(0.95f, 0.52f, 0.25f, 0.18f), new Color(0.16f, 0.08f, 0.18f, 0.16f)) },
            { "night",   (new Color(0.30f, 0.38f, 0.60f, 0.26f), new Color(0.03f, 0.04f, 0.12f, 0.38f)) },
        };

    // ==================== 构建 ====================

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        bg = new TextureRect
        {
            Name = "RoadBg",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        // 第三轮 F5：照片带 → 程序路面的渐变融合（旧版上下两套画风硬切，衔接突兀）
        var grad = new Gradient();
        grad.SetColor(0, new Color(0.22f, 0.22f, 0.24f, 0f));
        grad.SetColor(1, new Color(0.22f, 0.22f, 0.24f, 0.88f));
        var gradTex = new GradientTexture2D
        {
            Gradient = grad,
            Width = 8,
            Height = 160,
            FillFrom = new Vector2(0, 0),
            FillTo = new Vector2(0, 1),
        };
        var blendBand = new TextureRect
        {
            Texture = gradTex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        blendBand.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        blendBand.AnchorTop = 0.30f;
        blendBand.AnchorBottom = 0.60f;
        blendBand.OffsetLeft = 0; blendBand.OffsetRight = 0;
        blendBand.OffsetTop = 0; blendBand.OffsetBottom = 0;
        AddChild(blendBand);

        tintLayer = new ColorRect { MouseFilter = MouseFilterEnum.Ignore, Color = Colors.Transparent };
        darken = new ColorRect { MouseFilter = MouseFilterEnum.Ignore, Color = Colors.Transparent };
        foreach (var layer in new Control[] { tintLayer, darken })
        {
            layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(layer);
        }

        passingRoot = new Control { MouseFilter = MouseFilterEnum.Ignore };
        passingRoot.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(passingRoot);

        rain = BuildRain();
        AddChild(rain);

        BuildBatteryHud();
        BuildBanner();

        engine = new AudioStreamPlayer { VolumeDb = -60f };
        AddChild(engine);
    }

    /// <summary>公道路图层最后挂（盖住下半屏），需要 bg 就绪后再加；由章节场景树保证顺序</summary>
    public override void _EnterTree()
    {
        // RoadLayer 在 _Ready 里加不合适（要盖在 tint 之上、banner 之下）——延迟到首帧前
        CallDeferred(nameof(EnsureRoadLayer));
    }

    private void EnsureRoadLayer()
    {
        if (road != null)
            return;
        road = new RoadLayer { G = this, MouseFilter = MouseFilterEnum.Ignore, ZIndex = 4 };
        road.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(road);
        if (batteryHud != null)
            MoveChild(batteryHud, GetChildCount() - 1);
        if (objectiveLabel != null)
            MoveChild(objectiveLabel, GetChildCount() - 1);
        if (banner != null)
            MoveChild(banner, GetChildCount() - 1);
    }

    public void SetBackground(Texture2D tex) => bg.Texture = tex;

    public void SetEngineStream(AudioStream stream)
    {
        if (stream is AudioStreamWav wav)
        {
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            wav.LoopBegin = 0;
            wav.LoopEnd = wav.Data.Length / (wav.Stereo ? 4 : 2);
        }
        engine.Stream = stream;
    }

    // ==================== 入出场过渡（F18 保底项） ====================

    /// <summary>0.8 秒音画淡入（配合 Visible = true 使用）</summary>
    public void FadeIn(float seconds = 0.8f)
    {
        Modulate = new Color(1, 1, 1, 0);
        var tw = CreateTween();
        tw.TweenProperty(this, "modulate:a", 1f, seconds).SetEase(Tween.EaseType.Out);
    }

    /// <summary>0.8 秒音画淡出（invisible 由章节脚本随后设置）</summary>
    public void FadeOut(float seconds = 0.8f)
    {
        var tw = CreateTween();
        tw.TweenProperty(this, "modulate:a", 0f, seconds).SetEase(Tween.EaseType.In);
    }

    // ==================== 行进控制 ====================

    public void Start(float engineDb = -14f)
    {
        // 电机起来时略压章节曲，风声更抢前台
        AudioManager.Instance?.SetBgmDuck(-5f);
        running = true;
        roadMoving = true;
        HoldCornerHud(true);
        road?.SetMoving(true);
        if (engine.Stream != null)
        {
            if (!engine.Playing)
                engine.Play();
            var tw = CreateTween();
            tw.TweenProperty(engine, "volume_db", engineDb, 2.0f);
        }
    }

    public void PauseForChoice()
    {
        roadMoving = false;
        road?.SetMoving(false);
        AudioManager.Instance?.SetBgmDuck(-2f);
        if (engine.Playing)
        {
            var tw = CreateTween();
            tw.TweenProperty(engine, "volume_db", -34f, 0.8f);
        }
    }

    public void Resume(float engineDb = -14f)
    {
        running = true;
        roadMoving = true;
        road?.SetMoving(true);
        AudioManager.Instance?.SetBgmDuck(-5f);
        if (engine.Stream != null)
        {
            if (!engine.Playing)
                engine.Play();
            var tw = CreateTween();
            tw.TweenProperty(engine, "volume_db", engineDb, 1.2f);
        }
    }

    public void Stop(float fade = 1.4f)
    {
        running = false;
        roadMoving = false;
        HoldCornerHud(false);
        ClearObjective();
        road?.SetMoving(false);
        AudioManager.Instance?.SetBgmDuck(0f);
        if (engine.Playing)
        {
            var tw = CreateTween();
            tw.TweenProperty(engine, "volume_db", -60f, fade);
            tw.TweenCallback(Callable.From(() => engine.Stop())).SetDelay(fade + 0.1f);
        }
    }

    public override void _ExitTree()
    {
        HoldCornerHud(false);
        AudioManager.Instance?.SetBgmDuck(0f);
    }

    /// <summary>骑行中藏角落背包/返回；对白仍可走（不 SetUiSuppressed）。</summary>
    private void HoldCornerHud(bool hold)
    {
        if (hold == cornerHudHeld)
            return;
        cornerHudHeld = hold;
        DialogueManager.Instance?.SetCornerHudHidden(hold);
    }

    // ==================== 天光 / 雨 / 电量 ====================

    public void SetTint(string key)
    {
        if (!Tints.TryGetValue(key, out var recipe))
            return;
        var tw = CreateTween().SetParallel(true);
        tw.TweenProperty(tintLayer, "color", recipe.tint, 1.6f);
        tw.TweenProperty(darken, "color", recipe.dark, 1.6f);
    }

    public void SetRain(bool on, float fade = 1.2f)
    {
        raining = on;
        rain.Emitting = on;
        var tw = CreateTween();
        tw.TweenProperty(rain, "amount_ratio", on ? 1.0f : 0.0f, fade);
        if (on)
            AddFlavor(rideGameplay
                ? "雨砸下来了 · 路更沉，水洼也更多，躲开比硬闯省电"
                : "雨里路更滑 · 骑慢一点也没关系", 0.35f);
    }

    public bool IsRaining => raining;
    public bool RideGameplayOn => rideGameplay;
    public bool IsPushing => pushing;
    public bool DuskDrain => duskDrain;
    public bool RoadMoving => roadMoving;
    public float BatteryPercent => batteryPercent;
    public float Wobble => wobbleT;
    public float Splash => splashT;

    /// <summary>打开真实骑行：连续耗电、躲障、雨阻、黄昏可推车。时光机练习程同样走这套。</summary>
    public void EnableRideGameplay()
    {
        rideGameplay = true;
        SetObjective(string.IsNullOrEmpty(objectiveLabel?.Text)
            ? "骑行 · ← → 或点左右半屏躲开水洼，电量会自己往下走"
            : objectiveLabel.Text);
    }

    public void SetDuskDrain(bool on) => duskDrain = on;
    public void SetPracticeDrain(bool on) => practiceDrain = on;

    /// <summary>电量耗尽后的推车段。可重复调用，不会叠第二次。</summary>
    public void BeginPushFinale()
    {
        if (pushing)
            return;
        pushing = true;
        SetBattery(0f, "电量耗尽 · 推车前行");
        SetObjective("推车前行 · 最后一段路，一步一步走进去");
        AddFlavor("仪表盘黑了。你下车，把车把握紧。", 0.08f);
        if (engine.Playing)
        {
            var tw = CreateTween();
            tw.TweenProperty(engine, "volume_db", -42f, 0.8f);
        }
    }

    /// <summary>撞上水洼或路障：轻罚电量、车身一晃。不失败、不重来。</summary>
    public void NotifyObstacleHit(int kind)
    {
        if (!rideGameplay || pushing || hitLock > 0f)
            return;
        hitLock = 0.9f;
        wobbleT = 0.58f;
        splashT = kind == 0 ? 0.72f : 0.38f;
        float next = Mathf.Max(0f, batteryPercent - 2f);
        ApplyBattery(next, "");
        string sfx = kind == 0 ? "res://assets/audio/sfx/sfx_rain.wav" : AudioManager.SfxMetalTap;
        AudioManager.Instance?.PlaySfx(sfx, -11f, 0.06f);
        AddFlavor(kind == 0 ? "水洼溅起来，车把晃了一下 · 电量 −2%" : "路上的东西磕了一下，稳住 · 电量 −2%", 0.04f);
        if (next <= 0.05f)
        {
            if (duskDrain)
                BeginPushFinale();
            else
                ApplyBattery(1f, "电量告急");
        }
    }

    /// <summary>连续耗电刷新 HUD，不弹那一下，免得每秒都在跳。</summary>
    private void ApplyBattery(float percent, string text)
    {
        batteryHud.Visible = true;
        percent = Mathf.Clamp(percent, 0f, 100f);
        batteryPercent = percent;
        batteryFill.AnchorRight = percent / 100f;
        var c = percent > 30f
            ? new Color(0.72f, 0.58f, 0.36f)
            : percent > 12f
                ? new Color(0.86f, 0.62f, 0.34f)
                : new Color(0.78f, 0.38f, 0.28f);
        batteryFill.Color = c;
        if (pushing)
            batteryLabel.Text = "推车前行";
        else
            batteryLabel.Text = string.IsNullOrEmpty(text) ? $"电量 {percent:0}%" : text;
        if (batteryHint != null)
        {
            batteryHint.Visible = pushing || percent <= 35f;
            batteryHint.Text = pushing
                ? "没电了 · 推着走也没关系"
                : percent <= 12f
                    ? "快没电了 · 下一桩别赌了"
                    : percent <= 20f
                        ? "电量告急 · 先找桩再赶路"
                        : "电量偏低 · 留意路边充电桩";
            batteryHint.AddThemeColorOverride("font_color",
                pushing || percent <= 12f ? new Color(0.78f, 0.26f, 0.16f)
                : percent <= 20f ? new Color(0.72f, 0.36f, 0.16f)
                : new Color(0.62f, 0.38f, 0.20f));
        }
        RefreshBatteryLowPulse(!pushing && percent <= 30f);
    }

    public void SetBattery(float percent, string text = "")
    {
        batteryHud.Visible = true;
        percent = Mathf.Clamp(percent, 0f, 100f);
        if (percent > 0.5f)
            pushing = false;
        batteryPercent = percent;
        batteryFill.AnchorRight = percent / 100f;

        var c = percent > 30f
            ? new Color(0.72f, 0.58f, 0.36f)
            : percent > 12f
                ? new Color(0.86f, 0.62f, 0.34f)
                : new Color(0.78f, 0.38f, 0.28f);
        batteryFill.Color = c;
        batteryLabel.Text = string.IsNullOrEmpty(text) ? $"电量 {percent:0}%" : text;
        if (batteryHint != null)
        {
            batteryHint.Visible = percent <= 35f;
            batteryHint.Text = percent <= 12f
                ? "快没电了 · 下一桩别赌了"
                : percent <= 20f
                    ? "电量告急 · 先找桩再赶路"
                    : "电量偏低 · 留意路边充电桩";
            batteryHint.AddThemeColorOverride("font_color",
                percent <= 12f ? new Color(0.78f, 0.26f, 0.16f)
                : percent <= 20f ? new Color(0.72f, 0.36f, 0.16f)
                : new Color(0.62f, 0.38f, 0.20f));
        }
        // 轻反馈：电量条微弹一下（减弱动效时跳过，避免时光机连抽时狂跳）
        if (GameSettings.Instance?.ReduceMotion != true)
        {
            batteryFrame.PivotOffset = batteryFrame.Size * 0.5f;
            batteryFrame.Scale = new Vector2(1.04f, 1.04f);
            var pulse = CreateTween();
            pulse.TweenProperty(batteryFrame, "scale", Vector2.One, 0.22f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
        RefreshBatteryLowPulse(percent <= 30f);
    }

    public void HideBattery()
    {
        batteryHud.Visible = false;
        RefreshBatteryLowPulse(false);
    }

    /// <summary>E1：公路本关目标条（充电 / 雨 / 到站）。空串则隐藏。</summary>
    public void SetObjective(string text)
    {
        if (objectiveLabel == null)
            return;
        bool on = !string.IsNullOrEmpty(text);
        objectiveLabel.Visible = on;
        if (on)
            objectiveLabel.Text = text;
    }

    public void ClearObjective() => SetObjective("");

    private void RefreshBatteryLowPulse(bool on)
    {
        batteryLowTw?.Kill();
        batteryLowTw = null;
        if (batteryFrame == null)
            return;
        batteryFrame.Modulate = Colors.White;
        if (!on || GameSettings.Instance?.ReduceMotion == true)
            return;
        batteryLowTw = CreateTween().SetLoops();
        batteryLowTw.TweenProperty(batteryFrame, "modulate", new Color(1.12f, 0.88f, 0.78f, 1f), 0.55f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        batteryLowTw.TweenProperty(batteryFrame, "modulate", Colors.White, 0.55f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }

    // ==================== F19 微信横幅 ====================

    /// <summary>骑行途中微信消息横幅：顶部滑入，停车可读全文。</summary>
    public void ShowBanner(string contact, string text)
    {
        bannerName.Text = contact;
        bannerText.Text = text;
        // 对白正忙时稍晚再滑入，避免和对话框抢视线
        float delay = DialogueManager.Instance?.IsBusy == true ? 1.15f : 0.05f;
        bannerTween?.Kill();
        banner.Visible = true;
        banner.Modulate = new Color(1, 1, 1, 0);
        banner.Position = new Vector2(140, -96);
        bannerTween = CreateTween();
        bannerTween.TweenInterval(delay);
        bannerTween.TweenProperty(banner, "modulate:a", 1f, 0.25f);
        bannerTween.Parallel().TweenProperty(banner, "position:y", 24f, 0.32f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        bannerTween.TweenInterval(3.4f);
        bannerTween.TweenProperty(banner, "modulate:a", 0f, 0.35f);
        bannerTween.Parallel().TweenProperty(banner, "position:y", -96f, 0.3f);
        bannerTween.TweenCallback(Callable.From(() => banner.Visible = false));
    }

    private void BuildBanner()
    {
        banner = new Panel { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        // B2：对比更强的暖纸墨 + 微信绿描边，雨天也读得清
        var style = PaperUi.Panel(new Color(0.12f, 0.14f, 0.11f, 0.94f), 14, 2, 10);
        style.BorderColor = new Color(0.42f, 0.78f, 0.48f, 0.88f);
        style.ContentMarginLeft = style.ContentMarginRight = 0;
        style.ContentMarginTop = style.ContentMarginBottom = 0;
        banner.AddThemeStyleboxOverride("panel", style);

        banner.AnchorLeft = 0f; banner.AnchorRight = 0f;
        banner.AnchorTop = 0f; banner.AnchorBottom = 0f;
        banner.OffsetLeft = 140; banner.OffsetRight = 1180;
        banner.OffsetTop = -96; banner.OffsetBottom = 28;
        banner.ZIndex = 20;
        AddChild(banner);

        var icon = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        var iconStyle = new StyleBoxFlat { BgColor = new Color(0.22f, 0.62f, 0.34f) };
        iconStyle.SetCornerRadiusAll(12);
        icon.AddThemeStyleboxOverride("panel", iconStyle);
        icon.Position = new Vector2(18, 18);
        icon.Size = new Vector2(48, 48);
        banner.AddChild(icon);
        var iconGlyph = new Label
        {
            Text = "微",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        iconGlyph.AddThemeFontSizeOverride("font_size", 26);
        iconGlyph.AddThemeColorOverride("font_color", new Color(0.98f, 0.97f, 0.92f));
        iconGlyph.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        icon.AddChild(iconGlyph);

        bannerName = new Label { MouseFilter = MouseFilterEnum.Ignore };
        bannerName.Position = new Vector2(82, 14);
        bannerName.AddThemeFontSizeOverride("font_size", 21);
        bannerName.AddThemeColorOverride("font_color", new Color(0.78f, 0.92f, 0.76f));
        banner.AddChild(bannerName);

        bannerText = new Label
        {
            MouseFilter = MouseFilterEnum.Ignore,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        bannerText.Position = new Vector2(82, 44);
        bannerText.Size = new Vector2(1040, 40);
        bannerText.AddThemeFontSizeOverride("font_size", 28);
        bannerText.AddThemeColorOverride("font_color", new Color(0.98f, 0.96f, 0.90f));
        banner.AddChild(bannerText);
    }

    // ==================== 掠过物（路牌 / 里程碑 / F19 彩蛋卡） ====================

    public void AddSign(string text, float delay = 0f, float speed = 1.0f)
    {
        var board = new Panel();
        var style = PaperUi.Panel(new Color(0.18f, 0.36f, 0.24f, 0.94f), 8, 2, 4);
        style.BorderColor = new Color(0.90f, 0.88f, 0.80f, 0.75f);
        style.ContentMarginLeft = style.ContentMarginRight = 0;
        style.ContentMarginTop = style.ContentMarginBottom = 0;
        board.AddThemeStyleboxOverride("panel", style);
        board.MouseFilter = MouseFilterEnum.Ignore;

        var label = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", 22);
        label.AddThemeColorOverride("font_color", new Color(0.96f, 0.95f, 0.90f));
        board.AddChild(label);

        SpawnPasser(board, label, new Vector2(230, 64), new Vector2(0.5f, 0.26f), delay, speed, pulse: true);
    }

    public void AddMarker(string text, float delay = 0f, float speed = 1.0f)
    {
        var board = new Panel();
        var style = PaperUi.Panel(new Color(0.94f, 0.90f, 0.80f, 0.94f), 6, 1, 3);
        style.ContentMarginLeft = style.ContentMarginRight = 0;
        style.ContentMarginTop = style.ContentMarginBottom = 0;
        board.AddThemeStyleboxOverride("panel", style);
        board.MouseFilter = MouseFilterEnum.Ignore;

        var label = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", 16);
        label.AddThemeColorOverride("font_color", PaperUi.Ink);
        board.AddChild(label);

        SpawnPasser(board, label, new Vector2(72, 40), new Vector2(0.5f, 0.50f), delay, speed, pulse: true);
    }

    /// <summary>F19 聊天外彩蛋：暖黄小卡（服务区橘猫 / 货车标语 / FM 电台），从右往左轻轻掠过</summary>
    public void AddFlavor(string text, float delay = 0f, float speed = 1.0f)
    {
        var board = new Panel();
        var style = PaperUi.Panel(new Color(0.96f, 0.90f, 0.72f, 0.94f), 10, 1, 6);
        style.ContentMarginLeft = style.ContentMarginRight = 0;
        style.ContentMarginTop = style.ContentMarginBottom = 0;
        board.AddThemeStyleboxOverride("panel", style);
        board.MouseFilter = MouseFilterEnum.Ignore;

        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", 18);
        label.AddThemeColorOverride("font_color", new Color(0.35f, 0.28f, 0.16f));
        board.AddChild(label);

        // B3：彩蛋卡与路牌同一套入场轻弹
        SpawnPasser(board, label, new Vector2(190, 92), new Vector2(0.82f, 0.74f), delay, speed, pulse: true);
    }

    private void SpawnPasser(Panel body, Label label, Vector2 size, Vector2 anchor, float delay, float speed, bool pulse = false)
    {
        body.CustomMinimumSize = size;
        body.Size = size;
        label.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        passingRoot.AddChild(body);

        float startX = GetViewport().GetVisibleRect().Size.X + 40;
        float endX = -size.X - 60;
        float y = GetViewport().GetVisibleRect().Size.Y * anchor.Y;

        body.Position = new Vector2(startX, y);
        body.Modulate = new Color(1, 1, 1, 0);
        body.PivotOffset = size * 0.5f;

        var tw = CreateTween();
        tw.TweenInterval(delay);
        tw.TweenProperty(body, "modulate:a", 1.0f, 0.28f);
        // B3：统一入场轻弹节奏
        if (pulse && GameSettings.Instance?.ReduceMotion != true)
        {
            body.Scale = new Vector2(0.88f, 0.88f);
            tw.Parallel().TweenProperty(body, "scale", Vector2.One, 0.38f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }

        body.SetMeta("pass_t", 0.0f);
        body.SetMeta("pass_speed", speed);
        body.SetMeta("pass_x0", startX);
        body.SetMeta("pass_x1", endX);
        body.SetMeta("pass_dur", (startX - endX) / 420.0f * (1f / Mathf.Max(speed, 0.05f)));
        passers.Add(body);
    }

    private readonly List<Panel> passers = new();

    // ==================== 帧循环 ====================

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return; // 性能门控：隐藏时不推进、不重绘
        for (int i = passers.Count - 1; i >= 0; i--)
        {
            var body = passers[i];
            if (!GodotObject.IsInstanceValid(body) || !body.HasMeta("pass_t"))
            {
                passers.RemoveAt(i);
                continue;
            }

            float t = (float)body.GetMeta("pass_t") + (float)delta / (float)body.GetMeta("pass_dur");
            body.SetMeta("pass_t", t);

            float x0 = (float)body.GetMeta("pass_x0");
            float x1 = (float)body.GetMeta("pass_x1");
            body.Position = new Vector2(Mathf.Lerp(x0, x1, Mathf.Clamp(t, 0f, 1f)), body.Position.Y);

            if (t >= 1f)
            {
                passers.RemoveAt(i);
                body.QueueFree();
            }
        }

        if (running)
        {
            spawnTimer += delta;
            if (spawnTimer > signCountdown)
            {
                spawnTimer = 0;
                signCountdown = rng.Next(5, 10);
                int km = 380 - rng.Next(0, 4);
                AddMarker($"G205 {km}", 0f, 1f);
            }
        }

        TickRideGameplay((float)delta);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!rideGameplay || !roadMoving)
            return;
        if (@event is InputEventMouseButton mb)
        {
            if (mb.Pressed)
            {
                float mid = GetViewport().GetVisibleRect().Size.X * 0.5f;
                SteerClick = mb.Position.X < mid ? -1f : 1f;
            }
            else
                SteerClick = 0f;
        }
    }

    private void TickRideGameplay(float dt)
    {
        if (!rideGameplay)
            return;
        hitLock = Mathf.Max(0f, hitLock - dt);
        wobbleT = Mathf.Max(0f, wobbleT - dt);
        splashT = Mathf.Max(0f, splashT - dt);
        if (!roadMoving || pushing)
            return;

        float rate = raining ? 0.94f : 0.56f;
        if (duskDrain)
            rate *= 1.42f;
        if (practiceDrain)
            rate *= 3.4f;
        drainCarry += dt * rate;
        if (drainCarry < 0.2f)
            return;
        float drop = drainCarry;
        drainCarry = 0f;
        float next = batteryPercent - drop;
        if (next <= 0.05f)
        {
            if (duskDrain)
                BeginPushFinale();
            else
                ApplyBattery(1f, "电量告急");
        }
        else
            ApplyBattery(next, "");
    }

    // ==================== 雨幕 ====================

    private GpuParticles2D BuildRain()
    {
        var img = Image.CreateEmpty(2, 16, false, Image.Format.Rgba8);
        for (int y = 0; y < 16; y++)
        {
            float a = Mathf.Sin((y + 0.5f) / 16f * Mathf.Pi) * 0.55f;
            img.SetPixel(0, y, new Color(0.85f, 0.90f, 1.0f, a));
            img.SetPixel(1, y, new Color(0.85f, 0.90f, 1.0f, a));
        }
        var tex = ImageTexture.CreateFromImage(img);

        var p = new GpuParticles2D
        {
            Name = "Rain",
            Emitting = false,
            Amount = 480,
            AmountRatio = 0f,
            Lifetime = 1.0f,
            Preprocess = 0.75f,
            Texture = tex,
            ProcessMaterial = MakeRainMaterial(new Vector2(1150, 20)),
        };
        p.Position = new Vector2(960, -30);
        return p;
    }

    private ParticleProcessMaterial MakeRainMaterial(Vector2 extents)
    {
        var m = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(extents.X, extents.Y, 1),
            Direction = new Vector3(-0.18f, 1f, 0),
            Spread = 2f,
            InitialVelocityMin = 950f,
            InitialVelocityMax = 1250f,
            Gravity = new Vector3(120, 60, 0),
            ScaleMin = 0.8f,
            ScaleMax = 1.5f,
        };
        return m;
    }

    // ==================== 电量 HUD ====================

    private void BuildBatteryHud()
    {
        batteryHud = new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false, ZIndex = 18 };
        batteryHud.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(batteryHud);

        batteryFrame = new Panel();
        var style = PaperUi.Panel(new Color(0.96f, 0.92f, 0.84f, 0.92f), 10, 1, 6);
        style.ContentMarginLeft = style.ContentMarginRight = 0;
        style.ContentMarginTop = style.ContentMarginBottom = 0;
        batteryFrame.AddThemeStyleboxOverride("panel", style);

        batteryFrame.AnchorLeft = 1f; batteryFrame.AnchorRight = 1f;
        batteryFrame.AnchorTop = 1f; batteryFrame.AnchorBottom = 1f;
        batteryFrame.OffsetLeft = -300; batteryFrame.OffsetTop = -96;
        batteryFrame.OffsetRight = -32; batteryFrame.OffsetBottom = -44;
        batteryHud.AddChild(batteryFrame);

        batteryFill = new ColorRect { Color = new Color(0.72f, 0.58f, 0.36f) };
        batteryFill.AnchorLeft = 0f; batteryFill.AnchorTop = 0f;
        batteryFill.AnchorBottom = 1f; batteryFill.AnchorRight = 0.62f;
        batteryFill.OffsetLeft = 6; batteryFill.OffsetTop = 6;
        batteryFill.OffsetBottom = -6; batteryFill.OffsetRight = -6;
        batteryFrame.AddChild(batteryFill);

        batteryLabel = new Label
        {
            Text = "电量",
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        batteryLabel.AddThemeFontSizeOverride("font_size", 18);
        batteryLabel.AddThemeColorOverride("font_color", PaperUi.Ink);
        batteryLabel.AddThemeColorOverride("font_outline_color", new Color(0.96f, 0.92f, 0.84f, 0.85f));
        batteryLabel.AddThemeConstantOverride("outline_size", 4);
        batteryLabel.AnchorLeft = 0f; batteryLabel.AnchorRight = 1f;
        batteryLabel.AnchorTop = 0f; batteryLabel.AnchorBottom = 1f;
        batteryLabel.OffsetLeft = 0; batteryLabel.OffsetRight = -10;
        batteryFrame.AddChild(batteryLabel);

        // B1：低电旁白条
        batteryHint = new Label
        {
            Text = "",
            Visible = false,
            HorizontalAlignment = HorizontalAlignment.Right,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        batteryHint.AddThemeFontSizeOverride("font_size", 15);
        batteryHint.AddThemeColorOverride("font_color", new Color(0.62f, 0.38f, 0.20f));
        batteryHint.AnchorLeft = 1f;
        batteryHint.AnchorRight = 1f;
        batteryHint.AnchorTop = 1f;
        batteryHint.AnchorBottom = 1f;
        batteryHint.OffsetLeft = -300;
        batteryHint.OffsetRight = -32;
        batteryHint.OffsetTop = -42;
        batteryHint.OffsetBottom = -18;
        batteryHud.AddChild(batteryHint);

        // E1：本关目标条挂在 RideTrack 根上，不跟电量条同显隐
        objectiveLabel = new Label
        {
            Text = "",
            Visible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        objectiveLabel.AddThemeFontSizeOverride("font_size", 18);
        objectiveLabel.AddThemeColorOverride("font_color", PaperUi.Ink);
        objectiveLabel.AddThemeColorOverride("font_outline_color", new Color(0.96f, 0.92f, 0.84f, 0.9f));
        objectiveLabel.AddThemeConstantOverride("outline_size", 4);
        objectiveLabel.AnchorLeft = 0.5f;
        objectiveLabel.AnchorRight = 0.5f;
        objectiveLabel.AnchorTop = 0f;
        objectiveLabel.AnchorBottom = 0f;
        objectiveLabel.OffsetLeft = -280;
        objectiveLabel.OffsetRight = 280;
        objectiveLabel.OffsetTop = 18;
        objectiveLabel.OffsetBottom = 52;
        objectiveLabel.ZIndex = 18;
        AddChild(objectiveLabel);
    }

    // ==================== 伪 3D 公路 + 骑手（第二十二轮重做核心） ====================
    //
    // 【画法】
    //   地平线在 42% 高。路面 = 从灭点扇开的深灰梯形；
    //   中央虚线 12 段向下滚动（scrollT 匀速推进 = 前进感）；
    //   路边电线杆 8 根，从远处一个小点涌成近处一根大杆；
    //   骑手剪影在路面下方，←→/A D 左右挪（路跟着反打一点点 = 转弯感）。
    // 【操控】无惩罚无目标：这条路没有对错，只有风。

    private partial class RoadLayer : Control
    {
        public RideTrack G;

        private float scrollT;      // 路面滚动相位（0~1 循环）
        private float tSec;         // 内部时间（骑手颠簸、草叶摇摆）
        private bool moving;
        private float steer;        // -1..1 骑手横向位置（缓动）
        private float steerInput;   // 按键输入

        // 第三轮 F5：路上的障碍物（纯视觉演出——水洼/树枝/落石/路牌，从远到近掠过）
        private class Obstacle { public float X; public float Z; public int Kind; public bool Hit; }
        private readonly System.Collections.Generic.List<Obstacle> obstacles = new();
        private float spawnAcc;
        private readonly System.Random rng = new();
        // 水彩公路：沥青再暖一层，虚线偏票根黄
        private readonly Color RoadCol = new(0.32f, 0.26f, 0.20f);
        private readonly Color RoadSide = new(0.38f, 0.40f, 0.30f);
        private readonly Color LineCol = new(0.96f, 0.88f, 0.68f, 0.82f);
        private readonly Color RiderCol = new(0.09f, 0.06f, 0.04f);
        private Texture2D asphaltTex;
        private const string AsphaltPath = "res://assets/art/ride/asphalt_watercolor.jpg";

        private void EnsureAsphalt()
        {
            if (asphaltTex != null)
                return;
            if (ResourceLoader.Exists(AsphaltPath))
                asphaltTex = GD.Load<Texture2D>(AsphaltPath);
        }

        public override void _Process(double delta)
        {
            if (!IsVisibleInTree()) return; // 性能门控：隐藏时不推进、不重绘
            float dt = (float)delta;
            tSec += dt;

            // 轻操控：←→ / A D；点左右半屏也能挪。松手缓缓回中
            steerInput = 0f;
            if (Input.IsKeyPressed(Key.Left) || Input.IsKeyPressed(Key.A))
                steerInput = -1f;
            else if (Input.IsKeyPressed(Key.Right) || Input.IsKeyPressed(Key.D))
                steerInput = 1f;
            else if (G != null && G.SteerClick != 0f)
                steerInput = G.SteerClick;
            // v1.53：转向跟手、回正干净；减弱动效仍保留可骑感。雨天转向更沉。
            float steerIn = GameSettings.Instance?.ReduceMotion == true ? 3.2f : 4.6f;
            float steerOut = GameSettings.Instance?.ReduceMotion == true ? 2.6f : 3.6f;
            if (G != null && G.IsRaining)
            {
                steerIn *= 0.62f;
                steerOut *= 0.70f;
            }
            if (G != null && G.IsPushing)
            {
                steerIn *= 0.55f;
                steerOut *= 0.55f;
            }
            steer = Mathf.MoveToward(steer, steerInput, dt * (steerInput != 0f ? steerIn : steerOut));
            steer = Mathf.Clamp(steer, -1f, 1f);
            if (G != null && G.Wobble > 0f)
                steer = Mathf.Clamp(steer + Mathf.Sin(G.Wobble * 28f) * 0.08f, -1f, 1f);

            if (moving)
            {
                float roll = GameSettings.Instance?.ReduceMotion == true ? 0.58f : 0.78f;
                // 雨天明显减速、阻力更大；推车更慢
                if (G != null && G.IsRaining)
                    roll *= G.RideGameplayOn ? 0.50f : 0.72f;
                if (G != null && G.IsPushing)
                    roll *= 0.42f;
                roll *= 1f + Mathf.Abs(steer) * 0.08f;
                scrollT = (scrollT + dt * roll) % 1f;

                // 障碍物：更密一点的路感（约 1.8~3.2 秒）；雨天水洼更多
                spawnAcc += dt;
                float gap = 1.8f + (float)rng.NextDouble() * 1.4f;
                if (G != null && G.IsRaining && G.RideGameplayOn)
                    gap *= 0.72f;
                if (spawnAcc > gap)
                {
                    spawnAcc = 0f;
                    int kind = rng.Next(4);
                    if (G != null && G.IsRaining && rng.NextDouble() < 0.55)
                        kind = 0;
                    obstacles.Add(new Obstacle
                    {
                        X = -0.55f + (float)rng.NextDouble() * 1.1f,
                        Z = 0.02f,
                        Kind = kind,   // 0 水洼 / 1 树枝 / 2 落石 / 3 路牌
                    });
                }
                float zSpeed = 0.30f;
                if (G != null && G.IsRaining && G.RideGameplayOn)
                    zSpeed *= 0.78f;
                if (G != null && G.IsPushing)
                    zSpeed *= 0.55f;
                for (int i = obstacles.Count - 1; i >= 0; i--)
                {
                    var ob = obstacles[i];
                    ob.Z += dt * zSpeed;
                    if (G != null && G.RideGameplayOn && !G.IsPushing && !ob.Hit
                        && ob.Z > 0.86f && ob.Z < 1.05f)
                    {
                        float hitW = ob.Kind == 3 ? 0.15f : 0.27f;
                        if (Mathf.Abs(ob.X - steer) < hitW)
                        {
                            ob.Hit = true;
                            G.NotifyObstacleHit(ob.Kind);
                        }
                    }
                    if (ob.Z > 1.18f)
                        obstacles.RemoveAt(i);
                }
            }

            QueueRedraw();
        }

        public void SetMoving(bool on) => moving = on;

        public override void _Draw()
        {
            float w = Size.X;
            float h = Size.Y;
            float horizon = h * 0.42f;

            float vanishX = w * 0.5f + steer * w * 0.10f;         // 灭点跟着骑手偏（转弯感加强）
            float riderX = w * 0.5f + steer * w * 0.30f;           // 骑手横向幅度加大
            float roadHalfNear = w * 0.46f;
            float roadHalfFar = w * 0.045f;

            // ---- 路肩大地（草/路肩色，接住底图和路面的过渡） ----
            DrawRect(new Rect2(0, horizon, w, h - horizon), RoadSide);

            // 【第四轮反馈4】路肩不再是纯色块：远景树影 → 田垄条带 → 草丛 → 护栏，
            // 四层由远到近叠出来，和背景那半截水彩公路接得上。
            float Hash(int i) => Mathf.Abs(Mathf.Sin(i * 12.9898f) * 43758.5453f) % 1f;
            float RoadEdgeAt(float y, int side)
            {
                float k = Mathf.Clamp((y - horizon) / Mathf.Max(1f, h - horizon), 0f, 1f);
                return Mathf.Lerp(vanishX + side * roadHalfFar, w * 0.5f + side * roadHalfNear, k);
            }

            // 远处天际：暖雾 + 树团（水彩公路插画感）
            DrawRect(new Rect2(0, horizon - h * 0.06f, w, h * 0.06f), new Color(0.52f, 0.48f, 0.40f, 0.42f));
            for (int i = 0; i < 30; i++)
            {
                float t = (i / 30f + scrollT * 0.30f) % 1f;
                float th = h * 0.020f * (0.65f + 0.7f * Hash(i));
                DrawCircle(new Vector2(t * w, horizon - th * 0.35f), th,
                    new Color(0.30f, 0.32f, 0.24f, 0.48f));
            }

            // 田垄：几条横向色带，越近越宽越实
            for (int i = 0; i < 7; i++)
            {
                float t = (i / 7f + scrollT * 0.5f) % 1f;
                float y = Mathf.Lerp(horizon + h * 0.008f, h, t * t * (3f - 2f * t));
                DrawRect(new Rect2(0, y, w, Mathf.Lerp(2f, 22f, t)),
                    new Color(0.40f, 0.38f, 0.28f, 0.08f + 0.10f * t));
            }

            // 草丛：贴着两侧路缘撒，远小近大，风一过轻轻摇
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 46; i++)
                {
                    float t = (Hash(i * 7 + (side > 0 ? 91 : 17)) + scrollT * 0.78f) % 1f;
                    float y = Mathf.Lerp(horizon + h * 0.02f, h * 1.01f, t * t * (3f - 2f * t));
                    float edge = RoadEdgeAt(y, side);
                    float off = (6f + 46f * Hash(i * 13 + (side > 0 ? 7 : 3))) * (0.25f + t * 1.3f);
                    float x = edge + side * off;
                    if (x < -20f || x > w + 20f)
                        continue;
                    float len = Mathf.Lerp(3f, 26f, t) * (0.7f + 0.6f * Hash(i + 41));
                    float sway = Mathf.Sin(tSec * 2.2f + i) * len * 0.16f;
                    var gc = new Color(0.34f, 0.38f, 0.26f, 0.30f + 0.45f * t);
                    for (int b = -1; b <= 1; b++)
                        DrawLine(new Vector2(x + b * len * 0.22f, y),
                            new Vector2(x + b * len * 0.30f + sway, y - len * (0.8f + 0.25f * b)),
                            gc, Mathf.Lerp(1f, 3.2f, t));
                }
            }

            // 右侧护栏：立柱 + 一条横梁，随路面一起涌近
            for (int i = 0; i < 9; i++)
            {
                float t = (i / 9f + scrollT * 0.95f) % 1f;
                float y = Mathf.Lerp(horizon + h * 0.03f, h * 1.04f, t * t * (3f - 2f * t));
                float x = RoadEdgeAt(y, 1) + Mathf.Lerp(6f, 52f, t);
                float ph = Mathf.Lerp(6f, 92f, t * t);
                var pc = new Color(0.62f, 0.62f, 0.58f, 0.18f + 0.42f * t);
                DrawLine(new Vector2(x, y), new Vector2(x, y - ph), pc, Mathf.Lerp(1f, 4f, t));
                // 横梁：连到下一根（远处那根的位置）
                float t2 = (t + 1f / 9f) % 1f;
                float y2 = Mathf.Lerp(horizon + h * 0.03f, h * 1.04f, t2 * t2 * (3f - 2f * t2));
                float x2 = RoadEdgeAt(y2, 1) + Mathf.Lerp(6f, 52f, t2);
                DrawLine(new Vector2(x, y - ph * 0.82f), new Vector2(x2, y2 - ph * 0.82f),
                    new Color(0.66f, 0.66f, 0.62f, 0.16f + 0.34f * t), Mathf.Lerp(1f, 3.4f, t));
            }

            // ---- 路面梯形（底色 + 水彩沥青条带贴图滚动） ----
            DrawColoredPolygon(new[]
            {
                new Vector2(vanishX - roadHalfFar, horizon),
                new Vector2(vanishX + roadHalfFar, horizon),
                new Vector2(w * 0.5f + roadHalfNear, h),
                new Vector2(w * 0.5f - roadHalfNear, h),
            }, RoadCol);
            EnsureAsphalt();
            if (asphaltTex != null)
            {
                int bands = 36;
                float texH = asphaltTex.GetHeight();
                float texW = asphaltTex.GetWidth();
                float bandSrc = Mathf.Max(4f, texH * 0.045f);
                for (int i = 0; i < bands; i++)
                {
                    float t0 = i / (float)bands;
                    float t1 = (i + 1) / (float)bands;
                    float s0 = t0 * t0 * (3f - 2f * t0);
                    float s1 = t1 * t1 * (3f - 2f * t1);
                    float y0 = Mathf.Lerp(horizon, h, s0);
                    float y1 = Mathf.Lerp(horizon, h, s1);
                    float mid = (s0 + s1) * 0.5f;
                    float half = Mathf.Lerp(roadHalfFar, roadHalfNear, mid);
                    float cx = Mathf.Lerp(vanishX, w * 0.5f, mid);
                    float srcY = ((1f - mid + scrollT) % 1f) * Mathf.Max(1f, texH - bandSrc);
                    var dest = new Rect2(cx - half, y0, half * 2f, Mathf.Max(1.2f, y1 - y0 + 0.5f));
                    var src = new Rect2(0, srcY, texW, bandSrc);
                    DrawTextureRectRegion(asphaltTex, dest, src, new Color(1f, 1f, 1f, 0.72f));
                }
            }

            // ---- 路肩暖实线（两条） ----
            for (int side = -1; side <= 1; side += 2)
            {
                float farX = vanishX + side * roadHalfFar;
                float nearX = w * 0.5f + side * roadHalfNear;
                DrawLine(new Vector2(farX, horizon), new Vector2(nearX, h),
                    new Color(0.94f, 0.88f, 0.72f, 0.58f), 3.5f);
            }

            // ---- 中央虚线（12 段滚动） ----
            for (int i = 0; i < 12; i++)
            {
                float t0 = (i / 12f + scrollT) % 1f;
                float t1 = (t0 + 0.045f) % 1f;
                if (t1 < t0) t1 += 1f;
                float y0 = Mathf.Lerp(horizon, h, t0 * t0 * (3f - 2f * t0)); // smoothstep 透视感
                float y1 = Mathf.Lerp(horizon, h, t1 * t1 * (3f - 2f * t1));
                float x0 = Mathf.Lerp(vanishX, w * 0.5f + steer * w * 0.1f, t0);
                float x1 = Mathf.Lerp(vanishX, w * 0.5f + steer * w * 0.1f, t1);
                float lw = Mathf.Lerp(1.5f, 6f, t0);
                DrawLine(new Vector2(x0, y0), new Vector2(x1, y1), LineCol, lw);
            }

            // ---- 路边电线杆（8 根，远处小点涌成大杆；左右交替） ----
            for (int i = 0; i < 8; i++)
            {
                float t = (i / 8f + scrollT * 0.92f) % 1f;
                float y = Mathf.Lerp(horizon, h, t * t * (3f - 2f * t));
                float sideSign = i % 2 == 0 ? -1f : 1f;
                float poleX = Mathf.Lerp(vanishX, w * 0.5f + sideSign * w * 0.52f, t);
                float poleH = Mathf.Lerp(7f, 240f, t * t);
                var poleCol = new Color(0.14f, 0.13f, 0.12f, 0.85f);
                DrawLine(new Vector2(poleX, y), new Vector2(poleX, y - poleH), poleCol, Mathf.Lerp(1.5f, 7f, t));
                // 横臂
                DrawLine(new Vector2(poleX - poleH * 0.12f, y - poleH + poleH * 0.06f),
                    new Vector2(poleX + poleH * 0.12f, y - poleH + poleH * 0.06f), poleCol,
                    Mathf.Lerp(1f, 4.5f, t));
            }

            // ---- 障碍物（第三轮 F5）：从地平线滑过来，逼近时变大、淡出 ----
            foreach (var ob in obstacles)
            {
                float z = ob.Z;
                if (z <= 0f || z >= 1.12f)
                    continue;
                float persp = z * z;                       // 近处加速变大
                float y = horizon + (h * 0.86f - horizon) * persp;
                float halfRoad = Mathf.Lerp(roadHalfFar, roadHalfNear, persp);
                float x = vanishX + ob.X * halfRoad;
                float sc = h / 1080f * (0.25f + persp * 1.5f);
                float alpha = Mathf.Clamp(1.4f - z * 1.3f, 0f, 1f);
                if (alpha <= 0.02f)
                    continue;

                switch (ob.Kind)
                {
                    case 0: // 积水坑：深色扁椭圆 + 一道冷反光
                        DrawSetTransform(new Vector2(x, y), 0f, new Vector2(1f, 0.35f));
                        DrawCircle(Vector2.Zero, 34f * sc, new Color(0.13f, 0.15f, 0.19f, 0.55f * alpha));
                        DrawCircle(Vector2.Zero, 22f * sc, new Color(0.35f, 0.40f, 0.48f, 0.35f * alpha));
                        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
                        break;
                    case 1: // 掉落的树枝：两段折线
                        DrawLine(new Vector2(x - 30 * sc, y), new Vector2(x + 8 * sc, y - 4 * sc),
                            new Color(0.18f, 0.14f, 0.10f, 0.8f * alpha), 4f * sc);
                        DrawLine(new Vector2(x + 8 * sc, y - 4 * sc), new Vector2(x + 36 * sc, y - 1 * sc),
                            new Color(0.20f, 0.15f, 0.11f, 0.75f * alpha), 3f * sc);
                        break;
                    case 2: // 落石：两三块小石块
                        DrawCircle(new Vector2(x, y), 11f * sc, new Color(0.32f, 0.32f, 0.33f, 0.85f * alpha));
                        DrawCircle(new Vector2(x + 16 * sc, y + 3 * sc), 7f * sc, new Color(0.28f, 0.28f, 0.30f, 0.8f * alpha));
                        DrawCircle(new Vector2(x - 14 * sc, y + 2 * sc), 5f * sc, new Color(0.30f, 0.30f, 0.31f, 0.7f * alpha));
                        break;
                    case 3: // 路边警示牌：一根杆 + 三角牌
                        DrawLine(new Vector2(x, y), new Vector2(x, y - 52 * sc),
                            new Color(0.30f, 0.28f, 0.24f, 0.9f * alpha), 3f * sc);
                        DrawColoredPolygon(new[]
                        {
                            new Vector2(x, y - 78 * sc),
                            new Vector2(x - 20 * sc, y - 48 * sc),
                            new Vector2(x + 20 * sc, y - 48 * sc),
                        }, new Color(0.85f, 0.70f, 0.30f, 0.85f * alpha));
                        break;
                }
            }

            // ---- 骑手 + 踏板摩托（第四轮反馈4：从"程序小剪影"改成有体积的侧背影） ----
            // 全部依旧是程序绘制（AI 生图这条路暂时不通），但把该有的东西补齐：
            // 接地阴影 / 车灯 / 双轮与轮毂 / 车身双色 + 边光 / 头盔与面罩 / 背包 / 被风吹起的外套下摆。
            float baseY = h * 0.90f;
            float s = h / 1080f;
            bool pushingNow = G != null && G.IsPushing;
            float bobRate = pushingNow ? 4.2f : 8.5f;
            float bob = moving ? Mathf.Sin(tSec * bobRate) * (pushingNow ? 1.2f : 2.2f) * s : 0f;
            if (G != null && G.Wobble > 0f)
                bob += Mathf.Sin(tSec * 26f) * 7f * s * G.Wobble;
            float rx = riderX;
            baseY += bob;

            if (G != null && G.Splash > 0f)
            {
                float sa = Mathf.Clamp(G.Splash / 0.72f, 0f, 1f);
                DrawSetTransform(new Vector2(rx, baseY + 6f * s), 0f, new Vector2(1.4f, 0.38f));
                DrawCircle(Vector2.Zero, 70f * s, new Color(0.55f, 0.68f, 0.82f, 0.28f * sa));
                DrawCircle(new Vector2(18f * s, 0f), 28f * s, new Color(0.72f, 0.82f, 0.92f, 0.22f * sa));
                DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            }

            var ink = RiderCol;                                   // 主体墨色
            var inkHi = new Color(0.24f, 0.26f, 0.30f);            // 受光面（灰蓝）
            var rim = new Color(0.86f, 0.82f, 0.70f, 0.55f);       // 天光边线

            // 接地阴影（两层扁椭圆，柔一点）
            DrawSetTransform(new Vector2(rx, baseY + 4f * s), 0f, new Vector2(1f, 0.26f));
            DrawCircle(Vector2.Zero, 96f * s, new Color(0.04f, 0.04f, 0.05f, 0.30f));
            DrawCircle(Vector2.Zero, 64f * s, new Color(0.04f, 0.04f, 0.05f, 0.26f));
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

            // 骑手随转向倾侧（与 v1.37 转向手感配套）
            float lean = steer * -0.22f;
            DrawSetTransform(new Vector2(rx, baseY), lean, Vector2.One);

            // 前灯光锥（只在骑行时亮）
            if (moving)
            {
                DrawColoredPolygon(new[]
                {
                    new Vector2(44f * s, -58f * s),
                    new Vector2(190f * s, -96f * s),
                    new Vector2(196f * s, -22f * s),
                }, new Color(0.98f, 0.93f, 0.72f, 0.10f));
                DrawCircle(new Vector2(45f * s, -58f * s), 7f * s, new Color(1f, 0.96f, 0.80f, 0.85f));
            }

            // 双轮：外胎 + 轮毂 + 轴心
            foreach (float wx in new[] { -34f, 36f })
            {
                DrawCircle(new Vector2(wx * s, -8f * s), 17f * s, ink);
                DrawCircle(new Vector2(wx * s, -8f * s), 10f * s, new Color(0.30f, 0.29f, 0.27f));
                DrawCircle(new Vector2(wx * s, -8f * s), 3.6f * s, new Color(0.14f, 0.13f, 0.12f));
            }

            // 车身：下摆深色 + 上半受光（挡风板 + 座垫 + 后货架）
            DrawStyleBox(new StyleBoxFlat
            {
                BgColor = ink,
                CornerRadiusTopLeft = 12, CornerRadiusTopRight = 16,
                CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7,
            }, new Rect2(-50 * s, -40 * s, 100 * s, 26 * s));
            DrawStyleBox(new StyleBoxFlat
            {
                BgColor = inkHi,
                CornerRadiusTopLeft = 10, CornerRadiusTopRight = 12,
                CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
            }, new Rect2(-46 * s, -58 * s, 52 * s, 16 * s));
            // 挡风板（车头那块，略透明）
            DrawColoredPolygon(new[]
            {
                new Vector2(30f * s, -58f * s),
                new Vector2(48f * s, -84f * s),
                new Vector2(56f * s, -58f * s),
            }, new Color(0.72f, 0.78f, 0.82f, 0.45f));
            // 后排气管 + 尾灯
            DrawLine(new Vector2(-30f * s, -14f * s), new Vector2(-62f * s, -18f * s),
                new Color(0.34f, 0.33f, 0.31f), 5f * s);
            if (moving)
                DrawCircle(new Vector2(-50f * s, -34f * s), 5f * s, new Color(0.92f, 0.30f, 0.24f, 0.85f));

            // 车把
            DrawLine(new Vector2(36f * s, -58f * s), new Vector2(48f * s, -72f * s), ink, 5 * s);

            // 骑手：腿（屈膝）→ 躯干（前倾）→ 手臂 → 背包 → 头盔
            DrawLine(new Vector2(-4f * s, -40f * s), new Vector2(14f * s, -26f * s), ink, 11 * s);
            DrawLine(new Vector2(14f * s, -26f * s), new Vector2(6f * s, -10f * s), ink, 9 * s);

            DrawColoredPolygon(new[]
            {
                new Vector2(-24f * s, -38f * s),
                new Vector2(12f * s, -40f * s),
                new Vector2(20f * s, -88f * s),
                new Vector2(-10f * s, -96f * s),
            }, inkHi);                                    // 躯干（浅一档，有体积）

            // 背包（在背上，稍稍外凸）
            DrawStyleBox(new StyleBoxFlat
            {
                BgColor = new Color(0.20f, 0.22f, 0.26f),
                CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8,
                CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
            }, new Rect2(-34 * s, -92 * s, 30 * s, 34 * s));

            // 手臂伸向把手
            DrawLine(new Vector2(6f * s, -84f * s), new Vector2(46f * s, -70f * s), ink, 8 * s);

            // 外套下摆：被风掀起的三片布
            float flap = Mathf.Sin(tSec * 7f) * 6f * s;
            DrawColoredPolygon(new[]
            {
                new Vector2(-22f * s, -74f * s),
                new Vector2(-58f * s, -66f * s + flap),
                new Vector2(-30f * s, -52f * s),
            }, new Color(0.18f, 0.19f, 0.22f, 0.95f));
            DrawColoredPolygon(new[]
            {
                new Vector2(-24f * s, -62f * s),
                new Vector2(-52f * s, -50f * s - flap * 0.6f),
                new Vector2(-26f * s, -44f * s),
            }, new Color(0.14f, 0.15f, 0.18f, 0.9f));

            // 头盔 + 面罩
            DrawCircle(new Vector2(2f * s, -104f * s), 17f * s, ink);
            DrawArc(new Vector2(2f * s, -104f * s), 17f * s, Mathf.DegToRad(-40), Mathf.DegToRad(70),
                18, new Color(0.80f, 0.84f, 0.88f, 0.35f), 3f * s);
            DrawColoredPolygon(new[]
            {
                new Vector2(12f * s, -110f * s),
                new Vector2(20f * s, -104f * s),
                new Vector2(12f * s, -96f * s),
            }, new Color(0.55f, 0.62f, 0.70f, 0.55f));

            // 顶边一道天光（和背景同一套冷调）
            DrawLine(new Vector2(-30f * s, -46f * s), new Vector2(26f * s, -46f * s), rim, 2f * s);

            DrawSetTransform(Vector2.Zero, 0, Vector2.One);

            // ---- 操作提示（第一次） ----
            if (moving && steer == 0f)
            {
                var font = GetThemeDefaultFont();
                string hint = G != null && G.IsPushing
                    ? "推着车往前走 · ← → 仍可轻轻让一让"
                    : G != null && G.RideGameplayOn
                        ? "← → 或点左右半屏躲开水洼 · 撞上只晃一下"
                        : "← → 轻轻挪动，风里没有对错";
                DrawString(font, new Vector2(w * 0.5f - 210, h * 0.965f),
                    hint, HorizontalAlignment.Left, -1, 19,
                    new Color(0.95f, 0.93f, 0.86f, 0.55f));
            }
        }
    }
}

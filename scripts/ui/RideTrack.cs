using Godot;
using System.Collections.Generic;

/// <summary>
/// 公路滚行层。Module 5 把程序色块公路换成江南水彩远景：
/// 清晨 / 雨 / 黄昏三张手绘底图交叉淡入，雾带把天际和路面收成一张画。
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
    public const string BgMorning = "res://assets/ride/ride_bg_morning.jpg";
    public const string BgRain = "res://assets/ride/ride_bg_rain.jpg";
    public const string BgDusk = "res://assets/ride/ride_bg_dusk.jpg";
    public const string PaperGrain = "res://assets/ride/paper_grain.jpg";

    private TextureRect bgMorning;
    private TextureRect bgRain;
    private TextureRect bgDusk;
    private TextureRect mistBand;
    private TextureRect paperGrain;
    private ColorRect vignette;
    private Control passingRoot;
    private ColorRect darken;
    private ColorRect tintLayer;
    private GpuParticles2D rain;
    private bool raining;
    private AudioStreamPlayer engine;
    private RoadLayer road;
    private Panel banner;
    private Label bannerName;
    private Label bannerText;
    private Tween bannerTween;

    private Control batteryHud;
    private Panel batteryFrame;
    private ColorRect batteryFill;
    private Label batteryLabel;
    private Label batteryHint;
    private Label kmLabel;
    private Label objectiveLabel;
    private Tween batteryLowTw;
    private float batteryPercent = 100f;
    private float kmLeft = 389f;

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

    private bool running;
    private bool cornerHudHeld;
    private double spawnTimer;
    private double signCountdown = 6;
    private readonly System.Random rng = new();

    private string mood = "morning";
    private float moodMorning = 1f;
    private float moodRain;
    private float moodDusk;
    private float parallaxT;

    private static readonly Dictionary<string, (Color tint, Color dark, Color mist)> Tints =
        new()
        {
            { "morning", (new Color(0.98f, 0.90f, 0.72f, 0.06f), new Color(0.18f, 0.14f, 0.10f, 0.04f), new Color(0.90f, 0.86f, 0.76f, 0.55f)) },
            { "noon",    (new Color(1.00f, 0.95f, 0.82f, 0.05f), new Color(0.12f, 0.10f, 0.08f, 0.03f), new Color(0.92f, 0.88f, 0.78f, 0.48f)) },
            { "rain",    (new Color(0.55f, 0.62f, 0.70f, 0.10f), new Color(0.08f, 0.10f, 0.14f, 0.16f), new Color(0.72f, 0.76f, 0.78f, 0.62f)) },
            { "dusk",    (new Color(0.95f, 0.62f, 0.32f, 0.10f), new Color(0.16f, 0.08f, 0.12f, 0.10f), new Color(0.78f, 0.58f, 0.42f, 0.50f)) },
            { "night",   (new Color(0.30f, 0.38f, 0.60f, 0.18f), new Color(0.03f, 0.04f, 0.12f, 0.28f), new Color(0.28f, 0.30f, 0.38f, 0.55f)) },
        };

    public string CurrentMood => mood;
    public float Steer => road?.Steer ?? 0f;
    public float KmLeft => kmLeft;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        bgMorning = MakeBackdrop("RideBgMorning", BgMorning);
        bgRain = MakeBackdrop("RideBgRain", BgRain);
        bgDusk = MakeBackdrop("RideBgDusk", BgDusk);
        bgRain.Modulate = new Color(1, 1, 1, 0);
        bgDusk.Modulate = new Color(1, 1, 1, 0);
        AddChild(bgMorning);
        AddChild(bgRain);
        AddChild(bgDusk);

        mistBand = MakeMistBand();
        AddChild(mistBand);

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

        paperGrain = new TextureRect
        {
            Name = "PaperGrain",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Tile,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1, 1, 1, 0.16f),
            ZIndex = 16,
        };
        paperGrain.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        if (ResourceLoader.Exists(PaperGrain))
            paperGrain.Texture = GD.Load<Texture2D>(PaperGrain);
        AddChild(paperGrain);

        vignette = new ColorRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Color = new Color(0.18f, 0.12f, 0.08f, 0.10f),
            ZIndex = 16,
        };
        vignette.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(vignette);

        BuildBatteryHud();
        BuildBanner();
        ApplyMoodWeights(true);

        engine = new AudioStreamPlayer { VolumeDb = -60f };
        AddChild(engine);
    }

    private TextureRect MakeBackdrop(string name, string path)
    {
        var rect = new TextureRect
        {
            Name = name,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        rect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        rect.OffsetLeft = -48;
        rect.OffsetRight = 48;
        rect.OffsetTop = -28;
        rect.OffsetBottom = 36;
        if (ResourceLoader.Exists(path))
            rect.Texture = GD.Load<Texture2D>(path);
        return rect;
    }

    private TextureRect MakeMistBand()
    {
        var grad = new Gradient();
        grad.SetColor(0, new Color(0.90f, 0.86f, 0.76f, 0f));
        grad.SetColor(1, new Color(0.90f, 0.86f, 0.76f, 0.72f));
        var tex = new GradientTexture2D
        {
            Gradient = grad,
            Width = 8,
            Height = 220,
            FillFrom = new Vector2(0, 0),
            FillTo = new Vector2(0, 1),
        };
        var band = new TextureRect
        {
            Name = "MistBand",
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        band.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        band.AnchorTop = 0.42f;
        band.AnchorBottom = 0.74f;
        band.OffsetLeft = 0;
        band.OffsetRight = 0;
        band.OffsetTop = 0;
        band.OffsetBottom = 0;
        return band;
    }

    public override void _EnterTree()
    {
        CallDeferred(nameof(EnsureRoadLayer));
    }

    private void EnsureRoadLayer()
    {
        if (road != null)
            return;
        road = new RoadLayer { G = this, MouseFilter = MouseFilterEnum.Ignore, ZIndex = 4 };
        road.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(road);
        if (paperGrain != null)
            MoveChild(paperGrain, GetChildCount() - 1);
        if (vignette != null)
            MoveChild(vignette, GetChildCount() - 1);
        if (batteryHud != null)
            MoveChild(batteryHud, GetChildCount() - 1);
        if (objectiveLabel != null)
            MoveChild(objectiveLabel, GetChildCount() - 1);
        if (banner != null)
            MoveChild(banner, GetChildCount() - 1);
    }

    /// <summary>兼容旧调用。水彩远景已由三张底图接管，旧公路照片不再铺满画面。</summary>
    public void SetBackground(Texture2D tex)
    {
        if (bgMorning != null && bgMorning.Texture == null && tex != null)
            bgMorning.Texture = tex;
    }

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

    public void FadeIn(float seconds = 0.8f)
    {
        Modulate = new Color(1, 1, 1, 0);
        var tw = CreateTween();
        tw.TweenProperty(this, "modulate:a", 1f, seconds).SetEase(Tween.EaseType.Out);
    }

    public void FadeOut(float seconds = 0.8f)
    {
        var tw = CreateTween();
        tw.TweenProperty(this, "modulate:a", 0f, seconds).SetEase(Tween.EaseType.In);
    }

    public void Start(float engineDb = -14f)
    {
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

    private void HoldCornerHud(bool hold)
    {
        if (hold == cornerHudHeld)
            return;
        cornerHudHeld = hold;
        DialogueManager.Instance?.SetCornerHudHidden(hold);
    }

    public void SetTint(string key)
    {
        if (!Tints.TryGetValue(key, out var recipe))
            return;
        mood = key;
        var tw = CreateTween().SetParallel(true);
        tw.TweenProperty(tintLayer, "color", recipe.tint, 1.6f);
        tw.TweenProperty(darken, "color", recipe.dark, 1.6f);
        ApplyMoodWeights(false);
        RefreshMist(recipe.mist);
    }

    private void ApplyMoodWeights(bool instant)
    {
        float m = 0f, r = 0f, d = 0f;
        switch (mood)
        {
            case "rain":
                r = 1f;
                break;
            case "dusk":
            case "night":
                d = 1f;
                break;
            case "noon":
                m = 0.62f;
                r = 0.18f;
                d = 0.20f;
                break;
            default:
                m = 1f;
                break;
        }
        if (instant)
        {
            moodMorning = m;
            moodRain = r;
            moodDusk = d;
            SetBackdropAlpha();
            return;
        }
        var tw = CreateTween().SetParallel(true);
        tw.TweenMethod(Callable.From<float>(v => { moodMorning = v; SetBackdropAlpha(); }), moodMorning, m, 1.6f);
        tw.TweenMethod(Callable.From<float>(v => { moodRain = v; SetBackdropAlpha(); }), moodRain, r, 1.6f);
        tw.TweenMethod(Callable.From<float>(v => { moodDusk = v; SetBackdropAlpha(); }), moodDusk, d, 1.6f);
    }

    private void SetBackdropAlpha()
    {
        if (bgMorning != null)
            bgMorning.Modulate = new Color(1, 1, 1, moodMorning);
        if (bgRain != null)
            bgRain.Modulate = new Color(1, 1, 1, moodRain);
        if (bgDusk != null)
            bgDusk.Modulate = new Color(1, 1, 1, moodDusk);
    }

    private void RefreshMist(Color mist)
    {
        if (mistBand?.Texture is not GradientTexture2D gtex || gtex.Gradient == null)
            return;
        gtex.Gradient.SetColor(0, mist with { A = 0f });
        gtex.Gradient.SetColor(1, mist);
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
    public float MoodMorning => moodMorning;
    public float MoodRain => moodRain;
    public float MoodDusk => moodDusk;

    public void EnableRideGameplay()
    {
        rideGameplay = true;
        SetObjective(string.IsNullOrEmpty(objectiveLabel?.Text)
            ? "骑行 · ← → 或点左右半屏躲开水洼，电量会自己往下走"
            : objectiveLabel.Text);
        RefreshKmHud();
    }

    public void SetDuskDrain(bool on) => duskDrain = on;
    public void SetPracticeDrain(bool on) => practiceDrain = on;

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
        RefreshKmHud();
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
        if (GameSettings.Instance?.ReduceMotion != true)
        {
            batteryFrame.PivotOffset = batteryFrame.Size * 0.5f;
            batteryFrame.Scale = new Vector2(1.04f, 1.04f);
            var pulse = CreateTween();
            pulse.TweenProperty(batteryFrame, "scale", Vector2.One, 0.22f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
        RefreshBatteryLowPulse(percent <= 30f);
        RefreshKmHud();
    }

    public void HideBattery()
    {
        batteryHud.Visible = false;
        RefreshBatteryLowPulse(false);
    }

    public void SetObjective(string text)
    {
        if (objectiveLabel == null)
            return;
        bool on = !string.IsNullOrEmpty(text);
        objectiveLabel.Visible = on;
        if (objectiveLabel.HasMeta("chip"))
        {
            var chip = objectiveLabel.GetMeta("chip").AsGodotObject() as CanvasItem;
            if (chip != null)
                chip.Visible = on;
        }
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

    private void RefreshKmHud()
    {
        if (kmLabel == null)
            return;
        kmLabel.Text = pushing ? $"还剩 {Mathf.Max(1, kmLeft):0} 公里 · 推车" : $"还剩 {kmLeft:0} 公里";
    }

    public void ShowBanner(string contact, string text)
    {
        bannerName.Text = contact;
        bannerText.Text = text;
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

    public void AddSign(string text, float delay = 0f, float speed = 1.0f)
    {
        var board = new Panel();
        var style = PaperUi.Panel(new Color(0.22f, 0.34f, 0.26f, 0.90f), 8, 2, 4);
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

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        float dt = (float)delta;
        TickParallax(dt);

        for (int i = passers.Count - 1; i >= 0; i--)
        {
            var body = passers[i];
            if (!GodotObject.IsInstanceValid(body) || !body.HasMeta("pass_t"))
            {
                passers.RemoveAt(i);
                continue;
            }

            float t = (float)body.GetMeta("pass_t") + dt / (float)body.GetMeta("pass_dur");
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
                int km = Mathf.Max(1, (int)kmLeft - rng.Next(0, 4));
                AddMarker($"G205 {km}", 0f, 1f);
            }
            float kmRate = pushing ? 1.6f : raining ? 3.4f : 5.2f;
            if (practiceDrain)
                kmRate *= 2.4f;
            kmLeft = Mathf.Max(0f, kmLeft - dt * kmRate);
            RefreshKmHud();
        }

        TickRideGameplay(dt);
    }

    private void TickParallax(float dt)
    {
        if (GameSettings.Instance?.ReduceMotion == true)
            return;
        parallaxT += dt;
        float steer = road?.Steer ?? 0f;
        float drift = Mathf.Sin(parallaxT * 0.18f) * 10f;
        float near = steer * -22f + drift;
        float far = steer * -10f + drift * 0.45f;
        ApplyParallax(bgMorning, far);
        ApplyParallax(bgRain, far * 1.05f);
        ApplyParallax(bgDusk, far);
        if (mistBand != null)
            mistBand.OffsetLeft = near * 0.25f;
    }

    private static void ApplyParallax(TextureRect rect, float x)
    {
        if (rect == null)
            return;
        rect.OffsetLeft = -48 + x;
        rect.OffsetRight = 48 + x;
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

    private void BuildBatteryHud()
    {
        batteryHud = new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false, ZIndex = 18 };
        batteryHud.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(batteryHud);

        var kmCard = new Panel();
        var kmStyle = PaperUi.Panel(new Color(0.96f, 0.92f, 0.84f, 0.90f), 10, 1, 6);
        kmStyle.ContentMarginLeft = kmStyle.ContentMarginRight = 0;
        kmStyle.ContentMarginTop = kmStyle.ContentMarginBottom = 0;
        kmCard.AddThemeStyleboxOverride("panel", kmStyle);
        kmCard.AnchorLeft = 0f; kmCard.AnchorRight = 0f;
        kmCard.AnchorTop = 1f; kmCard.AnchorBottom = 1f;
        kmCard.OffsetLeft = 32; kmCard.OffsetTop = -96;
        kmCard.OffsetRight = 280; kmCard.OffsetBottom = -44;
        batteryHud.AddChild(kmCard);

        kmLabel = new Label
        {
            Text = "还剩 389 公里",
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        kmLabel.AddThemeFontSizeOverride("font_size", 18);
        kmLabel.AddThemeColorOverride("font_color", PaperUi.Ink);
        kmLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        kmCard.AddChild(kmLabel);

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
        objectiveLabel.AddThemeColorOverride("font_outline_color", new Color(0.98f, 0.94f, 0.86f, 0.96f));
        objectiveLabel.AddThemeConstantOverride("outline_size", 8);
        var objectiveChip = new Panel { MouseFilter = MouseFilterEnum.Ignore, ZIndex = 17 };
        var chipStyle = PaperUi.Panel(new Color(0.96f, 0.92f, 0.84f, 0.88f), 10, 1, 4);
        chipStyle.ContentMarginLeft = chipStyle.ContentMarginRight = 0;
        chipStyle.ContentMarginTop = chipStyle.ContentMarginBottom = 0;
        objectiveChip.AddThemeStyleboxOverride("panel", chipStyle);
        objectiveChip.AnchorLeft = 0.5f;
        objectiveChip.AnchorRight = 0.5f;
        objectiveChip.AnchorTop = 0f;
        objectiveChip.AnchorBottom = 0f;
        objectiveChip.OffsetLeft = -300;
        objectiveChip.OffsetRight = 300;
        objectiveChip.OffsetTop = 12;
        objectiveChip.OffsetBottom = 56;
        AddChild(objectiveChip);
        objectiveChip.Visible = false;
        objectiveLabel.SetMeta("chip", objectiveChip);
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

    private partial class RoadLayer : Control
    {
        public RideTrack G;

        private float scrollT;
        private float tSec;
        private bool moving;
        private float steer;
        private float steerInput;
        public float Steer => steer;

        private class Obstacle { public float X; public float Z; public int Kind; public bool Hit; }
        private readonly List<Obstacle> obstacles = new();
        private float spawnAcc;
        private readonly System.Random rng = new();
        private Texture2D washTex;
        private const string WashPath = "res://assets/art/ride/road_wash_watercolor.jpg";
        private const string AsphaltPath = "res://assets/art/ride/asphalt_watercolor.jpg";

        private void EnsureWash()
        {
            if (washTex != null)
                return;
            if (ResourceLoader.Exists(WashPath))
                washTex = GD.Load<Texture2D>(WashPath);
            else if (ResourceLoader.Exists(AsphaltPath))
                washTex = GD.Load<Texture2D>(AsphaltPath);
        }

        public override void _Process(double delta)
        {
            if (!IsVisibleInTree()) return;
            float dt = (float)delta;
            tSec += dt;

            steerInput = 0f;
            if (Pressed("ride_left") || Input.IsKeyPressed(Key.Left) || Input.IsKeyPressed(Key.A))
                steerInput = -1f;
            else if (Pressed("ride_right") || Input.IsKeyPressed(Key.Right) || Input.IsKeyPressed(Key.D))
                steerInput = 1f;
            else if (G != null && G.SteerClick != 0f)
                steerInput = G.SteerClick;

            float stick = 0f;
            if (InputMap.HasAction("ride_left") || InputMap.HasAction("ui_left"))
            {
                stick = Input.GetAxis("ui_left", "ui_right");
                if (Mathf.Abs(stick) > 0.28f && steerInput == 0f)
                    steerInput = Mathf.Clamp(stick, -1f, 1f);
            }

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
                if (G != null && G.IsRaining)
                    roll *= G.RideGameplayOn ? 0.50f : 0.72f;
                if (G != null && G.IsPushing)
                    roll *= 0.42f;
                roll *= 1f + Mathf.Abs(steer) * 0.08f;
                scrollT = (scrollT + dt * roll) % 1f;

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
                        Kind = kind,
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

        private static bool Pressed(string action) =>
            InputMap.HasAction(action) && Input.IsActionPressed(action);

        public void SetMoving(bool on) => moving = on;

        public override void _Draw()
        {
            float w = Size.X;
            float h = Size.Y;
            float horizon = h * 0.58f;

            float vanishX = w * 0.5f + steer * w * 0.08f;
            float riderX = w * 0.5f + steer * w * 0.30f;
            float roadHalfNear = w * 0.36f;
            float roadHalfFar = w * 0.028f;

            float rainW = G?.MoodRain ?? 0f;
            float duskW = G?.MoodDusk ?? 0f;
            float mornW = G?.MoodMorning ?? 1f;

            Color roadCol = Mix(
                new Color(0.70f, 0.62f, 0.48f, 0.42f),
                new Color(0.42f, 0.46f, 0.50f, 0.50f),
                new Color(0.62f, 0.44f, 0.28f, 0.46f),
                mornW, rainW, duskW);
            Color lineCol = Mix(
                new Color(0.94f, 0.88f, 0.70f, 0.55f),
                new Color(0.78f, 0.82f, 0.86f, 0.42f),
                new Color(0.96f, 0.78f, 0.48f, 0.58f),
                mornW, rainW, duskW);

            float Hash(int i) => Mathf.Abs(Mathf.Sin(i * 12.9898f) * 43758.5453f) % 1f;
            float RoadEdgeAt(float y, int side)
            {
                float k = Mathf.Clamp((y - horizon) / Mathf.Max(1f, h - horizon), 0f, 1f);
                return Mathf.Lerp(vanishX + side * roadHalfFar, w * 0.5f + side * roadHalfNear, k);
            }

            // 水彩底图自己带着田野和村子。这里只铺一层很淡的路肩水色，不盖住画。
            Color shoulder = Mix(
                new Color(0.62f, 0.60f, 0.46f, 0.10f),
                new Color(0.46f, 0.52f, 0.50f, 0.14f),
                new Color(0.52f, 0.40f, 0.28f, 0.12f),
                mornW, rainW, duskW);
            DrawRect(new Rect2(0, horizon + h * 0.04f, w, h - horizon), shoulder);

            // 芦苇：多在左侧，风里轻轻偏
            for (int i = 0; i < 28; i++)
            {
                float t = (Hash(i * 11 + 4) + scrollT * 0.70f) % 1f;
                float y = Mathf.Lerp(horizon + h * 0.03f, h * 1.02f, t * t * (3f - 2f * t));
                float edge = RoadEdgeAt(y, -1);
                float x = edge - (10f + 70f * Hash(i * 5)) * (0.3f + t);
                if (x < -30f || x > w + 30f)
                    continue;
                float len = Mathf.Lerp(8f, 46f, t) * (0.7f + 0.5f * Hash(i + 2));
                float sway = Mathf.Sin(tSec * 1.6f + i) * len * 0.18f;
                var reed = Mix(
                    new Color(0.42f, 0.46f, 0.30f, 0.28f + 0.40f * t),
                    new Color(0.34f, 0.40f, 0.36f, 0.30f + 0.38f * t),
                    new Color(0.40f, 0.32f, 0.20f, 0.30f + 0.38f * t),
                    mornW, rainW, duskW);
                DrawLine(new Vector2(x, y), new Vector2(x + sway, y - len), reed, Mathf.Lerp(1.1f, 2.6f, t));
            }

            // 右侧偶发树丛，不和左边对称
            for (int i = 0; i < 7; i++)
            {
                float t = (i / 7f + scrollT * 0.55f + 0.13f) % 1f;
                if (Hash(i + 21) < 0.35f)
                    continue;
                float y = Mathf.Lerp(horizon + h * 0.04f, h * 0.98f, t * t);
                float x = RoadEdgeAt(y, 1) + Mathf.Lerp(18f, 90f, t);
                float r = Mathf.Lerp(6f, 38f, t);
                var clump = Mix(
                    new Color(0.34f, 0.42f, 0.30f, 0.22f + 0.28f * t),
                    new Color(0.28f, 0.36f, 0.34f, 0.24f + 0.28f * t),
                    new Color(0.32f, 0.24f, 0.16f, 0.26f + 0.28f * t),
                    mornW, rainW, duskW);
                DrawColoredPolygon(new[]
                {
                    new Vector2(x - r * 0.9f, y),
                    new Vector2(x - r * 0.3f, y - r * 1.3f),
                    new Vector2(x + r * 0.5f, y - r * 1.1f),
                    new Vector2(x + r, y - r * 0.2f),
                    new Vector2(x + r * 0.2f, y + r * 0.15f),
                }, clump);
            }

            // 单侧电线杆 / 里程碑：偶尔一根，不再左右成对
            for (int i = 0; i < 4; i++)
            {
                float t = (i / 4f + scrollT * 0.82f + 0.27f) % 1f;
                float y = Mathf.Lerp(horizon, h, t * t * (3f - 2f * t));
                bool right = Hash(i + 40) > 0.45f;
                float poleX = right
                    ? RoadEdgeAt(y, 1) + Mathf.Lerp(8f, 46f, t)
                    : RoadEdgeAt(y, -1) - Mathf.Lerp(8f, 40f, t);
                if (Hash(i + 8) > 0.62f)
                {
                    float mh = Mathf.Lerp(5f, 28f, t);
                    DrawRect(new Rect2(poleX - 5f * t, y - mh, 10f + 8f * t, mh),
                        new Color(0.72f, 0.68f, 0.58f, 0.35f + 0.35f * t));
                    continue;
                }
                float poleH = Mathf.Lerp(10f, 168f, t * t);
                var poleCol = new Color(0.28f, 0.24f, 0.20f, 0.28f + 0.42f * t);
                DrawLine(new Vector2(poleX, y), new Vector2(poleX + (right ? 2f : -2f), y - poleH),
                    poleCol, Mathf.Lerp(1.2f, 4.2f, t));
            }

            DrawColoredPolygon(new[]
            {
                new Vector2(vanishX - roadHalfFar, horizon),
                new Vector2(vanishX + roadHalfFar, horizon),
                new Vector2(w * 0.5f + roadHalfNear, h),
                new Vector2(w * 0.5f - roadHalfNear, h),
            }, roadCol);

            EnsureWash();
            if (washTex != null)
            {
                int bands = 48;
                float texH = washTex.GetHeight();
                float texW = washTex.GetWidth();
                float bandSrc = Mathf.Max(8f, texH * 0.12f);
                Color washTint = Mix(new Color(1.05f, 0.98f, 0.88f, 0.78f),
                    new Color(0.78f, 0.84f, 0.90f, 0.80f),
                    new Color(1.08f, 0.86f, 0.62f, 0.78f),
                    mornW, rainW, duskW);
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
                    DrawTextureRectRegion(washTex, dest, src, washTint);
                }
            }

            // 路面上沿再铺一层雾，把灭点融进远山
            for (int i = 0; i < 10; i++)
            {
                float t = i / 9f;
                float y = horizon - h * 0.10f + t * h * 0.16f;
                float a = Mathf.Sin(t * Mathf.Pi) * 0.34f;
                DrawRect(new Rect2(0, y, w, h * 0.02f + 2f),
                    Mix(new Color(0.90f, 0.86f, 0.76f, a),
                        new Color(0.74f, 0.78f, 0.80f, a),
                        new Color(0.82f, 0.62f, 0.42f, a),
                        mornW, rainW, duskW));
            }

            if (rainW > 0.2f)
            {
                for (int i = 0; i < 9; i++)
                {
                    float t = (Hash(i * 17) + scrollT * 0.9f) % 1f;
                    float y = Mathf.Lerp(horizon + 20f, h * 0.92f, t * t);
                    float half = Mathf.Lerp(roadHalfFar, roadHalfNear, t);
                    float x = Mathf.Lerp(vanishX, w * 0.5f, t) + (Hash(i + 3) - 0.5f) * half * 0.8f;
                    DrawSetTransform(new Vector2(x, y), 0f, new Vector2(1.6f, 0.38f));
                    DrawCircle(Vector2.Zero, Mathf.Lerp(6f, 28f, t), new Color(0.62f, 0.70f, 0.78f, 0.18f * rainW));
                    DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
                }
                for (int i = 0; i < 18; i++)
                {
                    float x = (Hash(i + 60) * w + scrollT * 40f) % w;
                    float y = horizon + Hash(i + 70) * (h - horizon);
                    DrawLine(new Vector2(x, y), new Vector2(x - 6f, y + 18f),
                        new Color(0.78f, 0.84f, 0.90f, 0.16f * rainW), 1.2f);
                }
            }

            if (duskW > 0.25f && moving)
            {
                DrawColoredPolygon(new[]
                {
                    new Vector2(riderX - 20f, h * 0.78f),
                    new Vector2(vanishX - 40f, horizon + 30f),
                    new Vector2(vanishX + 50f, horizon + 30f),
                    new Vector2(riderX + 36f, h * 0.78f),
                }, new Color(0.98f, 0.78f, 0.42f, 0.10f * duskW));
            }

            for (int side = -1; side <= 1; side += 2)
            {
                float farX = vanishX + side * roadHalfFar;
                float nearX = w * 0.5f + side * roadHalfNear;
                DrawLine(new Vector2(farX, horizon), new Vector2(nearX, h), lineCol, 2.6f);
            }

            for (int i = 0; i < 11; i++)
            {
                float t0 = (i / 11f + scrollT) % 1f;
                float t1 = (t0 + 0.040f) % 1f;
                if (t1 < t0) t1 += 1f;
                float y0 = Mathf.Lerp(horizon, h, t0 * t0 * (3f - 2f * t0));
                float y1 = Mathf.Lerp(horizon, h, t1 * t1 * (3f - 2f * t1));
                float x0 = Mathf.Lerp(vanishX, w * 0.5f + steer * w * 0.08f, t0);
                float x1 = Mathf.Lerp(vanishX, w * 0.5f + steer * w * 0.08f, t1);
                DrawLine(new Vector2(x0, y0), new Vector2(x1, y1), lineCol, Mathf.Lerp(1.2f, 5.2f, t0));
            }

            foreach (var ob in obstacles)
            {
                float z = ob.Z;
                if (z <= 0f || z >= 1.12f)
                    continue;
                float persp = z * z;
                float y = horizon + (h * 0.86f - horizon) * persp;
                float halfRoad = Mathf.Lerp(roadHalfFar, roadHalfNear, persp);
                float x = vanishX + ob.X * halfRoad;
                float sc = h / 1080f * (0.25f + persp * 1.5f);
                float alpha = Mathf.Clamp(1.4f - z * 1.3f, 0f, 1f);
                if (alpha <= 0.02f)
                    continue;

                switch (ob.Kind)
                {
                    case 0:
                        DrawSetTransform(new Vector2(x, y), 0f, new Vector2(1f, 0.35f));
                        DrawCircle(Vector2.Zero, 34f * sc, new Color(0.22f, 0.26f, 0.30f, 0.42f * alpha));
                        DrawCircle(Vector2.Zero, 22f * sc, new Color(0.55f, 0.62f, 0.70f, 0.28f * alpha));
                        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
                        break;
                    case 1:
                        DrawLine(new Vector2(x - 30 * sc, y), new Vector2(x + 8 * sc, y - 4 * sc),
                            new Color(0.28f, 0.20f, 0.14f, 0.75f * alpha), 4f * sc);
                        DrawLine(new Vector2(x + 8 * sc, y - 4 * sc), new Vector2(x + 36 * sc, y - 1 * sc),
                            new Color(0.30f, 0.22f, 0.15f, 0.70f * alpha), 3f * sc);
                        break;
                    case 2:
                        DrawCircle(new Vector2(x, y), 11f * sc, new Color(0.46f, 0.42f, 0.36f, 0.80f * alpha));
                        DrawCircle(new Vector2(x + 16 * sc, y + 3 * sc), 7f * sc, new Color(0.42f, 0.38f, 0.32f, 0.75f * alpha));
                        DrawCircle(new Vector2(x - 14 * sc, y + 2 * sc), 5f * sc, new Color(0.44f, 0.40f, 0.34f, 0.70f * alpha));
                        break;
                    case 3:
                        DrawLine(new Vector2(x, y), new Vector2(x, y - 52 * sc),
                            new Color(0.36f, 0.30f, 0.24f, 0.85f * alpha), 3f * sc);
                        DrawColoredPolygon(new[]
                        {
                            new Vector2(x, y - 78 * sc),
                            new Vector2(x - 20 * sc, y - 48 * sc),
                            new Vector2(x + 20 * sc, y - 48 * sc),
                        }, new Color(0.82f, 0.66f, 0.32f, 0.80f * alpha));
                        break;
                }
            }

            DrawRider(h, riderX);
        }

        private void DrawRider(float h, float riderX)
        {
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
                DrawCircle(Vector2.Zero, 70f * s, new Color(0.62f, 0.70f, 0.78f, 0.26f * sa));
                DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            }

            var ink = new Color(0.16f, 0.12f, 0.09f);
            var inkHi = new Color(0.34f, 0.28f, 0.22f);
            var rim = new Color(0.92f, 0.84f, 0.68f, 0.50f);
            var cloth = new Color(0.42f, 0.34f, 0.26f);

            DrawSetTransform(new Vector2(rx, baseY + 4f * s), 0f, new Vector2(1f, 0.26f));
            DrawCircle(Vector2.Zero, 96f * s, new Color(0.10f, 0.08f, 0.06f, 0.26f));
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

            float lean = pushingNow ? 0f : steer * -0.22f;
            DrawSetTransform(new Vector2(rx, baseY), lean, Vector2.One);

            if (pushingNow)
            {
                // 推车：人在车左侧，双手握住车把，一步一步走
                DrawCircle(new Vector2(-18f * s, -8f * s), 16f * s, ink);
                DrawCircle(new Vector2(28f * s, -8f * s), 16f * s, ink);
                DrawCircle(new Vector2(-18f * s, -8f * s), 8f * s, new Color(0.40f, 0.36f, 0.30f));
                DrawCircle(new Vector2(28f * s, -8f * s), 8f * s, new Color(0.40f, 0.36f, 0.30f));
                DrawStyleBox(new StyleBoxFlat
                {
                    BgColor = inkHi,
                    CornerRadiusTopLeft = 10, CornerRadiusTopRight = 12,
                    CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
                }, new Rect2(-28 * s, -42 * s, 78 * s, 22 * s));
                DrawLine(new Vector2(36f * s, -42f * s), new Vector2(48f * s, -62f * s), ink, 4.5f * s);

                float step = Mathf.Sin(tSec * 4.2f) * 6f * s;
                DrawLine(new Vector2(-52f * s, -8f * s), new Vector2(-48f * s + step, -36f * s), ink, 8f * s);
                DrawLine(new Vector2(-40f * s, -8f * s), new Vector2(-44f * s - step, -36f * s), ink, 8f * s);
                DrawColoredPolygon(new[]
                {
                    new Vector2(-62f * s, -36f * s),
                    new Vector2(-34f * s, -38f * s),
                    new Vector2(-30f * s, -86f * s),
                    new Vector2(-58f * s, -90f * s),
                }, cloth);
                DrawLine(new Vector2(-36f * s, -78f * s), new Vector2(10f * s, -58f * s), ink, 7f * s);
                DrawCircle(new Vector2(-46f * s, -104f * s), 15f * s, ink);
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
            else
            {
                if (moving)
                {
                    DrawColoredPolygon(new[]
                    {
                        new Vector2(44f * s, -58f * s),
                        new Vector2(190f * s, -96f * s),
                        new Vector2(196f * s, -22f * s),
                    }, new Color(0.98f, 0.90f, 0.68f, 0.12f));
                    DrawCircle(new Vector2(45f * s, -58f * s), 7f * s, new Color(1f, 0.94f, 0.76f, 0.85f));
                }

                foreach (float wx in new[] { -34f, 36f })
                {
                    DrawCircle(new Vector2(wx * s, -8f * s), 17f * s, ink);
                    DrawCircle(new Vector2(wx * s, -8f * s), 10f * s, new Color(0.40f, 0.36f, 0.30f));
                    DrawCircle(new Vector2(wx * s, -8f * s), 3.6f * s, new Color(0.18f, 0.14f, 0.11f));
                }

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
                DrawColoredPolygon(new[]
                {
                    new Vector2(30f * s, -58f * s),
                    new Vector2(48f * s, -84f * s),
                    new Vector2(56f * s, -58f * s),
                }, new Color(0.78f, 0.80f, 0.76f, 0.40f));
                DrawLine(new Vector2(-30f * s, -14f * s), new Vector2(-62f * s, -18f * s),
                    new Color(0.40f, 0.36f, 0.30f), 5f * s);
                if (moving)
                    DrawCircle(new Vector2(-50f * s, -34f * s), 5f * s, new Color(0.86f, 0.32f, 0.24f, 0.85f));
                DrawLine(new Vector2(36f * s, -58f * s), new Vector2(48f * s, -72f * s), ink, 5 * s);

                DrawLine(new Vector2(-4f * s, -40f * s), new Vector2(14f * s, -26f * s), ink, 11 * s);
                DrawLine(new Vector2(14f * s, -26f * s), new Vector2(6f * s, -10f * s), ink, 9 * s);
                DrawColoredPolygon(new[]
                {
                    new Vector2(-24f * s, -38f * s),
                    new Vector2(12f * s, -40f * s),
                    new Vector2(20f * s, -88f * s),
                    new Vector2(-10f * s, -96f * s),
                }, cloth);
                DrawStyleBox(new StyleBoxFlat
                {
                    BgColor = new Color(0.30f, 0.26f, 0.22f),
                    CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8,
                    CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
                }, new Rect2(-34 * s, -92 * s, 30 * s, 34 * s));
                DrawLine(new Vector2(6f * s, -84f * s), new Vector2(46f * s, -70f * s), ink, 8 * s);

                float flap = Mathf.Sin(tSec * 7f) * 6f * s;
                DrawColoredPolygon(new[]
                {
                    new Vector2(-22f * s, -74f * s),
                    new Vector2(-58f * s, -66f * s + flap),
                    new Vector2(-30f * s, -52f * s),
                }, new Color(0.28f, 0.22f, 0.18f, 0.95f));

                DrawCircle(new Vector2(2f * s, -104f * s), 17f * s, ink);
                DrawArc(new Vector2(2f * s, -104f * s), 17f * s, Mathf.DegToRad(-40), Mathf.DegToRad(70),
                    18, new Color(0.86f, 0.82f, 0.72f, 0.35f), 3f * s);
                DrawLine(new Vector2(-30f * s, -46f * s), new Vector2(26f * s, -46f * s), rim, 2f * s);
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }

            if (moving && Mathf.Abs(steer) < 0.04f)
            {
                var font = GetThemeDefaultFont();
                string hint = G != null && G.IsPushing
                    ? "推着车往前走 · ← → 仍可轻轻让一让"
                    : G != null && G.RideGameplayOn
                        ? "← → 或点左右半屏躲开水洼 · 撞上只晃一下"
                        : "← → 轻轻挪动，风里没有对错";
                DrawString(font, new Vector2(Size.X * 0.5f - 210, h * 0.965f),
                    hint, HorizontalAlignment.Left, -1, 19,
                    new Color(0.95f, 0.93f, 0.86f, 0.55f));
            }
        }

        private static Color Mix(Color a, Color b, Color c, float wa, float wb, float wc)
        {
            float sum = Mathf.Max(0.001f, wa + wb + wc);
            wa /= sum; wb /= sum; wc /= sum;
            return new Color(
                a.R * wa + b.R * wb + c.R * wc,
                a.G * wa + b.G * wb + c.G * wc,
                a.B * wa + b.B * wb + c.B * wc,
                a.A * wa + b.A * wb + c.A * wc);
        }
    }
}

using Godot;
using System.Collections.Generic;

/// <summary>
/// 公路滚行层。第十二章改成 99 公里复古摩托横版水彩卷轴：
/// 远景视差、无缝路面、辐条轮和骑手/推车循环，雨幕与车灯按天光开关。
///
/// 【与章节脚本的关系】Ch12 是导演，RideTrack 是舞台。
/// 旧 API（Start/Stop/SetTint/SetRain/SetBattery/AddSign/AddMarker/PauseForChoice/Resume）
/// 全部保留，章节脚本零破坏。内部仍用 battery 字段表示油量。
///
/// 【Module 3】EnableRideGameplay() 之后：油量随骑行连续下降；水洼/路障可躲，
/// 撞上只轻罚 -2% 并晃一下；雨天更慢、转向更沉。赌一把若黄昏油量耗尽，
/// 无缝切到推车前行，不弹失败重来。
/// </summary>
public partial class RideTrack : Control
{
    public const string BgMorning = "res://assets/art/ride/v2_99km/backdrop_morning_1080p.jpg";
    public const string BgRain = "res://assets/art/ride/v2_99km/backdrop_rain_1080p.jpg";
    public const string BgDusk = "res://assets/art/ride/v2_99km/backdrop_dusk_1080p.jpg";
    public const string PaperGrain = "res://assets/ride/paper_grain.jpg";
    public const string RainOverlayPath = "res://assets/art/ride/v2_99km/rain_overlay.png";
    public const string BagCloseupPath = "res://assets/art/ride/v2_99km/bag_easter_egg_closeup.png";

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
    private float kmLeft = 99f;
    private int lastKmMark = 99;
    private float fuelPulseT;
    private float fuelDeltaShown;
    private TextureRect rainOverlayA;
    private TextureRect rainOverlayB;
    private TextureRect bagCloseup;
    private float rainScroll;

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
        BuildRainOverlays();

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
        if (engine == null)
            return;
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
        if (rainOverlayA != null)
        {
            tw.Parallel().TweenProperty(rainOverlayA, "modulate:a", on ? 0.72f : 0f, fade);
            tw.Parallel().TweenProperty(rainOverlayB, "modulate:a", on ? 0.48f : 0f, fade);
        }
        if (on)
            AddFlavor(rideGameplay
                ? "雨砸下来了 · 路更沉，水洼也更多，躲开比硬闯省油"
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
        lastKmMark = 99;
        SetObjective(string.IsNullOrEmpty(objectiveLabel?.Text)
            ? "骑行 · ← → 或点左右半屏躲开水洼，油量会自己往下走"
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
        SetBattery(0f, "油尽熄火 · 推车前行");
        SetObjective("推车前行 · 最后一段路，一步一步走进去");
        AddFlavor("发动机咳了两声，熄了。你下车，把车把握紧。", 0.08f);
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
        fuelPulseT = 0.42f;
        fuelDeltaShown = -2f;
        float next = Mathf.Max(0f, batteryPercent - 2f);
        ApplyBattery(next, "");
        string sfx = kind == 0 ? "res://assets/audio/sfx/sfx_rain.wav" : AudioManager.SfxMetalTap;
        AudioManager.Instance?.PlaySfx(sfx, -11f, 0.06f);
        AddFlavor(kind == 0 ? "水洼溅起来，车把晃了一下 · 油量 −2%" : "路上的东西磕了一下，稳住 · 油量 −2%", 0.04f);
        if (next <= 0.05f)
        {
            if (duskDrain)
                BeginPushFinale();
            else
                ApplyBattery(1f, "油量告急");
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
        if (fuelPulseT > 0f)
            c = c.Lightened(0.18f);
        batteryFill.Color = c;
        if (pushing)
            batteryLabel.Text = "推车前行";
        else if (!string.IsNullOrEmpty(text))
            batteryLabel.Text = text;
        else if (fuelPulseT > 0f && fuelDeltaShown < -0.1f)
            batteryLabel.Text = $"油量 {percent:0}%  {fuelDeltaShown:0}";
        else
            batteryLabel.Text = $"油量 {percent:0}%";
        if (batteryHint != null)
        {
            batteryHint.Visible = pushing || percent <= 35f;
            batteryHint.Text = pushing
                ? "没油了 · 推着走也没关系"
                : percent <= 12f
                    ? "快没油了 · 下一站别赌了"
                    : percent <= 20f
                        ? "油量告急 · 先找加油站再赶路"
                        : "油量偏低 · 留意路边加油站";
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
        batteryLabel.Text = string.IsNullOrEmpty(text) ? $"油量 {percent:0}%" : text;
        if (batteryHint != null)
        {
            batteryHint.Visible = percent <= 35f;
            batteryHint.Text = percent <= 12f
                ? "快没油了 · 下一站别赌了"
                : percent <= 20f
                    ? "油量告急 · 先找加油站再赶路"
                    : "油量偏低 · 留意路边加油站";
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
        float ridden = Mathf.Clamp(99f - kmLeft, 0f, 99f);
        kmLabel.Text = pushing
            ? $"已骑 {ridden:0} / 99 · 还剩 {Mathf.Max(1, kmLeft):0} 公里 · 推车"
            : $"已骑 {ridden:0} / 99 · 还剩 {kmLeft:0} 公里";
    }

    private void MaybeSpawnKmSign()
    {
        int[] marks = { 90, 75, 60, 45, 30, 15, 8, 3 };
        int now = Mathf.Max(0, (int)kmLeft);
        foreach (int mark in marks)
        {
            if (lastKmMark > mark && now <= mark)
            {
                lastKmMark = mark;
                AddSign($"里程碑 · 还剩 {mark} 公里", 0.05f, 1.15f);
                AddMarker($"99→{99 - mark}", 0.2f, 1.05f);
                return;
            }
        }
        lastKmMark = Mathf.Min(lastKmMark, now);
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
        TickRainOverlay(dt);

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
                signCountdown = rng.Next(7, 12);
                AddMarker($"S211 {Mathf.Max(1, (int)kmLeft)}", 0f, 1f);
            }
            float kmRate = pushing ? 0.42f : raining ? 0.88f : 1.32f;
            if (practiceDrain)
                kmRate *= 2.4f;
            kmLeft = Mathf.Max(0f, kmLeft - dt * kmRate);
            MaybeSpawnKmSign();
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
        float scroll = road?.ScrollPixels ?? 0f;
        float far = -Mathf.PosMod(scroll * 0.22f, 120f) + steer * -14f;
        float mid = -Mathf.PosMod(scroll * 0.38f, 80f) + steer * -22f;
        ApplyParallax(bgMorning, far);
        ApplyParallax(bgRain, far * 1.06f);
        ApplyParallax(bgDusk, far);
        if (mistBand != null)
        {
            mistBand.OffsetLeft = mid;
            mistBand.OffsetRight = mid;
            mistBand.OffsetTop = Mathf.Sin(parallaxT * 0.7f) * 4f;
        }
    }

    private static void ApplyParallax(TextureRect rect, float x)
    {
        if (rect == null)
            return;
        rect.OffsetLeft = -72 + x;
        rect.OffsetRight = 72 + x;
    }

    private void BuildRainOverlays()
    {
        rainOverlayA = MakeRainOverlay("RainOverlayA", 0.0f);
        rainOverlayB = MakeRainOverlay("RainOverlayB", 0.35f);
        AddChild(rainOverlayA);
        AddChild(rainOverlayB);
    }

    private TextureRect MakeRainOverlay(string name, float phase)
    {
        var rect = new TextureRect
        {
            Name = name,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Tile,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1, 1, 1, 0),
            ZIndex = 12,
        };
        rect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        rect.SetMeta("phase", phase);
        if (ResourceLoader.Exists(RainOverlayPath))
            rect.Texture = GD.Load<Texture2D>(RainOverlayPath);
        return rect;
    }

    private void TickRainOverlay(float dt)
    {
        if (!raining || GameSettings.Instance?.ReduceMotion == true)
            return;
        rainScroll += dt * 280f;
        if (rainOverlayA != null)
        {
            rainOverlayA.OffsetLeft = -Mathf.PosMod(rainScroll, 240f);
            rainOverlayA.OffsetTop = Mathf.PosMod(rainScroll * 0.55f, 180f) - 40f;
        }
        if (rainOverlayB != null)
        {
            rainOverlayB.OffsetLeft = -Mathf.PosMod(rainScroll * 1.35f + 80f, 280f);
            rainOverlayB.OffsetTop = Mathf.PosMod(rainScroll * 0.72f + 40f, 200f) - 50f;
        }
    }

    /// <summary>黄昏尾声：邮差包印章特写轻轻叠上来。</summary>
    public void ShowBagCloseup(float seconds = 2.6f)
    {
        if (!ResourceLoader.Exists(BagCloseupPath))
            return;
        bagCloseup?.QueueFree();
        bagCloseup = new TextureRect
        {
            Name = "BagCloseup",
            Texture = GD.Load<Texture2D>(BagCloseupPath),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1, 1, 1, 0),
            ZIndex = 22,
        };
        bagCloseup.AnchorLeft = 0.5f;
        bagCloseup.AnchorRight = 0.5f;
        bagCloseup.AnchorTop = 0.5f;
        bagCloseup.AnchorBottom = 0.5f;
        bagCloseup.OffsetLeft = -210;
        bagCloseup.OffsetRight = 210;
        bagCloseup.OffsetTop = -210;
        bagCloseup.OffsetBottom = 210;
        AddChild(bagCloseup);
        var tw = CreateTween();
        tw.TweenProperty(bagCloseup, "modulate:a", 0.92f, 0.55f).SetEase(Tween.EaseType.Out);
        tw.TweenInterval(seconds);
        tw.TweenProperty(bagCloseup, "modulate:a", 0f, 0.7f).SetEase(Tween.EaseType.In);
        tw.TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(bagCloseup))
                bagCloseup.QueueFree();
        }));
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
        fuelPulseT = Mathf.Max(0f, fuelPulseT - dt);
        if (fuelPulseT <= 0f)
            fuelDeltaShown = 0f;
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
        if (drop >= 0.35f)
        {
            fuelPulseT = 0.18f;
            fuelDeltaShown = -drop;
        }
        float next = batteryPercent - drop;
        if (next <= 0.05f)
        {
            if (duskDrain)
                BeginPushFinale();
            else
                ApplyBattery(1f, "油量告急");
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
            Amount = 560,
            AmountRatio = 0f,
            Lifetime = 1.15f,
            Preprocess = 0.85f,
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
            InitialVelocityMin = 1080f,
            InitialVelocityMax = 1420f,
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
        kmCard.OffsetRight = 420; kmCard.OffsetBottom = -44;
        batteryHud.AddChild(kmCard);

        kmLabel = new Label
        {
            Text = "已骑 0 / 99 · 还剩 99 公里",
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
            Text = "油量",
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
        public float ScrollPixels => scrollT * 1920f + tSec * 40f;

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

            float steerIn = GameSettings.Instance?.ReduceMotion == true ? 3.6f : 5.4f;
            float steerOut = GameSettings.Instance?.ReduceMotion == true ? 2.8f : 4.2f;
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
                float roll = GameSettings.Instance?.ReduceMotion == true ? 0.60f : 0.82f;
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
                        && ob.Z > 0.62f && ob.Z < 0.82f)
                    {
                        float hitW = ob.Kind == 3 ? 0.18f : 0.30f;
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

        private Texture2D roadMorning, roadRain, roadDusk;
        private Texture2D riderF1, riderF2, pusherF1, pusherF2, pusherF3, wheelTex, headlightTex;
        private Texture2D puddleMorning, puddleRain, puddleDusk;
        private Texture2D sign68, sign35, sign12, shopTex, milestoneTex;

        private static Texture2D LoadTex(string path) =>
            ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;

        private void EnsureRideArt()
        {
            if (roadMorning != null)
                return;
            const string root = "res://assets/art/ride/v2_99km/";
            roadMorning = LoadTex(root + "road_strip_morning_1080p.png");
            roadRain = LoadTex(root + "road_strip_rain_1080p.png");
            roadDusk = LoadTex(root + "road_strip_dusk_1080p.png");
            riderF1 = LoadTex(root + "rider_moto_body_f1.png");
            riderF2 = LoadTex(root + "rider_moto_body_f2.png");
            pusherF1 = LoadTex(root + "pusher_moto_f1.png");
            pusherF2 = LoadTex(root + "pusher_moto_f2.png");
            pusherF3 = LoadTex(root + "pusher_moto_f3.png");
            wheelTex = LoadTex(root + "moto_wheel.png");
            headlightTex = LoadTex(root + "headlight_glow.png");
            puddleMorning = LoadTex(root + "puddle_morning.png");
            puddleRain = LoadTex(root + "puddle_rain.png");
            puddleDusk = LoadTex(root + "puddle_dusk.png");
            sign68 = LoadTex(root + "sign_linjiang_68km.png");
            sign35 = LoadTex(root + "sign_linjiang_35km.png");
            sign12 = LoadTex(root + "sign_linjiang_12km.png");
            shopTex = LoadTex(root + "prop_roadside_shop.png");
            milestoneTex = LoadTex(root + "prop_milestone.png");
        }

        public override void _Draw()
        {
            EnsureRideArt();
            float w = Size.X;
            float h = Size.Y;
            float rainW = G?.MoodRain ?? 0f;
            float duskW = G?.MoodDusk ?? 0f;
            float mornW = G?.MoodMorning ?? 1f;
            float roadY = h * 0.62f;
            float roadH = h * 0.38f;
            float scrollPx = moving ? scrollT * 1920f : 0f;

            DrawRoadStrip(roadMorning, mornW, w, roadY, roadH, scrollPx);
            DrawRoadStrip(roadRain, rainW, w, roadY, roadH, scrollPx);
            DrawRoadStrip(roadDusk, duskW, w, roadY, roadH, scrollPx);

            DrawScrollingProp(shopTex, w, h, scrollPx * 0.62f, 0.18f, 168f, 0.70f);
            DrawScrollingProp(milestoneTex, w, h, scrollPx * 0.88f, 0.61f, 86f, 0.72f);
            Texture2D sign = mornW >= rainW && mornW >= duskW ? sign68 : rainW >= duskW ? sign35 : sign12;
            DrawScrollingProp(sign, w, h, scrollPx * 0.96f, 0.42f, 136f, 0.71f);

            if (G != null && G.IsRaining)
            {
                float streakScroll = scrollPx * 1.15f + tSec * 420f;
                for (int i = 0; i < 22; i++)
                {
                    float sx = Mathf.PosMod(i * 97f + streakScroll * 0.35f, w + 40f) - 20f;
                    float sy = Mathf.PosMod(i * 53f + streakScroll, h * 0.72f);
                    DrawLine(new Vector2(sx, sy), new Vector2(sx - 10f, sy + 28f),
                        new Color(0.78f, 0.84f, 0.92f, 0.22f), 1.6f);
                }
            }

            Texture2D puddle = rainW > 0.45f ? puddleRain : duskW > 0.45f ? puddleDusk : puddleMorning;
            foreach (var ob in obstacles)
            {
                float z = ob.Z;
                if (z <= 0f || z >= 1.12f)
                    continue;
                float x = Mathf.Lerp(w + 80f, -90f, z);
                float lane = Mathf.Clamp((ob.X + 0.55f) / 1.10f, 0f, 1f);
                float y = Mathf.Lerp(h * 0.70f, h * 0.90f, lane);
                float alpha = Mathf.Clamp(1.35f - z * 0.55f, 0.25f, 1f);
                if (ob.Kind == 0 && puddle != null)
                {
                    float pw = 150f;
                    float ph = 50f;
                    DrawTextureRect(puddle, new Rect2(x - pw * 0.5f, y - ph * 0.45f, pw, ph), false,
                        new Color(1, 1, 1, alpha));
                }
                else if (ob.Kind == 1)
                {
                    DrawLine(new Vector2(x - 28, y), new Vector2(x + 30, y - 4),
                        new Color(0.28f, 0.20f, 0.14f, 0.75f * alpha), 4f);
                }
                else if (ob.Kind == 2)
                {
                    DrawCircle(new Vector2(x, y), 10f, new Color(0.46f, 0.42f, 0.36f, 0.80f * alpha));
                    DrawCircle(new Vector2(x + 16, y + 3), 7f, new Color(0.42f, 0.38f, 0.32f, 0.75f * alpha));
                }
            }

            DrawRider(w, h);
        }

        private void DrawRoadStrip(Texture2D tex, float weight, float w, float y, float h, float scrollPx)
        {
            if (tex == null || weight <= 0.02f)
                return;
            float tw = tex.GetWidth();
            float offset = Mathf.PosMod(scrollPx, tw);
            var tint = new Color(1, 1, 1, weight);
            DrawTextureRect(tex, new Rect2(-offset, y, tw, h), false, tint);
            DrawTextureRect(tex, new Rect2(-offset + tw, y, tw, h), false, tint);
            if (tw < w)
                DrawTextureRect(tex, new Rect2(-offset + tw * 2f, y, tw, h), false, tint);
        }

        private void DrawScrollingProp(Texture2D tex, float w, float h, float scrollPx, float phase, float height, float ground)
        {
            if (tex == null)
                return;
            float span = w + 280f;
            float x = Mathf.PosMod(phase * span - scrollPx, span) - 140f;
            float aspect = tex.GetWidth() / Mathf.Max(1f, tex.GetHeight());
            float drawH = height;
            float drawW = drawH * aspect;
            float y = h * ground - drawH;
            DrawTextureRect(tex, new Rect2(x, y, drawW, drawH), false, Colors.White);
        }

        private void DrawRider(float w, float h)
        {
            bool pushingNow = G != null && G.IsPushing;
            float s = h / 1080f;
            float bobRate = pushingNow ? 4.2f : 8.5f;
            float bob = moving ? Mathf.Sin(tSec * bobRate) * (pushingNow ? 1.2f : 1.6f) * s : 0f;
            if (G != null && G.Wobble > 0f)
                bob += Mathf.Sin(tSec * 26f) * 7f * s * G.Wobble;

            float riderX = w * 0.33f + steer * w * 0.04f;
            float riderY = h * 0.78f + steer * h * 0.055f + bob;
            float bodyW = 430f * s;
            float bodyH = 344f * s;
            float left = riderX - bodyW * 0.42f;
            float top = riderY - bodyH * 0.78f;

            DrawSetTransform(new Vector2(riderX, riderY + 18f * s), 0f, new Vector2(1.35f, 0.28f));
            DrawCircle(Vector2.Zero, 92f * s, new Color(0.10f, 0.08f, 0.06f, 0.24f));
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

            if (G != null && G.Splash > 0f)
            {
                float sa = Mathf.Clamp(G.Splash / 0.72f, 0f, 1f);
                DrawSetTransform(new Vector2(riderX, riderY + 10f * s), 0f, new Vector2(1.4f, 0.38f));
                DrawCircle(Vector2.Zero, 70f * s, new Color(0.62f, 0.70f, 0.78f, 0.26f * sa));
                DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            }

            float wheelSpin = moving ? tSec * (pushingNow ? 3.4f : 9.2f) : 0f;
            float rearX = left + bodyW * 0.235f;
            float frontX = left + bodyW * 0.755f;
            float wheelY = top + bodyH * 0.745f;
            float wheelSize = 90f * s;
            // 骑行车身镂空了前后轮，推车帧自带车轮
            if (!pushingNow)
            {
                DrawWheel(rearX, wheelY, wheelSize, wheelSpin);
                DrawWheel(frontX, wheelY, wheelSize, wheelSpin);
            }

            Texture2D body;
            if (pushingNow)
            {
                int frame = ((int)(tSec * 5f)) % 4;
                body = frame switch
                {
                    0 => pusherF1,
                    1 => pusherF2,
                    2 => pusherF3,
                    _ => pusherF2,
                };
            }
            else
            {
                body = ((int)(tSec * 5f) % 2 == 0) ? riderF1 : riderF2;
            }
            if (body != null)
                DrawTextureRect(body, new Rect2(left, top, bodyW, bodyH), false, Colors.White);

            bool lampOn = G != null && (G.IsRaining || (G.MoodDusk > 0.4f) || G.CurrentMood == "night");
            if (lampOn && headlightTex != null && !pushingNow)
            {
                float pulse = 0.70f + 0.16f * Mathf.Sin(tSec * 5.4f);
                float glowW = 248f * s;
                float glowH = 124f * s;
                DrawTextureRect(headlightTex, new Rect2(frontX + 14f * s, wheelY - glowH * 0.74f, glowW, glowH),
                    false, new Color(1f, 0.93f, 0.74f, pulse));
                DrawCircle(new Vector2(frontX + 86f * s, wheelY + 8f * s), 54f * s,
                    new Color(1f, 0.90f, 0.62f, 0.10f + 0.04f * Mathf.Sin(tSec * 5.4f)));
            }

            if (moving && Mathf.Abs(steer) < 0.04f)
            {
                var font = GetThemeDefaultFont();
                string hint = pushingNow
                    ? "推着车往前走 · ← → 仍可轻轻让一让"
                    : G != null && G.RideGameplayOn
                        ? "← → 或点左右半屏躲开水洼 · 撞上只晃一下"
                        : "← → 轻轻挪动，风里没有对错";
                DrawString(font, new Vector2(w * 0.5f - 210, h * 0.965f),
                    hint, HorizontalAlignment.Left, -1, 19,
                    new Color(0.95f, 0.93f, 0.86f, 0.55f));
            }
        }

        private void DrawWheel(float x, float y, float size, float spin)
        {
            if (wheelTex == null)
                return;
            DrawSetTransform(new Vector2(x, y), spin, Vector2.One);
            DrawTextureRect(wheelTex, new Rect2(-size * 0.5f, -size * 0.5f, size, size), false, Colors.White);
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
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

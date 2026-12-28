using Godot;
using System.Collections.Generic;

/// <summary>
/// 冷场桌边旁观者：男女主纸笺立绘。
/// v1.48：优先江晚萤/陆洵正式 Live2D；无模型回退 L2 水彩；样例仅 F10。
/// </summary>
public partial class ColdWatchers : Control
{
    public enum Mood
    {
        Soft,
        Smile,
        Laugh,
        Shy,
        Surprise,
        Tense,
        Listen,
    }

    private enum Who { Her, Him }

    private PanelContainer herFrame, himFrame;
    private Live2DPortraitHost herSkel, himSkel;
    private Label herCap, himCap;
    private Mood herMood = Mood.Soft;
    private Mood himMood = Mood.Soft;
    private double surpriseUntil;
    private double laughUntil;

    private static readonly Dictionary<string, Texture2D> Cache = new();

    private const float FrameW = 118f;
    private const float HerH = 176f;
    private const float HimH = 164f;
    private const float SidePad = 26f;
    private const float BottomClear = 118f;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildFrames();
        herSkel?.StartIdle();
        himSkel?.StartIdle();
        ApplyMood(Who.Her, Mood.Soft, true);
        ApplyMood(Who.Him, Mood.Soft, true);
    }

    public override void _Process(double delta)
    {
        if (surpriseUntil > 0)
            surpriseUntil -= delta;
        if (laughUntil > 0)
            laughUntil -= delta;
    }

    public static string VibeWord(float atmosphere, float maxAtmosphere)
    {
        float ratio = maxAtmosphere <= 0 ? 1f : Mathf.Clamp(atmosphere / maxAtmosphere, 0f, 1f);
        if (ratio <= 0.28f) return "有点凉";
        if (ratio <= 0.55f) return "还撑得住";
        if (ratio >= 0.85f) return "还暖着";
        return "桌上暖";
    }

    public static Color VibeColor(float atmosphere, float maxAtmosphere)
    {
        float ratio = maxAtmosphere <= 0 ? 1f : Mathf.Clamp(atmosphere / maxAtmosphere, 0f, 1f);
        if (ratio <= 0.28f) return new Color(0.32f, 0.36f, 0.48f);
        if (ratio <= 0.55f) return new Color(0.48f, 0.36f, 0.22f);
        return new Color(0.55f, 0.25f, 0.2f);
    }

    public void Sync(float atmosphere, float maxAtmosphere, bool interruptActive, bool comboLit, bool justHit)
    {
        float ratio = maxAtmosphere <= 0 ? 1f : Mathf.Clamp(atmosphere / maxAtmosphere, 0f, 1f);

        if (justHit)
            surpriseUntil = 1.35;

        if (comboLit)
            laughUntil = 2.2;

        Mood wantHer;
        Mood wantHim;

        if (interruptActive)
        {
            wantHer = Mood.Listen;
            wantHim = Mood.Soft;
        }
        else if (surpriseUntil > 0 || ratio <= 0.30f)
        {
            wantHer = ratio <= 0.22f ? Mood.Tense : Mood.Surprise;
            wantHim = Mood.Tense;
        }
        else if (laughUntil > 0)
        {
            wantHer = Mood.Laugh;
            wantHim = Mood.Smile;
        }
        else if (ratio >= 0.72f && ratio < 0.88f)
        {
            // 桌上偏暖、未到连携爆点：她侧过一点
            wantHer = Mood.Shy;
            wantHim = Mood.Soft;
        }
        else
        {
            wantHer = Mood.Soft;
            wantHim = Mood.Soft;
        }

        ApplyMood(Who.Her, wantHer, false);
        ApplyMood(Who.Him, wantHim, false);
    }

    public void PulseListen()
    {
        ApplyMood(Who.Her, Mood.Listen, true);
        herSkel?.Pulse(PortraitSkeleton.PulseKind.Listen);
        Punch(herFrame);
    }

    public void PulseCombo()
    {
        laughUntil = 2.4;
        ApplyMood(Who.Her, Mood.Laugh, true);
        ApplyMood(Who.Him, Mood.Smile, true);
        herSkel?.Pulse(PortraitSkeleton.PulseKind.Nod);
        himSkel?.Pulse(PortraitSkeleton.PulseKind.SoftLean);
        Punch(herFrame);
        Punch(himFrame);
    }

    public void PulseHit()
    {
        surpriseUntil = 1.4;
        ApplyMood(Who.Her, Mood.Surprise, true);
        ApplyMood(Who.Him, Mood.Tense, true);
        herSkel?.Pulse(PortraitSkeleton.PulseKind.Flinch);
        himSkel?.Pulse(PortraitSkeleton.PulseKind.Flinch);
        Punch(herFrame, 1.06f);
        Punch(himFrame, 1.06f);
    }

    private void BuildFrames()
    {
        herFrame = MakePaperFrame(out herSkel, out herCap, left: true);
        himFrame = MakePaperFrame(out himSkel, out himCap, left: false);
        AddChild(herFrame);
        AddChild(himFrame);
    }

    private PanelContainer MakePaperFrame(out Live2DPortraitHost skel, out Label cap, bool left)
    {
        float picH = left ? HerH : HimH;
        float frameW = FrameW + 12f;
        float frameH = picH + 28f;
        var size = new Vector2(FrameW, picH);

        var frame = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var style = PaperUi.Panel(PaperUi.Paper, 12, 1, 6);
        style.ShadowColor = new Color(0.12f, 0.06f, 0.02f, 0.20f);
        style.ShadowSize = 6;
        style.ShadowOffset = new Vector2(0, 3);
        style.ContentMarginLeft = style.ContentMarginRight = 6;
        style.ContentMarginTop = 6;
        style.ContentMarginBottom = 4;
        frame.AddThemeStyleboxOverride("panel", style);

        frame.AnchorLeft = left ? 0f : 1f;
        frame.AnchorRight = left ? 0f : 1f;
        frame.AnchorTop = 1f;
        frame.AnchorBottom = 1f;
        if (left)
        {
            frame.OffsetLeft = SidePad;
            frame.OffsetRight = SidePad + frameW;
        }
        else
        {
            frame.OffsetLeft = -(SidePad + frameW);
            frame.OffsetRight = -SidePad;
        }
        frame.OffsetBottom = -BottomClear;
        frame.OffsetTop = -(BottomClear + frameH);
        frame.ZIndex = 2;

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 3);
        frame.AddChild(col);

        skel = new Live2DPortraitHost
        {
            Name = left ? "HerPortrait" : "HimPortrait",
            FaceSign = left ? 1f : -1f,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var who = left ? CharacterLive2D.Who.Jie : CharacterLive2D.Who.Luxun;
        skel.Build(size, CharacterLive2D.ResolveModelPath(who), Live2DPortraitHost.Framing.PaperBust);
        col.AddChild(skel);

        cap = new Label
        {
            Text = left ? "她 · 看着" : "他 · 看着",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        cap.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(12));
        cap.AddThemeColorOverride("font_color", PaperUi.Muted);
        col.AddChild(cap);
        return frame;
    }

    private void ApplyMood(Who who, Mood mood, bool force)
    {
        if (who == Who.Her)
        {
            if (!force && herMood == mood)
                return;
            herMood = mood;
            ApplyPortraitMood(herSkel, mood, her: true);
            herCap.Text = mood switch
            {
                Mood.Listen => "她 · 听着",
                Mood.Laugh => "她 · 先笑了",
                Mood.Surprise => "她 · 一顿",
                Mood.Tense => "她 · 捏了捏杯",
                Mood.Shy => "她 · 侧过一点",
                Mood.Smile => "她 · 松着",
                _ => "她 · 看着",
            };
        }
        else
        {
            if (!force && himMood == mood)
                return;
            himMood = mood;
            ApplyPortraitMood(himSkel, mood, her: false);
            himCap.Text = mood switch
            {
                Mood.Smile or Mood.Laugh => "他 · 松了肩",
                Mood.Tense or Mood.Surprise => "他 · 盯着桌",
                _ => "他 · 看着",
            };
        }
    }

    private void ApplyPortraitMood(Live2DPortraitHost host, Mood mood, bool her)
    {
        if (host == null)
            return;

        if (host.UsingLive2D)
        {
            var who = her ? CharacterLive2D.Who.Jie : CharacterLive2D.Who.Luxun;
            string portraitKey = her
                ? mood switch
                {
                    Mood.Laugh => "jie_laugh",
                    Mood.Smile => "jie_smile",
                    Mood.Shy => "jie_shy",
                    Mood.Listen => "jie_cold_listen",
                    Mood.Surprise => "jie_surprise",
                    Mood.Tense => "jie_surprise",
                    _ => "jie_cold_soft",
                }
                : mood switch
                {
                    Mood.Smile or Mood.Laugh => "luxun_cold_smile",
                    Mood.Tense or Mood.Surprise => "luxun_cold_soft",
                    _ => "luxun_cold_soft",
                };
            CharacterLive2D.ExpressionHints(portraitKey, who, out var pref, out var fb);
            host.SetExpressionHint(pref, fb);

            host.PicModulate = (!her && (mood == Mood.Tense || mood == Mood.Surprise))
                ? new Color(0.88f, 0.86f, 0.92f)
                : Colors.White;
            return;
        }

        host.Texture = Tex(her ? HerPath(mood) : HimPath(mood));
        host.PicModulate = (!her && (mood == Mood.Tense || mood == Mood.Surprise))
            ? new Color(0.88f, 0.86f, 0.92f)
            : Colors.White;
        if (GameSettings.Instance?.ReduceMotion != true)
        {
            host.Modulate = new Color(1, 1, 1, 0.35f);
            var fade = CreateTween();
            fade.TweenProperty(host, "modulate:a", 1f, 0.18f);
            host.PivotOffset = host.Size * 0.5f;
            host.Scale = Vector2.One * 1.04f;
            fade.Parallel().TweenProperty(host, "scale", Vector2.One, 0.26f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
    }

    private static string HerPath(Mood mood) => mood switch
    {
        Mood.Laugh => "res://assets/portraits/jie_laugh.png",
        Mood.Shy or Mood.Listen => "res://assets/portraits/jie_cold_listen.png",
        Mood.Surprise or Mood.Tense => "res://assets/portraits/jie_surprise.png",
        Mood.Smile => "res://assets/portraits/jie_cold_smile.png",
        _ => "res://assets/portraits/jie_cold_soft.png",
    };

    private static string HimPath(Mood mood) => mood switch
    {
        Mood.Smile or Mood.Laugh => "res://assets/portraits/luxun_cold_smile.png",
        _ => "res://assets/portraits/luxun_cold_soft.png",
    };

    private static Texture2D Tex(string path)
    {
        if (Cache.TryGetValue(path, out var t))
            return t;
        t = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        Cache[path] = t;
        return t;
    }

    private void Punch(Control c, float scale = 1.08f)
    {
        if (c == null || !GodotObject.IsInstanceValid(c))
            return;
        if (GameSettings.Instance?.ReduceMotion == true)
            return;
        c.PivotOffset = c.Size * 0.5f;
        c.Scale = Vector2.One * scale;
        var tw = CreateTween();
        tw.TweenProperty(c, "scale", Vector2.One, 0.32f)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }
}

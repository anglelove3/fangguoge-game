using Godot;
using System;

/// <summary>
/// 同框停顿：两个人先不说话。按住几秒，记下这一拍。
/// v1.47：迷你脸走 Live2DPortraitHost（有正式模型则 Live2D，否则 L2 水彩）。
/// </summary>
public partial class SharedFramePause : Control
{
    public event Action Finished;

    private string pauseId = "";
    private string afterLine = "";
    private ProgressBar bar;
    private Label hint;
    private PanelContainer paper;
    private Live2DPortraitHost herSkel;
    private Live2DPortraitHost himSkel;
    private bool holding;
    private bool closed;
    private float held;
    private float breathPhase;
    private const float Need = 2.6f;

    public static void Open(Control host, string pauseId, string title, string body, string afterLine, Action onFinished)
    {
        var gm = GameManager.Instance;
        if (gm?.HasChoice($"shared_pause_{pauseId}") == true)
        {
            onFinished?.Invoke();
            return;
        }

        var panel = new SharedFramePause
        {
            Name = $"SharedPause_{pauseId}",
            pauseId = pauseId,
            afterLine = afterLine ?? "",
        };
        if (onFinished != null)
            panel.Finished += onFinished;
        host.AddChild(panel);
        panel.Build(title, body);
    }

    private void Build(string title, string body)
    {
        ZIndex = 320;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        DialogueManager.Instance?.SetUiSuppressed(true);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.55f }, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        paper = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        paper.OffsetLeft = -440;
        paper.OffsetRight = 440;
        paper.OffsetTop = -250;
        paper.OffsetBottom = 250;
        var style = PaperUi.TravelNote(14);
        style.BgColor = new Color(0.96f, 0.935f, 0.87f, 0.985f);
        style.ContentMarginLeft = 28;
        style.ContentMarginRight = 28;
        style.ContentMarginTop = 22;
        style.ContentMarginBottom = 22;
        style.ShadowSize = 10;
        paper.AddThemeStyleboxOverride("panel", style);
        AddChild(paper);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        paper.AddChild(col);

        col.AddChild(MakeLabel(title, 28, PaperUi.Ink));
        var bodyLabel = MakeLabel(body, 20, PaperUi.InkSoft);
        bodyLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(bodyLabel);

        // C3：桌边两人小头像，完成时点头
        var faces = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        faces.AddThemeConstantOverride("separation", 36);
        col.AddChild(faces);
        herSkel = MakeMiniFace(left: true);
        himSkel = MakeMiniFace(left: false);
        faces.AddChild(herSkel);
        faces.AddChild(himSkel);
        herSkel.StartIdle();
        himSkel.StartIdle();

        hint = MakeLabel("按住屏幕，一起停一会儿。", 18, PaperUi.Muted);
        col.AddChild(hint);

        bar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = Need,
            Value = 0,
            CustomMinimumSize = new Vector2(0, 18),
            ShowPercentage = false,
        };
        PaperUi.StyleProgressBar(bar);
        col.AddChild(bar);

        var hold = new Button
        {
            Text = "按住 · 同框",
            CustomMinimumSize = new Vector2(0, 56),
        };
        PaperUi.StylePrimaryButton(hold, 22);
        hold.ButtonDown += () => { holding = true; hint.Text = "……"; };
        hold.ButtonUp += () =>
        {
            holding = false;
            if (!closed && held < Need)
                hint.Text = "松早了也没关系。再按住一点，或者先走开。";
        };
        col.AddChild(hold);

        var skip = new Button { Text = "先走一步" };
        PaperUi.StyleGhostButton(skip, 18);
        skip.Pressed += () => Close(false);
        col.AddChild(skip);
    }

    private Live2DPortraitHost MakeMiniFace(bool left)
    {
        var size = new Vector2(72, 96);
        var who = left ? CharacterLive2D.Who.Jie : CharacterLive2D.Who.Luxun;
        var skel = new Live2DPortraitHost
        {
            FaceSign = left ? 1f : -1f,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        skel.Build(size, CharacterLive2D.ResolveModelPath(who), Live2DPortraitHost.Framing.MiniStamp);
        if (!skel.UsingLive2D)
        {
            string path = left
                ? "res://assets/portraits/jie_cold_soft.png"
                : "res://assets/portraits/luxun_cold_soft.png";
            if (ResourceLoader.Exists(path))
                skel.Texture = GD.Load<Texture2D>(path);
        }
        return skel;
    }

    public override void _Process(double delta)
    {
        if (closed)
            return;

        // C3：按住时进度条轻微呼吸
        if (holding && GameSettings.Instance?.ReduceMotion != true)
        {
            breathPhase += (float)delta;
            float pulse = 1f + Mathf.Sin(breathPhase * 3.2f) * 0.018f;
            bar.Scale = new Vector2(pulse, 1f);
            bar.PivotOffset = new Vector2(bar.Size.X * 0.5f, bar.Size.Y * 0.5f);
        }
        else
        {
            bar.Scale = Vector2.One;
        }

        if (!holding)
            return;
        held += (float)delta;
        bar.Value = held;
        if (held >= Need)
            Close(true);
    }

    private void Close(bool stayed)
    {
        if (closed)
            return;
        closed = true;
        holding = false;
        DialogueManager.Instance?.SetUiSuppressed(false);

        var gm = GameManager.Instance;
        if (stayed)
        {
            gm?.RecordChoice($"shared_pause_{pauseId}", 1);
            gm?.RecordChoice($"he_note_pause_{pauseId}", 1);
            herSkel?.Pulse(PortraitSkeleton.PulseKind.Nod);
            himSkel?.Pulse(PortraitSkeleton.PulseKind.SoftLean);
            if (!string.IsNullOrEmpty(afterLine))
                DialogueManager.Instance?.ShowMetaToast("同框", afterLine);
            else
                DialogueManager.Instance?.ShowMetaToast("同框", "这一拍，她后来还记得。");

            // 点头看清后再淡出纸笺，避免和 toast 抢眼
            float nodHold = GameSettings.Instance?.ReduceMotion == true ? 0.28f : 0.55f;
            var tw = CreateTween();
            tw.TweenInterval(nodHold);
            tw.TweenProperty(paper, "modulate:a", 0f, 0.22f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
            tw.TweenCallback(Callable.From(() =>
            {
                Finished?.Invoke();
                QueueFree();
            }));
            return;
        }

        gm?.RecordChoice($"shared_pause_{pauseId}", 0);
        Finished?.Invoke();
        QueueFree();
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }
}

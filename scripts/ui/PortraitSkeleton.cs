using Godot;

/// <summary>
/// 旁观者骨骼 L2：Control 伪骨骼（胸 → 肩 → 颈 → 头），静帧贴在头骨上。
/// 真 Live2D（GDCubism + .model3.json）见 docs/Live2D接入说明.md；无模型时走本层。
/// </summary>
public partial class PortraitSkeleton : Control
{
    public enum PulseKind
    {
        None,
        Listen,
        Nod,
        Flinch,
        SoftLean,
    }

    private Control chest;
    private Control shoulder;
    private Control neck;
    private Control head;
    private TextureRect pic;
    private Tween idleTw;
    private Tween pulseTw;

    /// <summary>朝向桌心：她在左=+1，他在右=-1。</summary>
    public float FaceSign { get; set; } = 1f;

    public Texture2D Texture
    {
        get => pic?.Texture;
        set
        {
            if (pic != null)
                pic.Texture = value;
        }
    }

    public Color PicModulate
    {
        get => pic?.Modulate ?? Colors.White;
        set
        {
            if (pic != null)
                pic.Modulate = value;
        }
    }

    public void Build(Vector2 size)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
        CustomMinimumSize = size;
        Size = size;

        foreach (var c in GetChildren())
            c.QueueFree();

        chest = new Control
        {
            Name = "ChestBone",
            MouseFilter = MouseFilterEnum.Ignore,
            Position = Vector2.Zero,
            Size = size,
            PivotOffset = new Vector2(size.X * 0.5f, size.Y * 0.92f),
        };
        AddChild(chest);

        shoulder = new Control
        {
            Name = "ShoulderBone",
            MouseFilter = MouseFilterEnum.Ignore,
            Position = Vector2.Zero,
            Size = size,
            PivotOffset = new Vector2(size.X * 0.5f, size.Y * 0.70f),
        };
        chest.AddChild(shoulder);

        neck = new Control
        {
            Name = "NeckBone",
            MouseFilter = MouseFilterEnum.Ignore,
            Position = Vector2.Zero,
            Size = size,
            PivotOffset = new Vector2(size.X * 0.5f, size.Y * 0.58f),
        };
        shoulder.AddChild(neck);

        head = new Control
        {
            Name = "HeadBone",
            MouseFilter = MouseFilterEnum.Ignore,
            Position = Vector2.Zero,
            Size = size,
            PivotOffset = new Vector2(size.X * 0.5f, size.Y * 0.42f),
        };
        neck.AddChild(head);

        pic = new TextureRect
        {
            Name = "Portrait",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
            Size = size,
            Position = Vector2.Zero,
        };
        head.AddChild(pic);
    }

    public void StartIdle()
    {
        idleTw?.Kill();
        if (chest == null || head == null)
            return;
        if (GameSettings.Instance?.ReduceMotion == true)
        {
            ResetPose();
            return;
        }

        ResetPose();
        idleTw = CreateTween().SetLoops().SetParallel(false);

        // 桌角贴纸：更慢、更轻，肩/颈错开半拍，少「整板在晃」
        const float half = 2.05f;
        idleTw.TweenProperty(chest, "scale", new Vector2(1.006f, 0.994f), half)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        idleTw.Parallel().TweenProperty(shoulder, "rotation_degrees", 0.22f * FaceSign, half)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        idleTw.Parallel().TweenProperty(neck, "rotation_degrees", 0.48f * FaceSign, half)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        idleTw.Parallel().TweenProperty(head, "rotation_degrees", -0.36f * FaceSign, half * 0.92f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);

        idleTw.TweenProperty(chest, "scale", Vector2.One, half)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        idleTw.Parallel().TweenProperty(shoulder, "rotation_degrees", -0.16f * FaceSign, half)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        idleTw.Parallel().TweenProperty(neck, "rotation_degrees", -0.32f * FaceSign, half)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        idleTw.Parallel().TweenProperty(head, "rotation_degrees", 0.28f * FaceSign, half * 0.92f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }

    public void Pulse(PulseKind kind)
    {
        if (chest == null || head == null)
            return;
        if (GameSettings.Instance?.ReduceMotion == true)
            return;

        pulseTw?.Kill();
        idleTw?.Kill();
        ResetPose();

        pulseTw = CreateTween();
        switch (kind)
        {
            case PulseKind.Listen:
                pulseTw.TweenProperty(head, "rotation_degrees", 3.2f * FaceSign, 0.24f)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
                pulseTw.Parallel().TweenProperty(neck, "rotation_degrees", 2.0f * FaceSign, 0.24f);
                pulseTw.Parallel().TweenProperty(shoulder, "rotation_degrees", 1.6f * FaceSign, 0.24f);
                pulseTw.Parallel().TweenProperty(chest, "rotation_degrees", 1.2f * FaceSign, 0.24f);
                pulseTw.TweenProperty(head, "rotation_degrees", 1.8f * FaceSign, 0.5f)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                pulseTw.Parallel().TweenProperty(neck, "rotation_degrees", 0.8f * FaceSign, 0.5f);
                pulseTw.Parallel().TweenProperty(shoulder, "rotation_degrees", 0.6f * FaceSign, 0.5f);
                break;

            case PulseKind.Nod:
                pulseTw.TweenProperty(neck, "rotation_degrees", 2.4f, 0.12f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                pulseTw.Parallel().TweenProperty(head, "rotation_degrees", 4.2f, 0.12f);
                pulseTw.TweenProperty(neck, "rotation_degrees", -0.8f, 0.14f)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                pulseTw.Parallel().TweenProperty(head, "rotation_degrees", -1.4f, 0.14f);
                pulseTw.TweenProperty(neck, "rotation_degrees", 0f, 0.26f)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
                pulseTw.Parallel().TweenProperty(head, "rotation_degrees", 0f, 0.26f);
                break;

            case PulseKind.Flinch:
                pulseTw.TweenProperty(head, "rotation_degrees", -3.5f * FaceSign, 0.08f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                pulseTw.Parallel().TweenProperty(chest, "rotation_degrees", -1.6f * FaceSign, 0.08f);
                pulseTw.Parallel().TweenProperty(chest, "scale", new Vector2(0.99f, 1.01f), 0.08f);
                pulseTw.TweenProperty(head, "rotation_degrees", 0.8f * FaceSign, 0.2f)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
                pulseTw.Parallel().TweenProperty(chest, "rotation_degrees", 0f, 0.2f);
                pulseTw.Parallel().TweenProperty(chest, "scale", Vector2.One, 0.2f);
                break;

            case PulseKind.SoftLean:
                pulseTw.TweenProperty(chest, "rotation_degrees", 1.4f * FaceSign, 0.28f)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
                pulseTw.Parallel().TweenProperty(shoulder, "rotation_degrees", 2.0f * FaceSign, 0.28f);
                pulseTw.Parallel().TweenProperty(neck, "rotation_degrees", 1.1f * FaceSign, 0.28f);
                pulseTw.Parallel().TweenProperty(head, "rotation_degrees", -0.9f * FaceSign, 0.28f);
                pulseTw.TweenInterval(0.3f);
                break;
        }

        pulseTw.TweenCallback(Callable.From(StartIdle));
    }

    private void ResetPose()
    {
        if (chest != null)
        {
            chest.RotationDegrees = 0f;
            chest.Scale = Vector2.One;
        }
        if (shoulder != null)
            shoulder.RotationDegrees = 0f;
        if (neck != null)
            neck.RotationDegrees = 0f;
        if (head != null)
            head.RotationDegrees = 0f;
    }

    public override void _ExitTree()
    {
        idleTw?.Kill();
        pulseTw?.Kill();
        base._ExitTree();
    }
}

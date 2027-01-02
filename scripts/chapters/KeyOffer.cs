using Godot;

/// <summary>
/// 「心之钥匙」（天平章开场的隐藏选择）
///
/// 钥匙从他这边滑上右盘——她那边。落到盘里，右盘轻轻一沉。
/// 停几秒：点一下，钥匙从右盘收回来；不点，她收进包里，钥匙消失，盘子回到原位。
/// 没有提示、没有选项框。
/// </summary>
public partial class KeyOffer : Control
{
    private readonly Vector2 panGlobal;
    private readonly System.Action onLanded;
    private readonly System.Action onLifted;
    private readonly System.Action<bool> onDone;

    private TextureRect keys;
    private Tween motion;
    private float t;
    private bool resolved;
    private bool dipped;

    private const float DecideTime = 5.2f;

    public KeyOffer(Vector2 panGlobal, System.Action onLanded, System.Action onLifted, System.Action<bool> done)
    {
        this.panGlobal = panGlobal;
        this.onLanded = onLanded;
        this.onLifted = onLifted;
        onDone = done;
    }

    private bool overlayLocked;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        string path = "res://assets/art/props/keys_v1.png";
        if (!ResourceLoader.Exists(path))
        {
            Resolve(false);
            return;
        }

        PaperUi.LockPlayOverlay();
        overlayLocked = true;
        AudioManager.Instance?.DuckBgm(-6f, 0.55f);

        var size = GetViewportRect().Size;
        const float targetW = 148f;
        float k = targetW / 749f;
        var keySize = new Vector2(749f, 642f) * k;
        keys = new TextureRect
        {
            Texture = GD.Load<Texture2D>(path),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            Size = keySize,
            PivotOffset = keySize / 2f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            Scale = new Vector2(1.12f, 1.12f),
            Rotation = -0.1f,
        };

        Vector2 rest = GetGlobalTransform().AffineInverse() * panGlobal - keySize * 0.5f + new Vector2(0, 10f);
        Vector2 start = new Vector2(size.X * 0.34f - keySize.X * 0.5f, rest.Y + size.Y * 0.1f);
        keys.Position = start;
        AddChild(keys);

        keys.GuiInput += e =>
        {
            if (resolved)
                return;
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
                Resolve(true);
        };

        bool calm = GameSettings.Instance?.ReduceMotion == true;
        motion = CreateTween();
        if (calm)
        {
            keys.Modulate = Colors.White;
            keys.Position = rest;
            keys.Scale = Vector2.One;
            keys.Rotation = 0f;
            motion.TweenInterval(0.05);
            motion.TweenCallback(Callable.From(Land));
        }
        else
        {
            motion.TweenProperty(keys, "modulate:a", 1f, 0.35);
            motion.Chain().SetParallel(true);
            motion.TweenProperty(keys, "position", rest, 0.9)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
            motion.TweenProperty(keys, "scale", Vector2.One, 0.9);
            motion.TweenProperty(keys, "rotation", 0.05f, 0.9);
            motion.Chain().TweenCallback(Callable.From(Land));
        }
    }

    public override void _Process(double delta)
    {
        t += (float)delta;
        if (resolved || keys == null)
            return;
        if (t >= DecideTime)
            Resolve(false);
    }

    private void Land()
    {
        if (resolved)
            return;
        dipped = true;
        onLanded?.Invoke();
        AudioManager.Instance?.PlaySfx(AudioManager.SfxMetalTap, -12f, 0.04f);
    }

    private void Resolve(bool back)
    {
        if (resolved)
            return;
        resolved = true;
        motion?.Kill();

        if (dipped)
            onLifted?.Invoke();

        bool calm = GameSettings.Instance?.ReduceMotion == true;
        if (keys != null)
        {
            AudioManager.Instance?.PlaySfx(AudioManager.SfxMetalTap, -14f, 0.05f);
            if (calm)
            {
                keys.Modulate = new Color(1, 1, 1, 0);
            }
            else
            {
                var away = keys.Position + (back ? new Vector2(-170f, 240f) : new Vector2(48f, -90f));
                var tw = CreateTween();
                tw.SetParallel(true);
                tw.TweenProperty(keys, "position", away, 0.6)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
                tw.TweenProperty(keys, "scale", back ? new Vector2(0.35f, 0.35f) : new Vector2(0.8f, 0.8f), 0.6);
                tw.TweenProperty(keys, "modulate:a", 0f, 0.6);
            }
        }

        var timer = GetTree().CreateTimer(calm ? 0.2 : 0.65);
        timer.Timeout += () =>
        {
            ReleaseOverlay();
            var cb = onDone;
            QueueFree();
            cb?.Invoke(back);
        };
    }

    public override void _ExitTree()
    {
        ReleaseOverlay();
    }

    private void ReleaseOverlay()
    {
        if (!overlayLocked)
            return;
        overlayLocked = false;
        PaperUi.UnlockPlayOverlay();
        AudioManager.Instance?.RestoreBgm(0.8f);
    }
}

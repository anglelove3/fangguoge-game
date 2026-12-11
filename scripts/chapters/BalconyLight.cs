using Godot;

/// <summary>
/// 从星月广场走回宿舍之后：他站在阳台，背对镜头，把烟点着。
/// 火苗自己跳，烟往上走。点一下，或者等它放完，就进房间。
/// </summary>
public partial class BalconyLight : Control
{
    private readonly System.Action onDone;
    private TextureRect art;
    private float t;
    private bool closing;
    private bool finished;

    public BalconyLight(System.Action onDone)
    {
        this.onDone = onDone;
    }

    private bool overlayLocked;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        PaperUi.LockPlayOverlay();
        overlayLocked = true;
        art = new TextureRect
        {
            Texture = GD.Load<Texture2D>("res://assets/art/backgrounds/balcony_smoke_v2.jpg"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        art.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(art);
    }

    public override void _ExitTree()
    {
        if (!overlayLocked)
            return;
        overlayLocked = false;
        PaperUi.UnlockPlayOverlay();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (closing)
            return;
        if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            closing = true;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return; // 性能门控：隐藏时不推进、不重绘
        t += (float)delta;
        if (!closing && t > 6.2f)
            closing = true;

        if (closing && art != null)
        {
            float a = Mathf.MoveToward(art.Modulate.A, 0f, (float)delta * 1.8f);
            art.Modulate = new Color(1, 1, 1, a);
            if (a <= 0.02f && !finished)
            {
                finished = true;
                if (overlayLocked)
                {
                    overlayLocked = false;
                    PaperUi.UnlockPlayOverlay();
                }
                var cb = onDone;
                QueueFree();
                cb?.Invoke();
                return;
            }
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        var size = GetViewportRect().Size;
        var flame = new Vector2(size.X * 0.437f, size.Y * 0.364f);
        float flick = 0.7f + 0.3f * Mathf.Sin(t * 16f);
        float fade = art?.Modulate.A ?? 1f;
        DrawCircle(flame, 11f * flick, new Color(1f, 0.62f, 0.28f, 0.28f * fade));
        DrawCircle(flame, 3.5f, new Color(1f, 0.92f, 0.7f, 0.9f * fade));

        for (int i = 0; i < 5; i++)
        {
            float age = (t * 0.28f + i * 0.2f) % 1f;
            var p = flame + new Vector2(Mathf.Sin(t * 1.4f + i) * 10f, -age * 78f);
            DrawCircle(p, 5f + age * 12f, new Color(0.9f, 0.9f, 0.92f, (1f - age) * 0.2f * fade));
        }
    }
}

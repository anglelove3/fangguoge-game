using Godot;

/// <summary>
/// 第二章《一千公里》——在窗玻璃上把两座城连起来。
///
/// 玻璃先哈上一层雾，两头亮出「江左·临浦」和「南泽·浣溪」。
/// 玩家从这头按住拖到那头，雾上只留下一条弧线；没拖到就收回。
/// 拖到之后，一颗光点沿线走过去，整段再淡出。
/// 只有按在起点上的拖动才吃掉鼠标，对白和宿舍热点照常能点。
/// </summary>
public partial class WindowFog : Control
{
    private float t;
    private float lineP;
    private float afterT = -1f;
    private bool dragging;
    private bool retracting;
    private bool finished;

    private const float FogIn = 1.1f;
    private const float StarWalk = 1.4f;
    private const float HoldEnd = 1.0f;
    private const float FadeOut = 0.8f;
    private const string NameHere = "江左·临浦";
    private const string NameThere = "南泽·浣溪";

    // 落在阳台门的玻璃上，不压到左边床的手机，也不把地名贴到右边架子上。
    private static readonly Vector2 From = new(0.35f, 0.50f);
    private static readonly Vector2 To = new(0.44f, 0.26f);

    private Font drawFont;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        ChapterObjectives.SetBeat(2, "按住这座城，拖到另一座");
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return; // 性能门控：隐藏时不推进、不重绘
        bool calm = GameSettings.Instance?.ReduceMotion == true;
        float dt = (float)delta * (calm ? 1.55f : 1f);
        t += dt;

        if (retracting)
        {
            lineP = Mathf.MoveToward(lineP, 0f, dt * 1.6f);
            if (lineP <= 0f)
                retracting = false;
        }

        if (afterT >= 0f)
        {
            afterT += dt;
            float need = calm ? StarWalk * 0.55f + HoldEnd * 0.4f + FadeOut * 0.55f : StarWalk + HoldEnd + FadeOut;
            if (afterT >= need && !finished)
            {
                finished = true;
                QueueFree();
                return;
            }
        }

        QueueRedraw();
    }

    public override void _Input(InputEvent @event)
    {
        if (finished || afterT >= 0f || t < FogIn * 0.85f)
            return;

        var size = GetViewportRect().Size;
        var a = OnGlass(From, size);
        var b = OnGlass(To, size);
        float radius = HandleRadius(size);

        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.Pressed)
            {
                if (mb.Position.DistanceTo(a) <= radius)
                {
                    dragging = true;
                    retracting = false;
                    lineP = 0.04f;
                    GetViewport().SetInputAsHandled();
                }
            }
            else if (dragging)
            {
                dragging = false;
                if (Reached(a, b, mb.Position, radius))
                    FinishLink();
                else
                    retracting = true;
                GetViewport().SetInputAsHandled();
            }
        }
        else if (@event is InputEventMouseMotion mm && dragging)
        {
            float along = Along(a, b, mm.Position, radius);
            if (along >= 0f)
                lineP = along;
            if (Reached(a, b, mm.Position, radius))
            {
                dragging = false;
                FinishLink();
            }
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Draw()
    {
        var size = GetViewportRect().Size;
        var a = OnGlass(From, size);
        var b = OnGlass(To, size);
        var ctrl = new Vector2((a.X + b.X) * 0.5f, Mathf.Min(a.Y, b.Y) - size.Y * 0.05f);
        float fade = FadeAlpha();
        if (fade <= 0f)
            return;

        float fog = Mathf.Clamp(t / FogIn, 0f, 1f) * fade;
        if (fog > 0f)
            DrawFog(size, fog);

        bool waiting = afterT < 0f && t >= FogIn * 0.85f;
        if (waiting || lineP > 0f || afterT >= 0f)
        {
            DrawHandle(a, waiting && !dragging, fade);
            DrawHandle(b, false, fade * (lineP > 0.45f ? 1f : 0.55f));
        }

        if (lineP > 0f)
            DrawArcLine(a, ctrl, b, lineP, fade, dragging);

        if (t >= FogIn * 0.85f)
        {
            DrawName(size, a, NameHere, fade, below: true);
            DrawName(size, b, NameThere, fade, below: false);
            if (waiting && !dragging && lineP < 0.05f)
                DrawHint(size, a, fade);
        }

        if (afterT >= 0f && afterT < StarWalk)
        {
            float starP = afterT / StarWalk;
            var pos = Bezier(a, ctrl, b, starP);
            float tw = 0.75f + 0.25f * Mathf.Sin(t * 9f);
            DrawCircle(pos, 6f, new Color(1f, 0.97f, 0.86f, 0.95f * tw * fade));
            DrawArc(pos, 13f, 0f, Mathf.Tau, 24, new Color(1f, 0.95f, 0.8f, 0.5f * tw * fade), 2f);
        }
    }

    private void FinishLink()
    {
        lineP = 1f;
        retracting = false;
        afterT = 0f;
        ChapterObjectives.Complete(2, "fog");
        ChapterObjectives.ClearBeatOverride();
    }

    private float FadeAlpha()
    {
        if (afterT < 0f)
            return 1f;
        float start = StarWalk + HoldEnd;
        if (afterT <= start)
            return 1f;
        return 1f - Mathf.Clamp((afterT - start) / FadeOut, 0f, 1f);
    }

    private void DrawFog(Vector2 size, float fog)
    {
        var rng = new RandomNumberGenerator { Seed = 20261015 };
        for (int i = 0; i < 18; i++)
        {
            float fx = (0.28f + rng.Randf() * 0.24f) * size.X;
            float fy = (0.16f + rng.Randf() * 0.46f) * size.Y;
            float fr = (28f + rng.Randf() * 54f) * size.Y / 1080f;
            // 时光机深色底上雾圈要够亮；章内玻璃上也仍像哈气
            float fa = fog * 0.34f * (0.55f + rng.Randf() * 0.45f);
            DrawCircle(new Vector2(fx, fy), fr, new Color(0.94f, 0.97f, 1f, fa));
        }
    }

    private void DrawHandle(Vector2 pos, bool pulse, float fade)
    {
        float tw = pulse ? 0.65f + 0.35f * Mathf.Sin(t * 4.5f) : 0.8f;
        DrawCircle(pos, 16f, new Color(1f, 0.96f, 0.86f, 0.16f * tw * fade));
        DrawArc(pos, 11f, 0f, Mathf.Tau, 24, new Color(1f, 0.97f, 0.88f, 0.75f * tw * fade), 1.6f);
        DrawCircle(pos, 3.5f, new Color(1f, 0.98f, 0.92f, 0.95f * fade));
    }

    private void DrawArcLine(Vector2 a, Vector2 ctrl, Vector2 b, float amount, float fade, bool showFinger)
    {
        var pts = new System.Collections.Generic.List<Vector2>();
        const int steps = 36;
        for (int i = 0; i <= steps; i++)
        {
            float u = i / (float)steps;
            if (u > amount)
                break;
            pts.Add(Bezier(a, ctrl, b, u));
        }
        if (pts.Count < 2)
            return;

        DrawPolyline(pts.ToArray(), new Color(0.05f, 0.05f, 0.10f, 0.28f * fade), 18f);
        DrawPolyline(pts.ToArray(), new Color(1f, 0.95f, 0.82f, 0.45f * fade), 5f);
        DrawPolyline(pts.ToArray(), new Color(1f, 0.99f, 0.92f, 0.9f * fade), 2.2f);
        if (showFinger)
            DrawCircle(pts[^1], 6f, new Color(1f, 0.98f, 0.9f, 0.95f * fade));
    }

    private void DrawName(Vector2 size, Vector2 anchor, string text, float fade, bool below)
    {
        drawFont ??= GetThemeDefaultFont();
        var sz = drawFont.GetStringSize(text, HorizontalAlignment.Left, -1, 28);
        var pos = new Vector2(
            Mathf.Clamp(anchor.X - sz.X * 0.5f, 16f, size.X - sz.X - 16f),
            anchor.Y + (below ? 28f : -sz.Y - 18f));
        DrawString(drawFont, pos + new Vector2(1, 1), text, HorizontalAlignment.Left, -1, 28, new Color(0, 0, 0, 0.45f * fade));
        DrawString(drawFont, pos, text, HorizontalAlignment.Left, -1, 28, new Color(1f, 0.97f, 0.9f, 0.95f * fade));
    }

    private void DrawHint(Vector2 size, Vector2 anchor, float fade)
    {
        drawFont ??= GetThemeDefaultFont();
        // 停顿越久字越大、越醒目（G3：不会玩才加强，不会一上来吵）
        float idleBoost = Mathf.Clamp((t - FogIn * 0.85f - 4.5f) / 3.5f, 0f, 1f);
        int fontSize = 20 + (int)(6 * idleBoost);
        string hint = idleBoost > 0.55f ? "▼ 按住这边，拖到另一座城" : "按住，拖到另一座城";
        float alpha = (0.7f + 0.25f * idleBoost) * fade;
        var sz = drawFont.GetStringSize(hint, HorizontalAlignment.Left, -1, fontSize);
        var pos = new Vector2(
            Mathf.Clamp(anchor.X - sz.X * 0.5f, 16f, size.X - sz.X - 16f),
            anchor.Y + 62f);
        DrawString(drawFont, pos, hint, HorizontalAlignment.Left, -1, fontSize, new Color(1f, 0.96f, 0.88f, alpha));
    }

    private static bool Reached(Vector2 a, Vector2 b, Vector2 mouse, float radius)
    {
        if (mouse.DistanceTo(b) <= radius * 1.2f)
            return true;
        float along = Along(a, b, mouse, radius);
        return along >= 0.92f && mouse.DistanceTo(b) <= radius * 1.8f;
    }

    /// <summary>手指还在弧线走廊里时，返回 0 到 1；偏得太远就返回 -1，线停在原地。</summary>
    private static float Along(Vector2 a, Vector2 b, Vector2 mouse, float radius)
    {
        var ab = b - a;
        float span = ab.Length();
        if (span < 1f)
            return 0f;
        var dir = ab / span;
        float along = Mathf.Clamp((mouse - a).Dot(dir) / span, 0f, 1f);
        float perp = Mathf.Abs((mouse - a).Cross(dir));
        if (perp > radius * 2.6f && mouse.DistanceTo(b) > radius * 1.8f)
            return -1f;
        if (mouse.DistanceTo(b) <= radius * 1.2f)
            return 1f;
        return along;
    }

    private static float HandleRadius(Vector2 size) => Mathf.Max(34f, size.Y * 0.05f);

    private static Vector2 OnGlass(Vector2 fraction, Vector2 size) =>
        new(fraction.X * size.X, fraction.Y * size.Y);

    private static Vector2 Bezier(Vector2 a, Vector2 c, Vector2 b, float u) =>
        (1 - u) * (1 - u) * a + 2 * (1 - u) * u * c + u * u * b;
}

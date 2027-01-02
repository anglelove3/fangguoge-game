using Godot;

/// <summary>
/// 场景季节天气氛围层：程序绘制，不依赖外部贴图。
/// 颜色贴近手绘赭石水彩，只铺一层很淡的雨丝、落叶、尘埃或雾光。
/// 不接收点击；玩家可在手机天气卡里关掉。
/// </summary>
public partial class WeatherAtmosphereOverlay : Control
{
    public int ChapterIndex { get; set; }

    private float t;
    private string preset = "ClearDusk";

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ApplyPreset();
        SeasonalWeatherData.AtmosphereChanged += OnAtmosphereChanged;
        RefreshVisibility();
    }

    public override void _ExitTree()
    {
        SeasonalWeatherData.AtmosphereChanged -= OnAtmosphereChanged;
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        if (GameSettings.Instance?.ReduceMotion != true)
            t += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Visible)
            return;

        Vector2 size = Size;
        if (size.X < 8f || size.Y < 8f)
            size = GetViewportRect().Size;

        switch (preset)
        {
            case "LightRain":
                DrawLightRain(size);
                break;
            case "SummerNight":
                DrawSummerNight(size);
                break;
            case "AutumnLeaves":
                DrawAutumnLeaves(size);
                break;
            case "WinterMist":
                DrawWinterMist(size);
                break;
            default:
                DrawClearDusk(size);
                break;
        }
    }

    private void OnAtmosphereChanged()
    {
        RefreshVisibility();
        QueueRedraw();
    }

    private void ApplyPreset()
    {
        preset = SeasonalWeatherData.ForChapter(ChapterIndex)?.Preset ?? "ClearDusk";
        if (string.IsNullOrEmpty(preset))
            preset = "ClearDusk";
    }

    private void RefreshVisibility()
    {
        Visible = SeasonalWeatherData.AtmosphereOn;
    }

    private void DrawLightRain(Vector2 size)
    {
        // 窗沿薄雾
        DrawRect(new Rect2(0, 0, 56, size.Y), new Color(0.78f, 0.82f, 0.86f, 0.10f));
        DrawRect(new Rect2(size.X - 56, 0, 56, size.Y), new Color(0.78f, 0.82f, 0.86f, 0.10f));
        DrawRect(new Rect2(0, 0, size.X, 36), new Color(0.74f, 0.78f, 0.82f, 0.08f));

        var lineCol = new Color(0.84f, 0.88f, 0.92f, 0.28f);
        for (int i = 0; i < 72; i++)
        {
            float seed = i * 41.3f;
            float x = (seed * 2.7f + t * 70f) % (size.X + 180f) - 90f;
            float y = (seed * 6.1f + t * 210f) % (size.Y + 100f) - 50f;
            DrawLine(new Vector2(x, y), new Vector2(x - 11f, y + 26f), lineCol, 1.35f);
        }

        // 窗上几颗慢滑的水珠，雨夜室内也能看出来
        for (int i = 0; i < 14; i++)
        {
            float seed = i * 73.1f;
            float x = 28f + (seed * 11.7f) % (size.X - 56f);
            float y = (seed * 5.3f + t * (8f + i % 3 * 3f)) % (size.Y + 20f) - 10f;
            DrawCircle(new Vector2(x, y), 2.2f + i % 3 * 0.6f, new Color(0.88f, 0.92f, 0.96f, 0.22f));
        }
    }

    private void DrawSummerNight(Vector2 size)
    {
        DrawRect(new Rect2(Vector2.Zero, size), new Color(0.72f, 0.48f, 0.22f, 0.06f));
        DrawCircle(new Vector2(size.X * 0.78f, size.Y * 0.18f), 160f, new Color(0.96f, 0.78f, 0.42f, 0.07f));

        for (int i = 0; i < 18; i++)
        {
            float seed = i * 53.9f;
            float x = (seed * 4.2f + Mathf.Sin(t * 0.35f + i) * 28f + size.X) % size.X;
            float y = (seed * 2.8f + t * 12f + Mathf.Cos(t * 0.28f + i) * 16f) % size.Y;
            float glow = 0.10f + 0.08f * (0.5f + 0.5f * Mathf.Sin(t * 1.4f + i));
            DrawCircle(new Vector2(x, y), 2.4f, new Color(0.98f, 0.86f, 0.48f, glow + 0.06f));
        }
    }

    private void DrawAutumnLeaves(Vector2 size)
    {
        for (int i = 0; i < 11; i++)
        {
            float seed = i * 67.1f;
            float x = (seed * 5.4f + t * (18f + i % 3 * 6f) + Mathf.Sin(t * 0.6f + i) * 36f) % (size.X + 40f) - 20f;
            float y = (seed * 3.3f + t * (22f + i % 4 * 5f)) % (size.Y + 50f) - 25f;
            float tilt = t * 0.7f + i;
            Color leaf = i % 2 == 0
                ? new Color(0.72f, 0.48f, 0.26f, 0.34f)
                : new Color(0.62f, 0.38f, 0.20f, 0.28f);
            DrawLeaf(new Vector2(x, y), 7f + i % 3, tilt, leaf);
        }
    }

    private void DrawWinterMist(Vector2 size)
    {
        // 冷夜暗角
        DrawRect(new Rect2(0, 0, size.X, 70), new Color(0.18f, 0.22f, 0.30f, 0.10f));
        DrawRect(new Rect2(0, size.Y - 80, size.X, 80), new Color(0.16f, 0.18f, 0.24f, 0.12f));
        DrawRect(new Rect2(0, 0, 80, size.Y), new Color(0.16f, 0.20f, 0.28f, 0.08f));
        DrawRect(new Rect2(size.X - 80, 0, 80, size.Y), new Color(0.16f, 0.20f, 0.28f, 0.08f));

        // 暖街灯晕
        Vector2 lamp = new(size.X * 0.16f, size.Y * 0.22f);
        DrawCircle(lamp, 120f, new Color(0.96f, 0.78f, 0.46f, 0.12f));
        DrawCircle(lamp, 54f, new Color(0.98f, 0.86f, 0.58f, 0.14f));

        DrawRect(new Rect2(Vector2.Zero, size), new Color(0.70f, 0.74f, 0.78f, 0.08f));
    }

    private void DrawClearDusk(Vector2 size)
    {
        DrawRect(new Rect2(Vector2.Zero, size), new Color(0.86f, 0.64f, 0.32f, 0.045f));
        for (int i = 0; i < 22; i++)
        {
            float seed = i * 29.7f;
            float x = (seed * 6.5f + t * 8f + Mathf.Sin(t * 0.4f + i) * 10f) % size.X;
            float y = (seed * 4.1f + Mathf.Cos(t * 0.33f + i) * 14f + size.Y) % size.Y;
            DrawCircle(new Vector2(x, y), 1.7f, new Color(0.96f, 0.86f, 0.62f, 0.24f));
        }
    }

    private void DrawLeaf(Vector2 center, float radius, float tilt, Color color)
    {
        Vector2[] pts = new Vector2[6];
        for (int i = 0; i < 6; i++)
        {
            float a = tilt + i * Mathf.Tau / 6f;
            float r = i % 2 == 0 ? radius : radius * 0.45f;
            pts[i] = center + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r * 0.62f);
        }
        DrawColoredPolygon(pts, color);
    }
}

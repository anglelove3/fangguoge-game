using Godot;

/// <summary>
/// 留声机（主菜单）：把一路上听过的 BGM 摆出来逐个试听。
/// 点哪首放哪首，进了章节剧情会自己接管——这里只是让你在菜单里坐一会儿。
/// </summary>
public static class Jukebox
{
    private static readonly (string Path, string Name, string Note)[] Tracks =
    {
        (AudioManager.BgmGym1, "Gymnopédie No.1", "序章 · 天亮之前"),
        (AudioManager.BgmGym2, "Gymnopédie No.2", "天平 · 夜里的话"),
        (AudioManager.BgmGym3, "Gymnopédie No.3", "手滑 · 最静的深夜"),
        (AudioManager.BgmSadTrio, "Sad Trio", "天平之后 · 沉下来的那阵"),
        (AudioManager.BgmHeartbreaking, "Heartbreaking", "凌晨 · 说不出口"),
        (AudioManager.BgmPianoBetween, "Piano Between", "放过自己 · 碰杯之后"),
        (AudioManager.BgmRoad, "Carefree · 公路", "向南 · 389 公里"),
        (AudioManager.BgmWarm, "温暖变奏", "想起来的都是好天"),
        (AudioManager.BgmRelease, "释然变奏", "南风天 · 放下了"),
    };

    public static void Show(Control host)
    {
        // 已经开着就不叠第二层
        if (host.GetNodeOrNull<Control>("JukeboxLayer") != null)
            return;

        var layer = new Control { Name = "JukeboxLayer", MouseFilter = Control.MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(layer);

        var dim = new ColorRect { Color = new Color(0.03f, 0.03f, 0.05f, 0.66f), MouseFilter = Control.MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
                layer.QueueFree();
        };

        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.11f, 0.14f, 0.97f),
            BorderColor = new Color(0.90f, 0.80f, 0.55f, 0.5f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            ContentMarginLeft = 30, ContentMarginRight = 30,
            ContentMarginTop = 24, ContentMarginBottom = 24,
        };
        style.SetCornerRadiusAll(14);
        panel.AddThemeStyleboxOverride("panel", style);
        panel.AnchorLeft = 0.5f; panel.AnchorRight = 0.5f;
        panel.AnchorTop = 0.5f; panel.AnchorBottom = 0.5f;
        panel.OffsetLeft = -430; panel.OffsetRight = 430;
        panel.OffsetTop = -400; panel.OffsetBottom = 400;
        layer.AddChild(panel);

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        panel.AddChild(col);

        var title = new Label
        {
            Text = "留声机 · 这一路的旋律",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        title.AddThemeFontSizeOverride("font_size", 28);
        title.AddThemeColorOverride("font_color", new Color(0.95f, 0.88f, 0.68f));
        col.AddChild(title);

        var hint = new Label
        {
            Text = "点哪首放哪首。进了章节，剧情会把音乐接走。",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        hint.AddThemeFontSizeOverride("font_size", 18);
        hint.AddThemeColorOverride("font_color", new Color(0.6f, 0.62f, 0.68f, 0.9f));
        col.AddChild(hint);

        var scroll = new ScrollContainer { MouseFilter = Control.MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(0, 520) };
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        col.AddChild(scroll);
        var rowsBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rowsBox.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(rowsBox);

        // 曲目行：点中就播，高亮当前在放的
        System.Action rebuild = null;
        rebuild = () =>
        {
            foreach (var child in rowsBox.GetChildren())
                child.QueueFree();
            string now = AudioManager.Instance?.CurrentBgmPath ?? "";
            for (int ti = 0; ti < Tracks.Length; ti++)
            {
                var (path, name, note) = Tracks[ti];
                bool playing = now == path;
                var btn = new Button
                {
                    Text = playing ? $"♪ {name} —— {note}（正在播放）" : $"{name} —— {note}",
                    FocusMode = Control.FocusModeEnum.None,
                    MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                    Alignment = HorizontalAlignment.Left,
                };
                btn.AddThemeFontSizeOverride("font_size", 21);
                btn.AddThemeColorOverride("font_color", playing
                    ? new Color(0.98f, 0.88f, 0.60f)
                    : new Color(0.88f, 0.86f, 0.80f));
                var sb = new StyleBoxFlat { BgColor = playing ? new Color(0.90f, 0.80f, 0.55f, 0.16f) : new Color(1, 1, 1, 0.05f) };
                sb.SetCornerRadiusAll(8);
                btn.AddThemeStyleboxOverride("normal", sb);
                btn.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = new Color(0.90f, 0.80f, 0.55f, 0.18f) });
                btn.AddThemeStyleboxOverride("pressed", sb);
                btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
                string captured = path;
                int capturedIndex = ti;
                btn.Pressed += () =>
                {
                    AudioManager.Instance?.PlayBgm(captured, -14f, 1.2f);
                    // 「都听一遍」：点过哪一首，记上一笔
                    var gm = GameManager.Instance;
                    if (gm != null && !gm.HasChoice($"jukebox_heard_{capturedIndex}"))
                    {
                        gm.RecordChoice($"jukebox_heard_{capturedIndex}", 1);
                        Achievements.Check(gm);
                    }
                    // 等新曲真正起来（交叉淡变要点时间）再刷新高亮
                    var timer = host.GetTree().CreateTimer(1.35);
                    timer.Timeout += () => { if (GodotObject.IsInstanceValid(rowsBox)) rebuild(); };
                };
                rowsBox.AddChild(btn);
            }
        };
        rebuild();

        var close = new Button
        {
            Text = "合上",
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        close.AddThemeFontSizeOverride("font_size", 20);
        close.AddThemeColorOverride("font_color", new Color(0.45f, 0.34f, 0.22f));
        var closeSb = new StyleBoxFlat { BgColor = new Color(0.93f, 0.88f, 0.74f) };
        closeSb.SetCornerRadiusAll(10);
        close.AddThemeStyleboxOverride("normal", closeSb);
        close.AddThemeStyleboxOverride("hover", closeSb);
        close.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        close.Pressed += () => layer.QueueFree();
        col.AddChild(close);
    }
}

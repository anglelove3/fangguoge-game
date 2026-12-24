using Godot;

/// <summary>
/// 留声机（主菜单）：把一路上听过的 BGM 摆出来逐个试听。
/// 点哪首放哪首，进了章节剧情会自己接管——这里只是让你在菜单里坐一会儿。
/// </summary>
public static class Jukebox
{
    private static readonly (string Path, string Name, string Note)[] Tracks =
    {
        (AudioManager.BgmExTheme, "前女友 · 主打", "回忆里那个人"),
        (AudioManager.BgmExDark, "前女友 · 暗版", "撕裂的深夜"),
        (AudioManager.BgmSunTheme, "现女友 · 小太阳", "Happy Alley / CC BY · 成曲覆盖同路径即可"),
        (AudioManager.BgmSunDate, "现女友 · 约会近", "只有两个人"),
        (AudioManager.BgmSunTravel, "现女友 · 旅行开阔", "一起出门"),
        (AudioManager.BgmCombat, "冷场气氛", "桌上那一局"),
        (AudioManager.BgmGym1, "Gymnopédie No.1", "菜单 · 极轻回声"),
        (AudioManager.BgmGym2, "Gymnopédie No.2", "球房 · 理性冷静"),
        (AudioManager.BgmGym3, "Gymnopédie No.3", "夜里 · 更轻的回声"),
    };

    public static int TrackCount => Tracks.Length;

    public static void Show(Control host)
    {
        // 已经开着就不叠第二层
        if (host.GetNodeOrNull<Control>("JukeboxLayer") != null)
            return;

        var layer = new Control { Name = "JukeboxLayer", MouseFilter = Control.MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(layer);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.66f }, MouseFilter = Control.MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
                layer.QueueFree();
        };

        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", PaperUi.Drawer());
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
        title.AddThemeColorOverride("font_color", PaperUi.Ink);
        col.AddChild(title);

        var hint = new Label
        {
            Text = "点哪首放哪首。进了章节，剧情会把音乐接走。",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        hint.AddThemeFontSizeOverride("font_size", 18);
        hint.AddThemeColorOverride("font_color", PaperUi.Muted);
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
                PaperUi.StyleDrawerRow(btn, 21, playing);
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

        var close = new Button { Text = "合上" };
        PaperUi.StylePrimaryButton(close, 20);
        close.Pressed += () => layer.QueueFree();
        col.AddChild(close);
    }
}

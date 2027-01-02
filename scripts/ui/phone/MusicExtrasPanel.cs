using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 音乐 App 附加层：受潮卡带修理台、修好后的内页，以及「一起听」状态条。
/// 由 MusicAppPage 挂上，自己不播歌。
/// </summary>
public partial class MusicExtrasPanel : Control
{
    public event Action CassetteRepaired;
    public event Action<string> ToastRequested;
    public event Action ListenToggled;

    private static readonly Color TapeBrown = new(0.42f, 0.28f, 0.18f);
    private static readonly Color Cream = new(0.96f, 0.93f, 0.86f);
    private static readonly Color Ink = new(0.18f, 0.14f, 0.12f);
    private static readonly Color SoftInk = new(0.42f, 0.36f, 0.32f);

    private Control repairLayer;
    private TapeDeckView deck;
    private Label windStatus;
    private Label blowStatus;
    private Label speedStatus;
    private HSlider speedSlider;
    private int windCount;
    private bool blown;
    private float holdTimer;
    private bool repairOpen;

    private Control linerLayer;
    private Label linerBody;

    private PanelContainer listenBar;
    private Label listenStatus;
    private VBoxContainer commentBox;
    private Button listenToggle;
    private bool listenOn;
    private string listenTitle = "";

    public bool RepairOpen => repairOpen;
    public bool LinerOpen => linerLayer != null && linerLayer.Visible;
    public bool ListenOn => listenOn;
    public string ListenTitle => listenTitle;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildRepair();
        BuildLiner();
        BuildListenBar();
        BuildComments();
    }

    public override void _Process(double delta)
    {
        if (!repairOpen || deck == null)
            return;
        deck.Spinning = windCount > 0 || SpeedInZone();
        deck.Moisture = blown ? 0.15f : 0.85f;
        if (SpeedInZone() && windCount >= NeedWind() && blown)
        {
            holdTimer += (float)delta;
            if (holdTimer >= MusicExtras.Data.Cassette.HoldSeconds)
                FinishRepair();
        }
        else
        {
            holdTimer = 0f;
        }
        RefreshRepairStatus();
    }

    public void OpenRepair()
    {
        if (MusicExtras.CassetteRepaired)
            return;
        windCount = 0;
        blown = false;
        holdTimer = 0f;
        if (speedSlider != null)
            speedSlider.Value = 0.18;
        repairOpen = true;
        repairLayer.Visible = true;
        repairLayer.Modulate = new Color(1, 1, 1, 0);
        CreateTween().TweenProperty(repairLayer, "modulate:a", 1f, 0.16);
        RefreshRepairStatus();
    }

    public bool TryCloseOverlay()
    {
        if (linerLayer != null && linerLayer.Visible)
        {
            linerLayer.Visible = false;
            return true;
        }
        if (repairOpen)
        {
            CloseRepair();
            return true;
        }
        return false;
    }

    public void ShowLinerNotes()
    {
        if (linerLayer == null)
            return;
        var cassette = MusicExtras.Data.Cassette;
        int chapter = GameManager.Instance?.StoryChapter ?? 0;
        string jie = MusicExtras.ListenTogetherOpen(chapter)
            ? cassette.LinerJie
            : cassette.LinerJieLocked;
        linerBody.Text = cassette.LinerProtagonist + "\n\n" + jie;
        linerLayer.Visible = true;
        linerLayer.Modulate = new Color(1, 1, 1, 0);
        CreateTween().TweenProperty(linerLayer, "modulate:a", 1f, 0.16);
    }

    public void BindListenToggle(Button button)
    {
        listenToggle = button;
        RefreshToggleLabel();
    }

    public void ToggleListen(PhoneData.SongEntry song, bool songPlayable)
    {
        var copy = MusicExtras.Data.ListenTogether;
        int chapter = GameManager.Instance?.StoryChapter ?? 0;
        if (!MusicExtras.ListenTogetherOpen(chapter))
        {
            ToastRequested?.Invoke(copy.NeedMeet);
            return;
        }
        if (!songPlayable || song == null)
        {
            ToastRequested?.Invoke(copy.NeedSong);
            return;
        }
        if (listenOn && listenTitle == song.Title)
        {
            StopListen();
            return;
        }
        StartListen(song.Title);
    }

    public void SyncListenSong(PhoneData.SongEntry song, bool songPlayable)
    {
        if (!listenOn)
            return;
        if (!songPlayable || song == null)
        {
            StopListen();
            return;
        }
        if (listenTitle != song.Title)
            StartListen(song.Title);
    }

    public void TickListenClock(float seconds)
    {
        if (!listenOn || listenStatus == null)
            return;
        listenStatus.Text = MusicExtras.Data.ListenTogether.StatusPrefix + " · " + FormatTime(seconds);
    }

    public void StopListen()
    {
        listenOn = false;
        listenTitle = "";
        if (listenBar != null)
            listenBar.Visible = false;
        if (commentBox != null)
            commentBox.Visible = false;
        RefreshToggleLabel();
        ListenToggled?.Invoke();
    }

    private void StartListen(string title)
    {
        listenOn = true;
        listenTitle = title ?? "";
        MusicExtras.MarkListenedTogether(listenTitle);
        GameManager.Instance?.SaveGame();
        FillComments(listenTitle);
        if (listenBar != null)
            listenBar.Visible = true;
        if (commentBox != null)
            commentBox.Visible = true;
        TickListenClock(0f);
        RefreshToggleLabel();
        ListenToggled?.Invoke();
    }

    private void FillComments(string title)
    {
        if (commentBox == null)
            return;
        foreach (var child in commentBox.GetChildren())
            child.QueueFree();

        int chapter = GameManager.Instance?.StoryChapter ?? 0;
        var lines = MusicExtras.CommentsFor(title, chapter);
        foreach (var line in lines)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 10);
            row.AddChild(MakeAvatar("res://assets/art/chat/avatar_jie.png", 40));
            var bubble = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
            var style = new StyleBoxFlat { BgColor = new Color(1f, 0.97f, 0.94f) };
            style.SetCornerRadiusAll(14);
            style.ContentMarginLeft = 14;
            style.ContentMarginRight = 14;
            style.ContentMarginTop = 8;
            style.ContentMarginBottom = 8;
            bubble.AddThemeStyleboxOverride("panel", style);
            var label = new Label
            {
                Text = line,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
                CustomMinimumSize = new Vector2(560, 0),
            };
            label.AddThemeFontSizeOverride("font_size", 22);
            label.AddThemeColorOverride("font_color", Ink);
            bubble.AddChild(label);
            bubble.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(bubble);
            commentBox.AddChild(row);
        }
    }

    private void RefreshToggleLabel()
    {
        if (listenToggle == null)
            return;
        var copy = MusicExtras.Data.ListenTogether;
        listenToggle.Text = listenOn ? copy.ToggleStop : copy.ToggleSend;
    }

    private void CloseRepair()
    {
        repairOpen = false;
        if (repairLayer != null)
            repairLayer.Visible = false;
    }

    private void FinishRepair()
    {
        if (MusicExtras.CassetteRepaired)
            return;
        MusicExtras.MarkCassetteRepaired();
        GameManager.Instance?.SaveGame();
        CloseRepair();
        ToastRequested?.Invoke(MusicExtras.Data.Cassette.SuccessToast);
        CassetteRepaired?.Invoke();
        ShowLinerNotes();
    }

    private int NeedWind() => Math.Max(1, MusicExtras.Data.Cassette.WindNeeded);

    private bool SpeedInZone()
    {
        if (speedSlider == null)
            return false;
        float v = (float)speedSlider.Value;
        var cassette = MusicExtras.Data.Cassette;
        return v >= cassette.SpeedMin && v <= cassette.SpeedMax;
    }

    private void RefreshRepairStatus()
    {
        var cassette = MusicExtras.Data.Cassette;
        if (windStatus != null)
            windStatus.Text = windCount >= NeedWind()
                ? cassette.WindDone
                : $"{cassette.WindLabel}  {windCount}/{NeedWind()}";
        if (blowStatus != null)
            blowStatus.Text = blown ? cassette.BlowDone : cassette.BlowLabel;
        if (speedStatus != null)
            speedStatus.Text = SpeedInZone() ? cassette.SpeedDone : cassette.SpeedHint;
        if (deck != null)
            deck.Wind = windCount / (float)NeedWind();
    }

    private void BuildRepair()
    {
        repairLayer = new Control { MouseFilter = MouseFilterEnum.Stop, Visible = false };
        repairLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(repairLayer);

        var dim = new ColorRect
        {
            Color = new Color(0.08f, 0.06f, 0.05f, 0.62f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        repairLayer.AddChild(dim);

        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        var cardStyle = new StyleBoxFlat { BgColor = Cream };
        cardStyle.SetCornerRadiusAll(24);
        cardStyle.ShadowColor = new Color(0, 0, 0, 0.22f);
        cardStyle.ShadowSize = 12;
        card.AddThemeStyleboxOverride("panel", cardStyle);
        card.AnchorLeft = 0.5f;
        card.AnchorRight = 0.5f;
        card.AnchorTop = 0.5f;
        card.AnchorBottom = 0.5f;
        card.OffsetLeft = -330;
        card.OffsetRight = 330;
        card.OffsetTop = -390;
        card.OffsetBottom = 390;
        card.GrowHorizontal = GrowDirection.Both;
        card.GrowVertical = GrowDirection.Both;
        repairLayer.AddChild(card);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 12);
        card.AddChild(UiKit.WrapMargin(col, 28, 24, 28, 24));

        var title = MakeLabel(MusicExtras.Data.Cassette.PanelTitle, 30, Ink, true);
        col.AddChild(title);
        col.AddChild(MakeLabel(MusicExtras.Data.Cassette.PanelHint, 22, SoftInk, false));

        deck = new TapeDeckView { CustomMinimumSize = new Vector2(0, 210), MouseFilter = MouseFilterEnum.Ignore };
        col.AddChild(deck);

        windStatus = MakeLabel("", 22, SoftInk, false);
        col.AddChild(windStatus);
        col.AddChild(MakeTapeButton(MusicExtras.Data.Cassette.WindLabel, () =>
        {
            if (windCount < NeedWind())
                windCount++;
            RefreshRepairStatus();
        }));

        blowStatus = MakeLabel("", 22, SoftInk, false);
        col.AddChild(blowStatus);
        col.AddChild(MakeTapeButton(MusicExtras.Data.Cassette.BlowLabel, () =>
        {
            blown = true;
            RefreshRepairStatus();
        }));

        speedStatus = MakeLabel("", 22, SoftInk, false);
        col.AddChild(speedStatus);
        col.AddChild(MakeLabel(MusicExtras.Data.Cassette.SpeedLabel, 22, Ink, false));

        speedSlider = new HSlider
        {
            MinValue = 0,
            MaxValue = 1,
            Step = 0.01,
            Value = 0.18,
            MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(0, 42),
        };
        var sliderBg = new StyleBoxFlat { BgColor = new Color(0.42f, 0.28f, 0.18f, 0.22f) };
        sliderBg.SetCornerRadiusAll(6);
        sliderBg.ContentMarginTop = 10;
        sliderBg.ContentMarginBottom = 10;
        var sliderFill = new StyleBoxFlat { BgColor = TapeBrown };
        sliderFill.SetCornerRadiusAll(6);
        speedSlider.AddThemeStyleboxOverride("slider", sliderBg);
        speedSlider.AddThemeStyleboxOverride("grabber_area", sliderFill);
        speedSlider.AddThemeStyleboxOverride("grabber_area_highlight", sliderFill);
        speedSlider.AddThemeIconOverride("grabber", SpeedGrabberIcon());
        speedSlider.AddThemeIconOverride("grabber_highlight", SpeedGrabberIcon());
        col.AddChild(speedSlider);

        var zoneHint = MakeLabel("稳态区间在滑条中段。", 18, SoftInk, false);
        col.AddChild(zoneHint);

        col.AddChild(MakeTapeButton("先放回抽屉", CloseRepair));
        RefreshRepairStatus();
    }

    private void BuildLiner()
    {
        linerLayer = new Control { MouseFilter = MouseFilterEnum.Stop, Visible = false };
        linerLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(linerLayer);

        var dim = new ColorRect
        {
            Color = new Color(0.08f, 0.06f, 0.05f, 0.55f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        linerLayer.AddChild(dim);

        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        var cardStyle = new StyleBoxFlat { BgColor = new Color(0.98f, 0.96f, 0.91f) };
        cardStyle.SetCornerRadiusAll(22);
        card.AddThemeStyleboxOverride("panel", cardStyle);
        card.AnchorLeft = 0.5f;
        card.AnchorRight = 0.5f;
        card.AnchorTop = 0.5f;
        card.AnchorBottom = 0.5f;
        card.OffsetLeft = -320;
        card.OffsetRight = 320;
        card.OffsetTop = -300;
        card.OffsetBottom = 300;
        card.GrowHorizontal = GrowDirection.Both;
        card.GrowVertical = GrowDirection.Both;
        linerLayer.AddChild(card);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 16);
        card.AddChild(UiKit.WrapMargin(col, 28, 24, 28, 24));
        col.AddChild(MakeLabel(MusicExtras.Data.Cassette.LinerTitle, 28, Ink, true));
        linerBody = MakeLabel("", 22, SoftInk, false);
        col.AddChild(linerBody);
        col.AddChild(MakeTapeButton(MusicExtras.Data.Cassette.LinerClose, () => linerLayer.Visible = false));
    }

    private void BuildListenBar()
    {
        listenBar = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        var style = new StyleBoxFlat { BgColor = new Color(0.18f, 0.14f, 0.13f, 0.92f) };
        style.SetCornerRadiusAll(22);
        style.ContentMarginLeft = 14;
        style.ContentMarginRight = 16;
        style.ContentMarginTop = 8;
        style.ContentMarginBottom = 8;
        listenBar.AddThemeStyleboxOverride("panel", style);
        listenBar.AnchorLeft = 0.5f;
        listenBar.AnchorRight = 0.5f;
        listenBar.AnchorTop = 1f;
        listenBar.AnchorBottom = 1f;
        listenBar.OffsetLeft = -330;
        listenBar.OffsetRight = 330;
        listenBar.OffsetTop = -78;
        listenBar.OffsetBottom = -18;
        listenBar.GrowHorizontal = GrowDirection.Both;
        listenBar.GrowVertical = GrowDirection.Begin;
        AddChild(listenBar);

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 10);
        listenBar.AddChild(row);
        row.AddChild(MakeAvatar("res://assets/art/chat/mc_avatar_v1.png", 44));
        row.AddChild(MakeAvatar("res://assets/art/chat/avatar_jie.png", 44));
        listenStatus = new Label
        {
            Text = MusicExtras.Data.ListenTogether.StatusPrefix + " · 00:00",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        listenStatus.AddThemeFontSizeOverride("font_size", 22);
        listenStatus.AddThemeColorOverride("font_color", new Color(0.98f, 0.95f, 0.90f));
        row.AddChild(listenStatus);
    }

    private void BuildComments()
    {
        commentBox = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        commentBox.AddThemeConstantOverride("separation", 8);
        commentBox.AnchorLeft = 0f;
        commentBox.AnchorRight = 1f;
        commentBox.AnchorTop = 0f;
        commentBox.AnchorBottom = 1f;
        commentBox.OffsetLeft = 24;
        commentBox.OffsetRight = -24;
        commentBox.OffsetTop = 592;
        commentBox.OffsetBottom = -86;
        commentBox.GrowHorizontal = GrowDirection.Both;
        commentBox.GrowVertical = GrowDirection.Begin;
        AddChild(commentBox);
    }

    private static TextureRect MakeAvatar(string path, float side)
    {
        var tex = new TextureRect
        {
            CustomMinimumSize = new Vector2(side, side),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        if (ResourceLoader.Exists(path))
            tex.Texture = GD.Load<Texture2D>(path);
        return tex;
    }

    private static Label MakeLabel(string text, int size, Color color, bool center)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static Button MakeTapeButton(string text, Action pressed)
    {
        var btn = new Button
        {
            Text = text,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(0, 52),
        };
        var normal = new StyleBoxFlat { BgColor = TapeBrown };
        normal.SetCornerRadiusAll(16);
        var hover = new StyleBoxFlat { BgColor = TapeBrown.Lightened(0.10f) };
        hover.SetCornerRadiusAll(16);
        var pressedSb = new StyleBoxFlat { BgColor = TapeBrown.Darkened(0.12f) };
        pressedSb.SetCornerRadiusAll(16);
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", pressedSb);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeFontSizeOverride("font_size", 24);
        btn.AddThemeColorOverride("font_color", Cream);
        btn.Pressed += pressed;
        return btn;
    }

    private static Texture2D SpeedGrabberIcon()
    {
        var img = Image.CreateEmpty(22, 22, false, Image.Format.Rgba8);
        var center = new Vector2(11, 11);
        for (int y = 0; y < 22; y++)
            for (int x = 0; x < 22; x++)
            {
                float d = new Vector2(x + 0.5f, y + 0.5f).DistanceTo(center);
                img.SetPixel(x, y, d <= 8f ? Cream
                    : d <= 10.5f ? TapeBrown
                    : Colors.Transparent);
            }
        return ImageTexture.CreateFromImage(img);
    }

    private static string FormatTime(float seconds)
    {
        int t = (int)Mathf.Max(0f, seconds);
        return $"{t / 60:D2}:{t % 60:D2}";
    }

    /// <summary>验收：把卷带、吹磁头、转速一次做完，等稳态计时结束。</summary>
    public void QaCompleteRepairSteps()
    {
        windCount = NeedWind();
        blown = true;
        if (speedSlider != null)
            speedSlider.Value = (MusicExtras.Data.Cassette.SpeedMin + MusicExtras.Data.Cassette.SpeedMax) * 0.5f;
        holdTimer = MusicExtras.Data.Cassette.HoldSeconds;
        RefreshRepairStatus();
        FinishRepair();
    }
}

/// <summary>卡带双卷轴：左边送带、右边收带，受潮时蒙一层灰雾。</summary>
public partial class TapeDeckView : Control
{
    private float angle;
    public float Wind { get; set; }
    public float Moisture { get; set; } = 0.85f;
    public bool Spinning { get; set; }

    public override void _Process(double delta)
    {
        if (!Spinning)
            return;
        angle = Mathf.PosMod(angle + (float)delta * 2.4f, Mathf.Tau);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var body = new Rect2(18, 16, Size.X - 36, Size.Y - 32);
        var shell = new StyleBoxFlat { BgColor = new Color(0.28f, 0.20f, 0.16f) };
        shell.SetCornerRadiusAll(18);
        DrawStyleBox(shell, body);

        float leftR = 62f - Wind * 16f;
        float rightR = 46f + Wind * 16f;
        Vector2 left = new(Size.X * 0.32f, Size.Y * 0.50f);
        Vector2 right = new(Size.X * 0.68f, Size.Y * 0.50f);
        DrawReel(left, leftR, angle);
        DrawReel(right, rightR, -angle);

        DrawLine(left + new Vector2(leftR * 0.2f, leftR * 0.72f),
            right + new Vector2(-rightR * 0.2f, rightR * 0.72f),
            new Color(0.18f, 0.12f, 0.10f), 6f);

        if (Moisture > 0.05f)
        {
            var fog = new StyleBoxFlat { BgColor = new Color(0.72f, 0.76f, 0.78f, 0.28f * Moisture) };
            fog.SetCornerRadiusAll(18);
            DrawStyleBox(fog, body);
        }
    }

    private void DrawReel(Vector2 c, float r, float rot)
    {
        DrawCircle(c, r, new Color(0.12f, 0.10f, 0.09f));
        DrawCircle(c, r * 0.78f, new Color(0.20f, 0.14f, 0.11f));
        DrawSetTransform(c, rot, Vector2.One);
        DrawRect(new Rect2(-5, -r * 0.55f, 10, r * 1.1f), new Color(0.55f, 0.42f, 0.30f));
        DrawRect(new Rect2(-r * 0.55f, -5, r * 1.1f, 10), new Color(0.55f, 0.42f, 0.30f));
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        DrawCircle(c, 10f, new Color(0.86f, 0.80f, 0.70f));
    }
}

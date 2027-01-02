using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 手机录音机：按章节收下的声音记忆。
/// 列表里能看见已解锁 / 未解锁；点开后用真实音频回放，波形跟着进度走，
/// 独白和事后才听见的小声注脚按时浮出来。收藏写进存档。
/// </summary>
public partial class VoiceRecorderAppPage : PhoneAppPage
{
    private static readonly Color PaperBg = new(0.925f, 0.886f, 0.784f);
    private static readonly Color HeaderBg = new(0.33f, 0.24f, 0.16f);
    private static readonly Color InkDark = new(0.18f, 0.14f, 0.09f);
    private static readonly Color InkGrey = new(0.45f, 0.40f, 0.34f);
    private static readonly Color CardBg = new(0.975f, 0.952f, 0.886f);
    private static readonly Color Accent = new(0.62f, 0.36f, 0.20f);
    private static readonly Color PlayedGreen = new(0.36f, 0.52f, 0.34f);

    private ColorRect paper;
    private PanelContainer headerBar;
    private Control listView;
    private VBoxContainer listColumn;
    private Label progressLabel;
    private Control playerView;
    private Label playerTitle;
    private Label playerMeta;
    private WaveformView waveform;
    private Label timeNow;
    private Label timeTotal;
    private Button playBtn;
    private Button favBtn;
    private VBoxContainer monologueBox;
    private Label whisperLabel;
    private AudioStreamPlayer player;

    private VoiceRecorderData.ClipEntry openClip;
    private bool looping;
    private bool ducked;
    private double elapsed;
    private double streamLen;
    private readonly List<Label> monologueLabels = new();

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        paper = new ColorRect
        {
            Color = PaperBg,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(paper);

        var (header, box, _) = MakeHeader(HeaderBg);
        headerBar = header;
        AddBackAndTitle(box, PhoneData.App("recorder")?.Name ?? "录音机", Colors.White);

        player = new AudioStreamPlayer { VolumeDb = -6f };
        AddChild(player);
        player.Finished += OnPlaybackFinished;

        BuildListView();
        BuildPlayerView();
        if (headerBar != null)
            MoveChild(headerBar, GetChildCount() - 1);
    }

    public override void OnShown()
    {
        RebuildList();
        if (playerView != null && playerView.Visible && openClip != null)
            RefreshPlayerChrome();
        else
            ShowList();
    }

    public override bool GoBack()
    {
        if (playerView != null && playerView.Visible)
        {
            ClosePlayer();
            return true;
        }
        return false;
    }

    protected override void OnHeaderBack()
    {
        if (GoBack())
            return;
        RequestBack();
    }

    public override void _Process(double delta)
    {
        if (playerView == null || !playerView.Visible || openClip == null)
            return;

        bool playing = player != null && player.Playing && !player.StreamPaused;
        if (playing)
            elapsed += delta;

        double pos = 0;
        if (player?.Stream != null)
            pos = player.GetPlaybackPosition();
        if (looping && streamLen > 0.05)
            pos %= streamLen;

        float progress = 0f;
        if (looping)
        {
            // 短切片会循环：独白按听了多久来揭，波形跟当前这一圈走。
            progress = streamLen > 0.05 ? (float)(pos / streamLen) : 0f;
        }
        else if (streamLen > 0.05)
        {
            progress = (float)Math.Clamp(pos / streamLen, 0.0, 1.0);
        }

        if (waveform != null)
        {
            waveform.Progress = progress;
            waveform.Playing = playing;
            waveform.PulseTime = (float)elapsed;
            waveform.QueueRedraw();
        }

        if (timeNow != null)
            timeNow.Text = FormatTime((float)(looping ? elapsed : pos));
        RevealMonologue(RevealClock());
    }

    public override void _Notification(int what)
    {
        if (what == NotificationVisibilityChanged && !Visible)
            StopPlayback(restoreBgm: true);
    }

    public override void _ExitTree()
    {
        StopPlayback(restoreBgm: true);
    }

    /// <summary>验收截图：打开第一条已解锁切片并开始回放。</summary>
    public void QaOpenAndPlayFirst()
    {
        foreach (var clip in VoiceRecorderData.Clips)
        {
            if (!VoiceRecorderData.IsUnlocked(clip))
                continue;
            OpenClip(clip);
            StartPlayback();
            elapsed = Math.Max(elapsed, 9.4);
            RevealMonologue(RevealClock());
            return;
        }
    }

    // ==================== 列表 ====================

    private void BuildListView()
    {
        listView = new Control { MouseFilter = MouseFilterEnum.Ignore };
        listView.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(listView);

        progressLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        progressLabel.AddThemeFontSizeOverride("font_size", 20);
        progressLabel.AddThemeColorOverride("font_color", InkGrey);
        progressLabel.AnchorRight = 1f;
        progressLabel.OffsetTop = 104;
        progressLabel.OffsetBottom = 136;
        listView.AddChild(progressLabel);

        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pad.OffsetTop = 140;
        pad.OffsetBottom = -18;
        pad.AddThemeConstantOverride("margin_left", 28);
        pad.AddThemeConstantOverride("margin_right", 28);
        listView.AddChild(pad);

        var scroll = new ScrollContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        pad.AddChild(scroll);

        listColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        listColumn.AddThemeConstantOverride("separation", 12);
        listColumn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(listColumn);
    }

    private void RebuildList()
    {
        if (listColumn == null)
            return;
        foreach (var child in listColumn.GetChildren())
            child.QueueFree();

        int unlocked = VoiceRecorderData.UnlockedCount;
        int total = VoiceRecorderData.Clips.Count;
        progressLabel.Text = $"收下 {unlocked} / {total} 段声音";

        foreach (var clip in VoiceRecorderData.Clips)
        {
            if (clip == null || string.IsNullOrEmpty(clip.Id))
                continue;
            listColumn.AddChild(MakeClipCard(clip));
        }
    }

    private Button MakeClipCard(VoiceRecorderData.ClipEntry clip)
    {
        bool unlocked = VoiceRecorderData.IsUnlocked(clip);
        bool heard = VoiceRecorderData.IsPlayed(clip.Id);
        bool fav = VoiceRecorderData.IsFavorited(clip.Id);

        var btn = new Button
        {
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(0, 128),
        };
        var normal = new StyleBoxFlat
        {
            BgColor = unlocked ? CardBg : new Color(0.90f, 0.86f, 0.78f),
            CornerRadiusTopLeft = 14,
            CornerRadiusTopRight = 14,
            CornerRadiusBottomLeft = 14,
            CornerRadiusBottomRight = 14,
        };
        btn.AddThemeStyleboxOverride("normal", normal);
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = unlocked ? new Color(0.995f, 0.975f, 0.918f) : new Color(0.93f, 0.89f, 0.81f);
        btn.AddThemeStyleboxOverride("hover", hover);
        var pressed = (StyleBoxFlat)normal.Duplicate();
        pressed.BgColor = new Color(0.935f, 0.905f, 0.83f);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.Pressed += () => OnClipPressed(clip);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        col.OffsetLeft = 22;
        col.OffsetRight = -22;
        col.OffsetTop = 14;
        col.AddThemeConstantOverride("separation", 4);
        btn.AddChild(col);

        var title = new Label
        {
            Text = unlocked ? clip.Title : "尚未录下的声音",
            MouseFilter = MouseFilterEnum.Ignore,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        title.AddThemeFontSizeOverride("font_size", 26);
        title.AddThemeColorOverride("font_color", unlocked ? InkDark : InkGrey);
        col.AddChild(title);

        string meta = unlocked
            ? $"{clip.RecordedAt}  ·  {clip.Location}  ·  {clip.DurationLabel}"
            : $"线索  ·  {clip.LockHint}";
        var metaLabel = new Label
        {
            Text = meta,
            MouseFilter = MouseFilterEnum.Ignore,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        metaLabel.AddThemeFontSizeOverride("font_size", 18);
        metaLabel.AddThemeColorOverride("font_color", InkGrey);
        col.AddChild(metaLabel);

        string status = !unlocked ? "还没走到那一天"
            : heard ? (fav ? "已听过  ·  已收藏" : "已听过")
            : (fav ? "未听  ·  已收藏" : "点开就能听");
        var statusLabel = new Label
        {
            Text = heard && unlocked ? "✓  " + status : status,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        statusLabel.AddThemeFontSizeOverride("font_size", 18);
        statusLabel.AddThemeColorOverride("font_color", heard && unlocked ? PlayedGreen : InkGrey);
        col.AddChild(statusLabel);
        return btn;
    }

    private void OnClipPressed(VoiceRecorderData.ClipEntry clip)
    {
        if (!VoiceRecorderData.IsUnlocked(clip))
        {
            Toast(string.IsNullOrEmpty(clip.LockHint) ? "这段声音还没到能听的时候。" : clip.LockHint);
            return;
        }
        OpenClip(clip);
    }

    // ==================== 播放页 ====================

    private void BuildPlayerView()
    {
        playerView = new Control
        {
            MouseFilter = MouseFilterEnum.Stop,
            Visible = false,
        };
        playerView.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        playerView.OffsetTop = 100;
        AddChild(playerView);

        var bg = new ColorRect { Color = PaperBg, MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        playerView.AddChild(bg);

        playerTitle = MakeLabel(playerView, 30, InkDark, 16, 64);
        playerTitle.HorizontalAlignment = HorizontalAlignment.Center;
        playerMeta = MakeLabel(playerView, 18, InkGrey, 64, 94);
        playerMeta.HorizontalAlignment = HorizontalAlignment.Center;

        waveform = new WaveformView { MouseFilter = MouseFilterEnum.Ignore };
        waveform.AnchorLeft = 0f;
        waveform.AnchorRight = 1f;
        waveform.OffsetLeft = 36;
        waveform.OffsetRight = -36;
        waveform.OffsetTop = 108;
        waveform.OffsetBottom = 248;
        playerView.AddChild(waveform);

        timeNow = MakeLabel(playerView, 18, InkGrey, 252, 278);
        timeNow.OffsetLeft = 40;
        timeNow.AnchorRight = 0.5f;
        timeTotal = MakeLabel(playerView, 18, InkGrey, 252, 278);
        timeTotal.HorizontalAlignment = HorizontalAlignment.Right;
        timeTotal.AnchorLeft = 0.5f;
        timeTotal.AnchorRight = 1f;
        timeTotal.OffsetRight = -40;

        MakeCtrlButton("重来", 36, 292, 150, RestartPlayback);
        MakeCtrlButton("−15秒", 162, 292, 276, () => Scrub(-15f));
        playBtn = MakeCtrlButton("播放", 288, 284, 432, TogglePlay, tall: true);
        MakeCtrlButton("+15秒", 444, 292, 558, () => Scrub(15f));
        MakeCtrlButton("停", 570, 292, 684, StopAndStay);

        favBtn = MakeCtrlButton("收藏这段声音", 36, 360, 684, ToggleFavorite, wide: true);

        var scroll = new ScrollContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        scroll.AnchorRight = 1f;
        scroll.AnchorBottom = 1f;
        scroll.OffsetLeft = 32;
        scroll.OffsetRight = -32;
        scroll.OffsetTop = 424;
        scroll.OffsetBottom = -16;
        playerView.AddChild(scroll);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 10);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(col);
        monologueBox = col;

        whisperLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        whisperLabel.AddThemeFontSizeOverride("font_size", 20);
        whisperLabel.AddThemeColorOverride("font_color", Accent);
    }

    private Label MakeLabel(Control host, int size, Color color, float top, float bottom)
    {
        var label = new Label { MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AnchorRight = 1f;
        label.OffsetLeft = 28;
        label.OffsetRight = -28;
        label.OffsetTop = top;
        label.OffsetBottom = bottom;
        host.AddChild(label);
        return label;
    }

    private Button MakeCtrlButton(string text, float left, float top, float right, Action onPress, bool tall = false, bool wide = false)
    {
        var btn = new Button
        {
            Text = text,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        var fill = tall || wide ? Accent : new Color(0.42f, 0.31f, 0.22f);
        var normal = new StyleBoxFlat { BgColor = fill };
        normal.SetCornerRadiusAll(16);
        var hover = new StyleBoxFlat { BgColor = fill.Lightened(0.10f) };
        hover.SetCornerRadiusAll(16);
        var pressed = new StyleBoxFlat { BgColor = fill.Darkened(0.12f) };
        pressed.SetCornerRadiusAll(16);
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeColorOverride("font_color", Colors.White);
        btn.AddThemeFontSizeOverride("font_size", tall ? 26 : 20);
        btn.OffsetLeft = left;
        btn.OffsetRight = right;
        btn.OffsetTop = top;
        btn.OffsetBottom = tall ? top + 56 : top + 48;
        btn.Pressed += onPress;
        playerView.AddChild(btn);
        return btn;
    }

    private void ShowList()
    {
        if (listView != null) listView.Visible = true;
        if (playerView != null) playerView.Visible = false;
    }

    private void OpenClip(VoiceRecorderData.ClipEntry clip)
    {
        StopPlayback(restoreBgm: true);
        openClip = clip;
        elapsed = 0;
        streamLen = 0;
        looping = false;
        if (listView != null) listView.Visible = false;
        if (playerView != null) playerView.Visible = true;
        RefreshPlayerChrome();
        PrepareStream();
        RevealMonologue(0);
    }

    private void ClosePlayer()
    {
        StopPlayback(restoreBgm: true);
        openClip = null;
        ShowList();
        RebuildList();
    }

    private void RefreshPlayerChrome()
    {
        if (openClip == null)
            return;
        playerTitle.Text = openClip.Title;
        playerMeta.Text = $"{openClip.RecordedAt}  ·  {openClip.Location}";
        timeTotal.Text = string.IsNullOrEmpty(openClip.DurationLabel) ? "0:00" : openClip.DurationLabel;
        timeNow.Text = "0:00";
        waveform.Seed = openClip.WaveformSeed;
        waveform.Progress = 0f;
        waveform.QueueRedraw();
        bool fav = VoiceRecorderData.IsFavorited(openClip.Id);
        favBtn.Text = fav ? "已收藏这段声音" : "收藏这段声音";
        playBtn.Text = "播放";
        RebuildMonologueLabels();
    }

    private void RebuildMonologueLabels()
    {
        foreach (var child in monologueBox.GetChildren())
            child.QueueFree();
        monologueLabels.Clear();
        if (openClip?.MonologueLines == null)
            return;
        foreach (var line in openClip.MonologueLines)
        {
            var label = new Label
            {
                Text = line,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
                Visible = false,
                Modulate = new Color(1, 1, 1, 0),
            };
            label.AddThemeFontSizeOverride("font_size", 24);
            label.AddThemeColorOverride("font_color", InkDark);
            monologueBox.AddChild(label);
            monologueLabels.Add(label);
        }
        whisperLabel.Visible = false;
        whisperLabel.Modulate = new Color(1, 1, 1, 0);
        whisperLabel.Text = string.IsNullOrEmpty(openClip.WhisperCaption)
            ? ""
            : "后来才听见 · " + openClip.WhisperCaption;
        monologueBox.AddChild(whisperLabel);
    }

    private void PrepareStream()
    {
        streamLen = 0;
        looping = false;
        if (player == null || openClip == null)
            return;
        player.Stop();
        player.Stream = null;
        string path = openClip.AudioPath ?? "";
        if (string.IsNullOrEmpty(path) || !ResourceLoader.Exists(path))
        {
            Toast("这段录音暂时放不出来。");
            return;
        }

        AudioStream loaded = null;
        try
        {
            loaded = GD.Load<AudioStream>(path);
        }
        catch (Exception)
        {
            loaded = null;
        }
        if (loaded == null)
        {
            Toast("这段录音暂时放不出来。");
            return;
        }

        var dup = loaded.Duplicate() as AudioStream ?? loaded;
        streamLen = dup.GetLength();
        looping = ShouldLoop(path, streamLen);
        ApplyLoop(dup, looping);
        player.Stream = dup;
        if (streamLen > 0.05 && !looping)
            timeTotal.Text = FormatTime((float)streamLen);
    }

    private static bool ShouldLoop(string path, double length)
    {
        if (!string.IsNullOrEmpty(path) && path.Contains("loop"))
            return true;
        return length > 0.01 && length < 12.0;
    }

    private static void ApplyLoop(AudioStream stream, bool loop)
    {
        if (stream is AudioStreamOggVorbis ogg)
            ogg.Loop = loop;
        else if (stream is AudioStreamMP3 mp3)
            mp3.Loop = loop;
        else if (stream is AudioStreamWav wav)
            wav.LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled;
    }

    private void TogglePlay()
    {
        if (player == null)
            return;
        if (player.Playing && !player.StreamPaused)
        {
            player.StreamPaused = true;
            playBtn.Text = "播放";
            RestoreBgm();
            return;
        }
        if (player.StreamPaused)
        {
            player.StreamPaused = false;
            playBtn.Text = "暂停";
            DuckBgm();
            return;
        }
        StartPlayback();
    }

    private void StartPlayback()
    {
        if (openClip == null)
            return;
        if (player?.Stream == null)
            PrepareStream();
        if (player?.Stream == null)
            return;
        try
        {
            player.Play();
        }
        catch (Exception)
        {
            Toast("这段录音暂时放不出来。");
            return;
        }
        playBtn.Text = "暂停";
        DuckBgm();
        VoiceRecorderData.MarkPlayed(openClip.Id);
        RevealMonologue(RevealClock());
    }

    private void RestartPlayback()
    {
        elapsed = 0;
        if (player?.Stream == null)
            PrepareStream();
        if (player?.Stream == null)
            return;
        player.Stop();
        player.StreamPaused = false;
        StartPlayback();
        RevealMonologue(0);
    }

    private void Scrub(float delta)
    {
        if (player?.Stream == null)
            PrepareStream();
        if (player?.Stream == null)
            return;
        double pos = player.Playing || player.StreamPaused ? player.GetPlaybackPosition() : 0;
        double next = pos + delta;
        if (looping && streamLen > 0.05)
        {
            next %= streamLen;
            if (next < 0)
                next += streamLen;
        }
        else
        {
            next = Math.Clamp(next, 0, Math.Max(streamLen, 0));
        }
        elapsed = Math.Max(0, elapsed + delta);
        try
        {
            if (!player.Playing)
                player.Play();
            player.Seek((float)next);
        }
        catch (Exception)
        {
            // 无音频设备时仍允许拖进度看独白
        }
        playBtn.Text = player.StreamPaused ? "播放" : "暂停";
        if (!player.StreamPaused)
            DuckBgm();
        if (openClip != null)
            VoiceRecorderData.MarkPlayed(openClip.Id);
        RevealMonologue(RevealClock());
    }

    private void StopAndStay()
    {
        StopPlayback(restoreBgm: true);
        elapsed = 0;
        if (timeNow != null)
            timeNow.Text = "0:00";
        if (waveform != null)
        {
            waveform.Progress = 0f;
            waveform.Playing = false;
            waveform.QueueRedraw();
        }
        playBtn.Text = "播放";
    }

    private void ToggleFavorite()
    {
        if (openClip == null)
            return;
        bool fav = VoiceRecorderData.ToggleFavorite(openClip.Id);
        favBtn.Text = fav ? "已收藏这段声音" : "收藏这段声音";
        Toast(fav ? "已收藏这段声音" : "已取消收藏");
    }

    private void OnPlaybackFinished()
    {
        if (looping)
            return;
        playBtn.Text = "播放";
        RestoreBgm();
        RevealMonologue(1f);
        if (waveform != null)
        {
            waveform.Progress = 1f;
            waveform.Playing = false;
            waveform.QueueRedraw();
        }
    }

    private void StopPlayback(bool restoreBgm)
    {
        if (player != null)
        {
            player.Stop();
            player.StreamPaused = false;
        }
        if (playBtn != null)
            playBtn.Text = "播放";
        if (restoreBgm)
            RestoreBgm();
    }

    private void DuckBgm()
    {
        AudioManager.Instance?.SetBgmDuck(-60f);
        ducked = true;
    }

    private void RestoreBgm()
    {
        if (!ducked)
            return;
        AudioManager.Instance?.SetBgmDuck(0f);
        ducked = false;
    }

    private float RevealClock()
    {
        // 短录音循环播放时，用累计聆听时间揭独白；长曲跟播放进度。
        if (looping)
            return (float)Math.Clamp(elapsed / 9.0, 0.0, 1.0);
        if (streamLen > 0.05 && player != null)
            return (float)Math.Clamp(player.GetPlaybackPosition() / streamLen, 0.0, 1.0);
        return (float)Math.Clamp(elapsed / 9.0, 0.0, 1.0);
    }

    private void RevealMonologue(float t)
    {
        int n = monologueLabels.Count;
        for (int i = 0; i < n; i++)
        {
            float gate = n <= 1 ? 0.08f : 0.08f + i * (0.62f / Math.Max(1, n));
            bool show = t >= gate || t >= 0.999f;
            var label = monologueLabels[i];
            if (label == null)
                continue;
            label.Visible = show;
            label.Modulate = show ? Colors.White : new Color(1, 1, 1, 0);
        }
        bool whisper = t >= 0.82f || t >= 0.999f;
        if (whisperLabel != null && !string.IsNullOrEmpty(whisperLabel.Text))
        {
            whisperLabel.Visible = whisper;
            whisperLabel.Modulate = whisper ? Colors.White : new Color(1, 1, 1, 0);
        }
    }

    private static string FormatTime(float seconds)
    {
        int t = (int)Mathf.Max(0f, seconds);
        return $"{t / 60}:{t % 60:D2}";
    }
}

/// <summary>按 seed 画出固定的手绘波形，进度走过的柱子更深。</summary>
public partial class WaveformView : Control
{
    public int Seed { get; set; } = 1;
    public float Progress { get; set; }
    public bool Playing { get; set; }
    public float PulseTime { get; set; }

    public override void _Draw()
    {
        var rect = new Rect2(Vector2.Zero, Size);
        DrawRect(rect, new Color(0.90f, 0.84f, 0.72f), true);
        DrawRect(rect, new Color(0.55f, 0.42f, 0.28f, 0.35f), false, 2f);

        int bars = 42;
        float gap = 3f;
        float width = Math.Max(2f, (Size.X - 16f - gap * (bars - 1)) / bars);
        float mid = Size.Y * 0.5f;
        for (int i = 0; i < bars; i++)
        {
            float n = Hash01(Seed, i);
            float h = 10f + n * (Size.Y * 0.38f);
            if (Playing)
                h *= 0.86f + 0.14f * (0.5f + 0.5f * MathF.Sin(PulseTime * 7.2f + i * 0.37f));
            float x = 8f + i * (width + gap);
            float p = bars <= 1 ? 1f : i / (float)(bars - 1);
            var color = p <= Progress
                ? new Color(0.55f, 0.30f, 0.16f)
                : new Color(0.62f, 0.54f, 0.44f, 0.85f);
            DrawRect(new Rect2(x, mid - h, width, h * 2f), color, true);
        }
    }

    private static float Hash01(int seed, int i)
    {
        unchecked
        {
            uint x = (uint)(seed * 747796405 + i * 2891336453);
            x = ((x >> (int)((x >> 28) + 4)) ^ x) * 277803737u;
            x = (x >> 22) ^ x;
            return (x & 0xFFFF) / 65535f;
        }
    }
}

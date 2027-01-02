using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 手机 App 页基类（第十五轮）
///
/// 【公共约定】
///   - 头栏（返回键 + 标题）由 MakeHeader / AddBackAndTitle 统一搭，App 只管内容；
///   - 想回桌面就抛 BackRequested；想弹小提示就抛 ToastRequested（由 ChatOverlay 接到自己的 toast）；
///   - GoBack()：Esc 按下时先问 App"你有没有要关的内部层"（相册大图 / 邮件详情），
///     true = 我关掉了，false = 交还给 ChatOverlay（回桌面）。
/// </summary>
public partial class PhoneAppPage : Control
{
    /// <summary>点返回键（App 自己没有内部层要关时）</summary>
    public event Action BackRequested;
    /// <summary>想弹居中 toast（ChatOverlay 负责显示）</summary>
    public event Action<string> ToastRequested;

    protected void RequestBack() => BackRequested?.Invoke();
    protected void Toast(string text) => ToastRequested?.Invoke(text);

    /// <summary>Esc / 返回键：App 自己的内部层级先消化（默认没有）</summary>
    public virtual bool GoBack() => false;

    /// <summary>页面被打开时调用（默认啥也不做）</summary>
    public virtual void OnShown() { }

    // ---------- 头栏 ----------

    protected (PanelContainer header, Control box, StyleBoxFlat style) MakeHeader(Color bg)
    {
        var header = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var style = new StyleBoxFlat
        {
            BgColor = bg,
            CornerRadiusTopLeft = 28,
            CornerRadiusTopRight = 28,
        };
        header.AddThemeStyleboxOverride("panel", style);
        header.AnchorRight = 1f;
        header.OffsetBottom = 100;
        header.GrowHorizontal = GrowDirection.Both;
        AddChild(header);

        var box = new Control { MouseFilter = MouseFilterEnum.Ignore };
        box.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        header.AddChild(box);
        return (header, box, style);
    }

    /// <summary>返回键 + 居中标题（返回标题 Label，演示页要改字用）</summary>
    protected Label AddBackAndTitle(Control box, string title, Color fg)
    {
        var back = new Button
        {
            Text = "‹",
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        back.AddThemeFontSizeOverride("font_size", 46);
        back.AddThemeColorOverride("font_color", fg);
        var empty = new StyleBoxEmpty();
        var hover = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.14f) };
        hover.SetCornerRadiusAll(16);
        var pressed = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.22f) };
        pressed.SetCornerRadiusAll(16);
        back.AddThemeStyleboxOverride("normal", empty);
        back.AddThemeStyleboxOverride("hover", hover);
        back.AddThemeStyleboxOverride("pressed", pressed);
        back.AddThemeStyleboxOverride("focus", empty);
        back.OffsetLeft = 14;
        back.OffsetTop = 4;
        back.OffsetRight = 78;
        back.OffsetBottom = 96;
        back.Pressed += OnHeaderBack;
        box.AddChild(back);

        var label = new Label
        {
            Text = title,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 30);
        label.AddThemeColorOverride("font_color", fg);
        label.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        label.OffsetLeft = 100;
        label.OffsetRight = -100;
        box.AddChild(label);
        return label;
    }

    protected virtual void OnHeaderBack() => RequestBack();
}

// ==================== 网易云音乐 ====================

/// <summary>
/// 网易云音乐：歌单能点，真的放歌。
/// 手机里的歌一响，章节 BGM 先让位（SetBgmDuck），暂停/收起手机再还回去。
/// </summary>
public partial class MusicAppPage : PhoneAppPage
{
    private static readonly Color NeteaseRed = new(0.878f, 0.200f, 0.200f); // #E03333
    private static readonly Color RowTitleColor = new(0.13f, 0.13f, 0.15f);
    private static readonly Color RowGreyColor = new(0.55f, 0.55f, 0.58f);

    private AudioStreamPlayer player;
    private VinylDisc disc;
    private Label npTitle;
    private Label npArtist;
    private HSlider seekBar;
    private Label timeNow;
    private Label timeTotal;
    private PlayPauseGlyph playGlyph;
    private int currentIndex = -1;
    private string lastShownTime = "";
    private bool seeking;          // 手指按在进度条上时，别让 _Process 抢着改 Value
    private double lastStreamLen;  // 当前歌总长（秒），seek 换算用

    private readonly List<Label> rowIndex = new();
    private readonly List<Label> rowTitles = new();
    private readonly List<Label> rowLockedTags = new();
    private readonly List<int> rowSongIndex = new();
    private ScrollContainer songScroll;
    private VBoxContainer songList;
    private Button listenToggle;
    private MusicExtrasPanel extras;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        player = new AudioStreamPlayer { VolumeDb = -9f };
        AddChild(player);

        var (_, box, _) = MakeHeader(NeteaseRed);
        AddBackAndTitle(box, PhoneData.App("music")?.Name ?? DataStore.Text("phone.fallback_music"), Colors.White);

        BuildNowPlaying();
        BuildSongList();
        BuildExtras();
        UpdateNowPlaying();
    }

    public override void OnShown()
    {
        RebuildSongList();
        UpdateNowPlaying();
    }

    public override bool GoBack()
    {
        if (extras != null && extras.TryCloseOverlay())
            return true;
        if (extras != null && extras.ListenOn)
        {
            extras.StopListen();
            return true;
        }
        return false;
    }

    /// <summary>
    /// 播放区（第十九轮 F6 按网易云版式重排）：
    /// 黑胶唱片 → 歌名歌手 → 可拖进度条 + 时间 → 上一曲/播放/下一曲。
    /// </summary>
    private void BuildNowPlaying()
    {
        // ---- 黑胶 ----
        disc = new VinylDisc { MouseFilter = MouseFilterEnum.Ignore };
        disc.AnchorLeft = 0.5f;
        disc.AnchorRight = 0.5f;
        disc.OffsetLeft = -108;
        disc.OffsetRight = 108;
        disc.OffsetTop = 108;
        disc.OffsetBottom = 324;
        AddChild(disc);

        // ---- 歌名 / 歌手 ----
        npTitle = new Label
        {
            MouseFilter = MouseFilterEnum.Ignore,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        npTitle.AnchorRight = 1f;
        npTitle.OffsetLeft = 40;
        npTitle.OffsetRight = -40;
        npTitle.OffsetTop = 328;
        npTitle.OffsetBottom = 362;
        npTitle.AddThemeFontSizeOverride("font_size", 30);
        npTitle.AddThemeColorOverride("font_color", RowTitleColor);
        AddChild(npTitle);

        npArtist = new Label
        {
            MouseFilter = MouseFilterEnum.Ignore,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        npArtist.AnchorRight = 1f;
        npArtist.OffsetLeft = 40;
        npArtist.OffsetRight = -40;
        npArtist.OffsetTop = 362;
        npArtist.OffsetBottom = 388;
        npArtist.AddThemeFontSizeOverride("font_size", 22);
        npArtist.AddThemeColorOverride("font_color", RowGreyColor);
        AddChild(npArtist);

        // ---- 可拖进度条 ----
        seekBar = new HSlider
        {
            MinValue = 0,
            MaxValue = 1,
            Step = 0.01,
            MouseFilter = MouseFilterEnum.Stop,
        };
        seekBar.AnchorRight = 1f;
        seekBar.OffsetLeft = 44;
        seekBar.OffsetRight = -44;
        seekBar.OffsetTop = 396;
        seekBar.OffsetBottom = 428;
        var sliderBg = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.10f) };
        sliderBg.SetCornerRadiusAll(3);
        sliderBg.ContentMarginTop = 8;
        sliderBg.ContentMarginBottom = 8;
        var sliderFill = new StyleBoxFlat { BgColor = NeteaseRed };
        sliderFill.SetCornerRadiusAll(3);
        var grabber = new StyleBoxFlat { BgColor = Colors.White };
        grabber.SetCornerRadiusAll(11);
        grabber.SetBorderWidthAll(2);
        grabber.BorderColor = NeteaseRed;
        grabber.ContentMarginLeft = 11;
        grabber.ContentMarginRight = 11;
        grabber.ContentMarginTop = 11;
        grabber.ContentMarginBottom = 11;
        seekBar.AddThemeStyleboxOverride("slider", sliderBg);
        seekBar.AddThemeStyleboxOverride("grabber_area", sliderFill);
        seekBar.AddThemeStyleboxOverride("grabber_area_highlight", sliderFill);
        seekBar.AddThemeIconOverride("grabber", GrabberIcon());
        seekBar.AddThemeIconOverride("grabber_highlight", GrabberIcon());
        seekBar.AddThemeConstantOverride("grabber_offset", 0);
        seekBar.DragStarted += () => seeking = true;
        seekBar.DragEnded += changed =>
        {
            seeking = false;
            if (changed && player?.Stream != null)
                player.Seek((float)seekBar.Value);
        };
        AddChild(seekBar);

        // ---- 时间 ----
        timeNow = new Label { Text = "00:00", MouseFilter = MouseFilterEnum.Ignore };
        timeNow.AnchorLeft = 0f;
        timeNow.AnchorRight = 0.5f;
        timeNow.OffsetLeft = 48;
        timeNow.OffsetTop = 430;
        timeNow.OffsetBottom = 454;
        timeNow.AddThemeFontSizeOverride("font_size", 20);
        timeNow.AddThemeColorOverride("font_color", RowGreyColor);
        AddChild(timeNow);
        timeTotal = new Label
        {
            Text = "00:00",
            MouseFilter = MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        timeTotal.AnchorLeft = 0.5f;
        timeTotal.AnchorRight = 1f;
        timeTotal.OffsetRight = -48;
        timeTotal.OffsetTop = 430;
        timeTotal.OffsetBottom = 454;
        timeTotal.AddThemeFontSizeOverride("font_size", 20);
        timeTotal.AddThemeColorOverride("font_color", RowGreyColor);
        AddChild(timeTotal);

        // ---- 控制排：上一曲 / 播放暂停 / 下一曲 ----
        MakeSkipButton(forward: false, -170);
        MakeSkipButton(forward: true, 170);

        var playBtn = new Button
        {
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        var circle = new StyleBoxFlat { BgColor = NeteaseRed };
        circle.SetCornerRadiusAll(38);
        var hover = new StyleBoxFlat { BgColor = NeteaseRed.Lightened(0.12f) };
        hover.SetCornerRadiusAll(38);
        var pressedSb = new StyleBoxFlat { BgColor = NeteaseRed.Darkened(0.14f) };
        pressedSb.SetCornerRadiusAll(38);
        playBtn.AddThemeStyleboxOverride("normal", circle);
        playBtn.AddThemeStyleboxOverride("hover", hover);
        playBtn.AddThemeStyleboxOverride("pressed", pressedSb);
        playBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        playBtn.AnchorLeft = 0.5f;
        playBtn.AnchorRight = 0.5f;
        playBtn.OffsetLeft = -38;
        playBtn.OffsetRight = 38;
        playBtn.OffsetTop = 462;
        playBtn.OffsetBottom = 538;
        playBtn.GrowHorizontal = GrowDirection.Both;
        playBtn.Pressed += TogglePlay;
        AddChild(playBtn);

        playGlyph = new PlayPauseGlyph();
        playBtn.AddChild(playGlyph);
    }

    /// <summary>上一曲 / 下一曲按钮（相对中线偏移 offsetPx）</summary>
    private void MakeSkipButton(bool forward, float offsetPx)
    {
        var btn = new Button
        {
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        var empty = new StyleBoxEmpty();
        btn.AddThemeStyleboxOverride("normal", empty);
        btn.AddThemeStyleboxOverride("focus", empty);
        var hover = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.06f) };
        hover.SetCornerRadiusAll(40);
        btn.AddThemeStyleboxOverride("hover", hover);
        var pressedSb = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.10f) };
        pressedSb.SetCornerRadiusAll(40);
        btn.AddThemeStyleboxOverride("pressed", pressedSb);
        btn.AnchorLeft = 0.5f;
        btn.AnchorRight = 0.5f;
        btn.OffsetLeft = offsetPx - 40;
        btn.OffsetRight = offsetPx + 40;
        btn.OffsetTop = 466;
        btn.OffsetBottom = 534;
        btn.Pressed += () => SkipSong(forward);
        AddChild(btn);
        btn.AddChild(new SkipGlyph { Forward = forward });
    }

    /// <summary>进度条抓手的小圆点图标（白底红圈）</summary>
    private static Texture2D GrabberIcon()
    {
        var img = Image.CreateEmpty(22, 22, false, Image.Format.Rgba8);
        var center = new Vector2(11, 11);
        for (int y = 0; y < 22; y++)
            for (int x = 0; x < 22; x++)
            {
                float d = new Vector2(x + 0.5f, y + 0.5f).DistanceTo(center);
                img.SetPixel(x, y, d <= 8f ? Colors.White
                    : d <= 10.5f ? new Color(0.878f, 0.2f, 0.2f)
                    : Colors.Transparent);
            }
        return ImageTexture.CreateFromImage(img);
    }

    private void BuildSongList()
    {
        var title = new Label { Text = DataStore.Text("phone.music.list_title"), MouseFilter = MouseFilterEnum.Ignore };
        title.AddThemeFontSizeOverride("font_size", 24);
        title.AddThemeColorOverride("font_color", new Color(0.35f, 0.35f, 0.38f));
        title.OffsetLeft = 30;
        title.OffsetTop = 548;
        title.OffsetRight = 220;
        title.OffsetBottom = 580;
        AddChild(title);

        listenToggle = new Button
        {
            Text = MusicExtras.Data.ListenTogether.ToggleSend,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        var listenNormal = new StyleBoxFlat { BgColor = new Color(0.96f, 0.90f, 0.88f) };
        listenNormal.SetCornerRadiusAll(14);
        var listenHover = new StyleBoxFlat { BgColor = new Color(0.94f, 0.84f, 0.80f) };
        listenHover.SetCornerRadiusAll(14);
        listenToggle.AddThemeStyleboxOverride("normal", listenNormal);
        listenToggle.AddThemeStyleboxOverride("hover", listenHover);
        listenToggle.AddThemeStyleboxOverride("pressed", listenHover);
        listenToggle.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        listenToggle.AddThemeFontSizeOverride("font_size", 18);
        listenToggle.AddThemeColorOverride("font_color", new Color(0.55f, 0.22f, 0.22f));
        listenToggle.AnchorLeft = 1f;
        listenToggle.AnchorRight = 1f;
        listenToggle.OffsetLeft = -340;
        listenToggle.OffsetRight = -24;
        listenToggle.OffsetTop = 544;
        listenToggle.OffsetBottom = 584;
        listenToggle.GrowHorizontal = GrowDirection.Begin;
        listenToggle.Pressed += OnListenToggle;
        AddChild(listenToggle);

        songScroll = new ScrollContainer { MouseFilter = MouseFilterEnum.Stop };
        songScroll.AnchorRight = 1f;
        songScroll.AnchorBottom = 1f;
        songScroll.OffsetTop = 592;
        songScroll.OffsetBottom = -8;
        songScroll.GrowHorizontal = GrowDirection.Both;
        songScroll.GrowVertical = GrowDirection.Both;
        songScroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        AddChild(songScroll);

        songList = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        songList.AddThemeConstantOverride("separation", 8);
        var listWrap = UiKit.WrapMargin(songList, 24, 0, 24, 16);
        listWrap.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        songScroll.AddChild(listWrap);

        RebuildSongList();
    }

    private void BuildExtras()
    {
        extras = new MusicExtrasPanel();
        extras.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        extras.ToastRequested += Toast;
        extras.CassetteRepaired += OnCassetteRepaired;
        extras.BindListenToggle(listenToggle);
        extras.ListenToggled += OnListenToggled;
        AddChild(extras);
    }

    private void RebuildSongList()
    {
        if (songList == null)
            return;
        foreach (var child in songList.GetChildren())
            child.QueueFree();
        rowIndex.Clear();
        rowTitles.Clear();
        rowLockedTags.Clear();
        rowSongIndex.Clear();

        int chapter = GameManager.Instance?.StoryChapter ?? 0;
        var songs = PhoneData.Data.Music.Songs;
        for (int i = 0; i < songs.Count; i++)
        {
            int idx = i;
            var s = songs[i];
            if (s.AfterChapter > chapter)
                continue;

            bool locked = MusicExtras.IsSongLocked(s);
            var row = new Button
            {
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 88),
            };
            var normal = new StyleBoxFlat { BgColor = Colors.White };
            normal.SetCornerRadiusAll(16);
            var hover = new StyleBoxFlat { BgColor = new Color(0.955f, 0.955f, 0.965f) };
            hover.SetCornerRadiusAll(16);
            var pressedSb = new StyleBoxFlat { BgColor = new Color(0.91f, 0.91f, 0.92f) };
            pressedSb.SetCornerRadiusAll(16);
            row.AddThemeStyleboxOverride("normal", normal);
            row.AddThemeStyleboxOverride("hover", hover);
            row.AddThemeStyleboxOverride("pressed", pressedSb);
            row.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            row.Pressed += () => PlaySong(idx);
            songList.AddChild(row);

            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            line.AddThemeConstantOverride("separation", 16);
            var lineWrap = UiKit.WrapMargin(line, 20, 0, 18, 0);
            lineWrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            row.AddChild(lineWrap);

            var num = new Label
            {
                Text = (i + 1).ToString("D2"),
                VerticalAlignment = VerticalAlignment.Center,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            num.CustomMinimumSize = new Vector2(50, 0);
            num.AddThemeFontSizeOverride("font_size", 24);
            num.AddThemeColorOverride("font_color", RowGreyColor);
            line.AddChild(num);
            rowIndex.Add(num);

            var col = new VBoxContainer
            {
                MouseFilter = MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            col.AddThemeConstantOverride("separation", 2);
            line.AddChild(col);

            var t = new Label
            {
                Text = s.Title,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            t.AddThemeFontSizeOverride("font_size", 26);
            t.AddThemeColorOverride("font_color", RowTitleColor);
            col.AddChild(t);
            rowTitles.Add(t);

            var a = new Label
            {
                Text = MusicExtras.PlayArtist(s),
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            a.AddThemeFontSizeOverride("font_size", 21);
            a.AddThemeColorOverride("font_color", RowGreyColor);
            col.AddChild(a);

            var lockedTag = new Label
            {
                Text = DataStore.Text("phone.music.locked_tag"),
                VerticalAlignment = VerticalAlignment.Center,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
                Visible = locked,
            };
            lockedTag.AddThemeFontSizeOverride("font_size", 20);
            lockedTag.AddThemeColorOverride("font_color", new Color(0.72f, 0.72f, 0.75f));
            line.AddChild(lockedTag);
            rowLockedTags.Add(lockedTag);
            rowSongIndex.Add(idx);
        }
    }

    // ---------- 播放 ----------

    private void PlaySong(int index)
    {
        var songs = PhoneData.Data.Music.Songs;
        if (index < 0 || index >= songs.Count)
            return;
        var s = songs[index];

        if (MusicExtras.IsCassette(s) && MusicExtras.IsSongLocked(s))
        {
            extras?.OpenRepair();
            return;
        }

        string file = MusicExtras.PlayFile(s);
        var loaded = !string.IsNullOrEmpty(file) ? GD.Load<AudioStream>(file) : null;
        if (MusicExtras.IsSongLocked(s) || loaded == null)
        {
            Toast(!string.IsNullOrEmpty(s.Hint) ? s.Hint : DataStore.Text("phone.music.locked_tag"));
            return;
        }

        // 复制一份流再开循环：AudioManager 拿的是同一份缓存资源，直接改会串味——
        // 手机里的歌单曲循环，BGM 那边保持原样。
        var dup = loaded.Duplicate() as AudioStream;
        if (dup is AudioStreamOggVorbis ogg)
            ogg.Loop = true;

        player.Stop();
        player.Stream = dup;
        player.Play();
        currentIndex = index;
        playGlyph.ShowPause = true;
        lastStreamLen = dup.GetLength();
        seekBar.MaxValue = lastStreamLen;
        seekBar.Value = 0;
        timeTotal.Text = FormatTime((float)lastStreamLen);
        timeNow.Text = "00:00";
        lastShownTime = "";
        // 手机里的歌一响，章节 BGM 让位（收起手机 / 暂停时还回去）
        AudioManager.Instance?.SetBgmDuck(-60f);
        extras?.SyncListenSong(s, true);
        UpdateNowPlaying();
    }

    /// <summary>上一曲 / 下一曲（第十九轮 F6）：跳过锁定 / 未到章的歌，循环列表</summary>
    private void SkipSong(bool forward)
    {
        var songs = PhoneData.Data.Music.Songs;
        if (songs.Count == 0)
            return;
        int chapter = GameManager.Instance?.StoryChapter ?? 0;
        int dir = forward ? 1 : -1;
        int idx = currentIndex < 0 ? 0 : currentIndex;
        // 最多绕一圈：全是锁定歌就原地不动
        for (int i = 0; i < songs.Count; i++)
        {
            idx = (idx + dir + songs.Count) % songs.Count;
            if (!MusicExtras.IsSongLocked(songs[idx]) && songs[idx].AfterChapter <= chapter)
            {
                PlaySong(idx);
                return;
            }
        }
    }

    private void TogglePlay()
    {
        if (player == null)
            return;
        if (player.Playing)
        {
            player.StreamPaused = true;
            playGlyph.ShowPause = false;
            if (disc != null) disc.Spinning = false;
            AudioManager.Instance?.SetBgmDuck(0f);
            return;
        }
        if (player.StreamPaused)
        {
            player.StreamPaused = false;
            playGlyph.ShowPause = true;
            if (disc != null) disc.Spinning = true;
            AudioManager.Instance?.SetBgmDuck(-60f);
            return;
        }
        PlaySong(currentIndex >= 0 ? currentIndex : 0);
    }

    public override void _Process(double delta)
    {
        if (player == null || player.Stream == null)
            return;
        if (seeking)
            return; // 手指按在进度条上时，别抢着回写位置
        double len = player.Stream.GetLength();
        if (len <= 0.01)
            return;
        if (!seekBar.Value.Equals(player.GetPlaybackPosition()))
            seekBar.SetValueNoSignal(player.GetPlaybackPosition());
        string now = FormatTime((float)player.GetPlaybackPosition());
        if (now != lastShownTime)
        {
            lastShownTime = now;
            timeNow.Text = now;
        }
        extras?.TickListenClock((float)player.GetPlaybackPosition());
    }

    public override void _ExitTree()
    {
        player?.Stop();
        AudioManager.Instance?.SetBgmDuck(0f);
    }

    private static string FormatTime(float seconds)
    {
        int t = (int)Mathf.Max(0f, seconds);
        return $"{t / 60:D2}:{t % 60:D2}";
    }

    private void UpdateNowPlaying()
    {
        var songs = PhoneData.Data.Music.Songs;
        var s = currentIndex >= 0 && currentIndex < songs.Count ? songs[currentIndex] : songs.Count > 0 ? songs[0] : null;
        if (s == null)
            return;
        npTitle.Text = string.IsNullOrEmpty(s.Title) ? DataStore.Text("phone.music.nothing") : s.Title;
        npArtist.Text = MusicExtras.PlayArtist(s);
        string cover = MusicExtras.PlayCover(s);
        bool hasCover = !string.IsNullOrEmpty(cover) && ResourceLoader.Exists(cover);
        disc.Cover = hasCover ? GD.Load<Texture2D>(cover) : null;
        disc.Spinning = player != null && player.Playing && !player.StreamPaused;
        disc.QueueRedraw();

        var songsNow = PhoneData.Data.Music.Songs;
        for (int i = 0; i < rowTitles.Count; i++)
        {
            int songIdx = i < rowSongIndex.Count ? rowSongIndex[i] : i;
            bool playing = songIdx == currentIndex;
            bool locked = songIdx >= 0 && songIdx < songsNow.Count && MusicExtras.IsSongLocked(songsNow[songIdx]);
            Color titleColor = locked ? new Color(0.62f, 0.62f, 0.65f)
                : playing ? NeteaseRed : RowTitleColor;
            Color indexColor = locked ? new Color(0.72f, 0.72f, 0.75f)
                : playing ? NeteaseRed : RowGreyColor;
            rowTitles[i].AddThemeColorOverride("font_color", titleColor);
            rowIndex[i].AddThemeColorOverride("font_color", indexColor);
            if (i < rowLockedTags.Count)
                rowLockedTags[i].Visible = locked;
        }
    }

    private void OnListenToggled()
    {
        if (songScroll != null)
            songScroll.Visible = extras == null || !extras.ListenOn;
    }

    private void OnListenToggle()
    {
        var songs = PhoneData.Data.Music.Songs;
        PhoneData.SongEntry song = currentIndex >= 0 && currentIndex < songs.Count ? songs[currentIndex] : null;
        bool playable = song != null && !MusicExtras.IsSongLocked(song) && player?.Stream != null;
        extras?.ToggleListen(song, playable);
    }

    private void OnCassetteRepaired()
    {
        RebuildSongList();
        int cassette = FindCassetteIndex();
        if (cassette >= 0)
            PlaySong(cassette);
        UpdateNowPlaying();
    }

    private static int FindCassetteIndex()
    {
        var songs = PhoneData.Data.Music.Songs;
        for (int i = 0; i < songs.Count; i++)
            if (MusicExtras.IsCassette(songs[i]))
                return i;
        return -1;
    }

    /// <summary>验收截图：打开受潮卡带修理台。</summary>
    public void QaOpenCassetteRepair()
    {
        extras?.OpenRepair();
    }

    /// <summary>验收截图：修好卡带并开始播放。</summary>
    public void QaFinishCassetteRepair()
    {
        extras?.QaCompleteRepairSteps();
    }

    /// <summary>验收截图：播第一首能放的歌并打开一起听。</summary>
    public void QaStartListenTogether()
    {
        PlaySong(0);
        OnListenToggle();
    }
}

/// <summary>会自己画画的小图标：▶（暂停态显示）/ ⏸（播放态显示，两根白条）</summary>
public partial class PlayPauseGlyph : Control
{
    private bool showPause;

    public bool ShowPause
    {
        get => showPause;
        set
        {
            if (showPause == value)
                return;
            showPause = value;
            QueueRedraw();
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Draw()
    {
        float w = Size.X;
        float h = Size.Y;
        if (showPause)
        {
            var bar = new StyleBoxFlat { BgColor = Colors.White };
            bar.SetCornerRadiusAll(3);
            DrawStyleBox(bar, new Rect2(w * 0.37f, h * 0.33f, w * 0.09f, h * 0.34f));
            DrawStyleBox(bar, new Rect2(w * 0.54f, h * 0.33f, w * 0.09f, h * 0.34f));
        }
        else
        {
            DrawColoredPolygon(new Vector2[]
            {
                new(w * 0.39f, h * 0.31f),
                new(w * 0.39f, h * 0.69f),
                new(w * 0.69f, h * 0.50f),
            }, Colors.White);
        }
    }
}

/// <summary>
/// 黑胶唱片（第十九轮 F6）：网易云播放页那味儿——深色盘面 + 细纹理圈 + 高光弧，
/// 中心贴方形封面，播放时整个盘慢慢转。纯代码画，不占素材。
/// </summary>
public partial class VinylDisc : Control
{
    private float angle;
    private float spinSpeed = 0.9f; // 每秒弧度：一圈约 7 秒，黑胶 33⅓ 转的感觉

    /// <summary>中心贴的封面图（方图；null = 空盘）</summary>
    public Texture2D Cover { get; set; }

    /// <summary>播放中 = 转；暂停 = 停在原地</summary>
    public bool Spinning { get; set; }

    public override void _Process(double delta)
    {
        if (!Spinning)
            return;
        angle = Mathf.PosMod(angle + (float)delta * spinSpeed, Mathf.Tau);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float r = Mathf.Min(Size.X, Size.Y) / 2f;
        Vector2 c = Size / 2f;

        // 盘底
        DrawCircle(c, r, new Color(0.09f, 0.09f, 0.11f));
        // 细纹理圈（三圈淡淡的同心圆，像唱片纹路）
        for (int i = 0; i < 3; i++)
            DrawArc(c, r * (0.70f + i * 0.09f), 0, Mathf.Tau, 72, new Color(1, 1, 1, 0.035f), 2f);
        // 高光弧（左上那道反光，黑胶的魂）
        DrawArc(c, r * 0.93f, Mathf.Pi * 0.65f, Mathf.Pi * 1.02f, 48, new Color(1, 1, 1, 0.09f), r * 0.06f);

        // 中心方形封面：随盘旋转（网易云就是方封面贴在唱片中央）
        if (Cover != null)
        {
            float side = r * 0.72f;
            DrawSetTransform(c, angle, Vector2.One);
            DrawTextureRect(Cover, new Rect2(-side / 2, -side / 2, side, side), false);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
        else
        {
            DrawCircle(c, r * 0.36f, new Color(0.16f, 0.16f, 0.18f));
        }

        // 中孔 + 唱针压的一圈
        DrawCircle(c, r * 0.045f, new Color(0.93f, 0.93f, 0.95f));
    }
}

/// <summary>切歌小图标：Forward=true 画 ⏭（三角+竖条朝右），false 画 ⏮（水平镜像）</summary>
public partial class SkipGlyph : Control
{
    public bool Forward { get; set; } = true;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y;
        // 内容统一按 ⏭ 画；⏮ 用水平镜像翻出来
        if (!Forward)
            DrawSetTransform(new Vector2(w, 0), 0, new Vector2(-1, 1));

        var white = Colors.White;
        DrawColoredPolygon(new Vector2[]
        {
            new(w * 0.22f, h * 0.32f),
            new(w * 0.22f, h * 0.68f),
            new(w * 0.54f, h * 0.50f),
        }, white);
        DrawRect(new Rect2(w * 0.66f, h * 0.32f, w * 0.09f, h * 0.36f), white);

        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}

// ==================== 相册 ====================

/// <summary>纪念相册：按进度解锁的剧情静帧与纪念物，带日期、注脚、进度和大图。</summary>
public partial class AlbumAppPage : PhoneAppPage
{
    private static readonly Color HeaderGrey = new(0.16f, 0.17f, 0.20f);

    private Control viewer;
    private TextureRect viewerImage;
    private Label viewerCaption;
    private Label viewerDate;
    private Label progressLabel;
    private GridContainer grid;
    private readonly List<PhoneData.PhotoEntry> photos = new();

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var (_, box, _) = MakeHeader(HeaderGrey);
        AddBackAndTitle(box, PhoneData.App("album")?.Name ?? DataStore.Text("phone.fallback_album"), Colors.White);

        progressLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        progressLabel.AddThemeFontSizeOverride("font_size", 20);
        progressLabel.AddThemeColorOverride("font_color", new Color(0.38f, 0.38f, 0.42f));
        progressLabel.AnchorRight = 1f;
        progressLabel.OffsetTop = 100;
        progressLabel.OffsetBottom = 128;
        AddChild(progressLabel);

        var scrapBtn = new Button
        {
            Text = "做一页手账",
            FocusMode = FocusModeEnum.All,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        scrapBtn.AddThemeFontSizeOverride("font_size", 20);
        scrapBtn.AddThemeColorOverride("font_color", new Color(0.28f, 0.18f, 0.10f));
        var scrapIdle = new StyleBoxFlat { BgColor = new Color(0.96f, 0.86f, 0.68f, 0.96f) };
        scrapIdle.SetCornerRadiusAll(12);
        scrapIdle.ContentMarginLeft = scrapIdle.ContentMarginRight = 16;
        scrapIdle.ContentMarginTop = scrapIdle.ContentMarginBottom = 6;
        var scrapHover = new StyleBoxFlat { BgColor = new Color(0.98f, 0.90f, 0.74f, 1f) };
        scrapHover.SetCornerRadiusAll(12);
        scrapHover.ContentMarginLeft = scrapHover.ContentMarginRight = 16;
        scrapHover.ContentMarginTop = scrapHover.ContentMarginBottom = 6;
        scrapBtn.AddThemeStyleboxOverride("normal", scrapIdle);
        scrapBtn.AddThemeStyleboxOverride("hover", scrapHover);
        scrapBtn.AddThemeStyleboxOverride("pressed", scrapHover);
        scrapBtn.AddThemeStyleboxOverride("focus", scrapIdle);
        scrapBtn.AnchorLeft = 0.5f;
        scrapBtn.AnchorRight = 0.5f;
        scrapBtn.OffsetLeft = -110;
        scrapBtn.OffsetRight = 110;
        scrapBtn.OffsetTop = 130;
        scrapBtn.OffsetBottom = 168;
        scrapBtn.Pressed += OpenScrapbook;
        AddChild(scrapBtn);

        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.AnchorRight = 1f;
        pad.AnchorBottom = 1f;
        pad.OffsetTop = 176;
        pad.OffsetBottom = -18;
        pad.GrowHorizontal = GrowDirection.Both;
        pad.GrowVertical = GrowDirection.Both;
        pad.AddThemeConstantOverride("margin_left", 46);
        pad.AddThemeConstantOverride("margin_right", 46);
        AddChild(pad);

        var scroll = new ScrollContainer { MouseFilter = MouseFilterEnum.Stop };
        scroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pad.AddChild(scroll);

        grid = new GridContainer { Columns = 3, MouseFilter = MouseFilterEnum.Ignore };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        scroll.AddChild(grid);

        BuildViewer();
        Rebuild();
    }

    public override void OnShown() => Rebuild();

    private void Rebuild()
    {
        MemoryAlbum.Backfill();
        photos.Clear();
        foreach (var child in grid.GetChildren())
            child.QueueFree();

        foreach (var photo in PhoneData.Data.Album)
        {
            if (!MemoryAlbum.IsVisible(photo))
                continue;
            photos.Add(photo);
        }

        progressLabel.Text = string.Format(DataStore.Text("phone.album.progress"), photos.Count, PhoneData.Data.Album.Count);

        for (int i = 0; i < photos.Count; i++)
        {
            int idx = i;
            var p = photos[i];
            var tile = new Button
            {
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(214, 214),
            };
            var empty = new StyleBoxEmpty();
            var hover = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.10f) };
            hover.SetCornerRadiusAll(14);
            var pressedSb = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.18f) };
            pressedSb.SetCornerRadiusAll(14);
            tile.AddThemeStyleboxOverride("normal", empty);
            tile.AddThemeStyleboxOverride("hover", hover);
            tile.AddThemeStyleboxOverride("pressed", pressedSb);
            tile.AddThemeStyleboxOverride("focus", empty);
            tile.Pressed += () => OpenViewer(idx);

            if (!string.IsNullOrEmpty(p.Photo) && ResourceLoader.Exists(p.Photo))
            {
                var tex = new TextureRect
                {
                    Texture = GD.Load<Texture2D>(p.Photo),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                tex.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                tex.Material = ChatOverlay.MakeMaskMaterial(214, 214, 14);
                tile.AddChild(tex);
            }
            grid.AddChild(tile);
        }
    }

    private void BuildViewer()
    {
        viewer = new Control { MouseFilter = MouseFilterEnum.Stop, Visible = false };
        viewer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(viewer);

        var dark = new ColorRect
        {
            Color = new Color(0.04f, 0.04f, 0.06f, 0.97f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        dark.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        dark.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                AcceptEvent();
                CloseViewer();
            }
        };
        viewer.AddChild(dark);

        viewerImage = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        viewerImage.AnchorRight = 1f;
        viewerImage.AnchorBottom = 1f;
        viewerImage.OffsetLeft = 42;
        viewerImage.OffsetTop = 120;
        viewerImage.OffsetRight = -42;
        viewerImage.OffsetBottom = -258;
        viewerImage.GrowHorizontal = GrowDirection.Both;
        viewerImage.GrowVertical = GrowDirection.Both;
        viewer.AddChild(viewerImage);

        viewerCaption = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        viewerCaption.AddThemeFontSizeOverride("font_size", 26);
        viewerCaption.AddThemeColorOverride("font_color", new Color(0.97f, 0.96f, 0.94f));
        viewerCaption.AnchorLeft = 0.5f;
        viewerCaption.AnchorRight = 0.5f;
        viewerCaption.AnchorTop = 1f;
        viewerCaption.AnchorBottom = 1f;
        viewerCaption.OffsetLeft = -320;
        viewerCaption.OffsetRight = 320;
        viewerCaption.OffsetTop = -226;
        viewerCaption.OffsetBottom = -140;
        viewerCaption.GrowHorizontal = GrowDirection.Both;
        viewerCaption.GrowVertical = GrowDirection.Begin;
        viewer.AddChild(viewerCaption);

        viewerDate = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        viewerDate.AddThemeFontSizeOverride("font_size", 20);
        viewerDate.AddThemeColorOverride("font_color", new Color(0.78f, 0.76f, 0.70f));
        viewerDate.AnchorLeft = 0.5f;
        viewerDate.AnchorRight = 0.5f;
        viewerDate.AnchorTop = 1f;
        viewerDate.AnchorBottom = 1f;
        viewerDate.OffsetLeft = -320;
        viewerDate.OffsetRight = 320;
        viewerDate.OffsetTop = -250;
        viewerDate.OffsetBottom = -222;
        viewerDate.GrowHorizontal = GrowDirection.Both;
        viewerDate.GrowVertical = GrowDirection.Begin;
        viewer.AddChild(viewerDate);

        var hint = new Label
        {
            Text = DataStore.Text("phone.album.viewer_hint"),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        hint.AddThemeFontSizeOverride("font_size", 20);
        hint.AddThemeColorOverride("font_color", new Color(0.70f, 0.70f, 0.74f));
        hint.AnchorLeft = 0.5f;
        hint.AnchorRight = 0.5f;
        hint.AnchorTop = 1f;
        hint.AnchorBottom = 1f;
        hint.OffsetLeft = -200;
        hint.OffsetRight = 200;
        hint.OffsetTop = -104;
        hint.OffsetBottom = -64;
        hint.GrowHorizontal = GrowDirection.Both;
        hint.GrowVertical = GrowDirection.Begin;
        viewer.AddChild(hint);
    }

    private void OpenViewer(int index)
    {
        if (index < 0 || index >= photos.Count)
            return;
        var p = photos[index];
        viewerImage.Texture = !string.IsNullOrEmpty(p.Photo) && ResourceLoader.Exists(p.Photo)
            ? GD.Load<Texture2D>(p.Photo)
            : null;
        viewerCaption.Text = p.Caption;
        viewerDate.Text = string.IsNullOrEmpty(p.Date) ? "" : p.Date;
        viewer.Visible = true;
        viewer.Modulate = new Color(1, 1, 1, 0);
        CreateTween().TweenProperty(viewer, "modulate:a", 1f, 0.16);
    }

    private void CloseViewer()
    {
        viewer.Visible = false;
    }

    public override bool GoBack()
    {
        if (viewer != null && viewer.Visible)
        {
            CloseViewer();
            return true;
        }
        var host = ScrapbookHost();
        var scrap = host?.GetNodeOrNull<Control>("ScrapbookOverlay");
        if (scrap != null)
        {
            scrap.QueueFree();
            return true;
        }
        return false;
    }

    private void OpenScrapbook()
    {
        var host = ScrapbookHost();
        if (host == null)
        {
            Toast("这会儿打不开手账。");
            return;
        }
        ScrapbookOverlay.Show(host);
    }

    private Control ScrapbookHost()
    {
        if (GetTree()?.CurrentScene is Control scene)
            return scene;
        Node n = this;
        Control last = this;
        while (n != null)
        {
            if (n is Control c)
                last = c;
            n = n.GetParent();
        }
        return last;
    }
}

// ==================== QQ邮箱 ====================

/// <summary>QQ邮箱：收件箱列表 → 点开读信（读过的小蓝点会消）</summary>
public partial class MailAppPage : PhoneAppPage
{
    private static readonly Color QqBlue = new(0.180f, 0.486f, 0.839f); // #2E7CD6
    private static readonly Color MailDark = new(0.13f, 0.13f, 0.15f);
    private static readonly Color MailGrey = new(0.55f, 0.55f, 0.58f);

    /// <summary>读过哪些信（本局内记得：from|subject）</summary>
    private static readonly HashSet<string> readKeys = new();

    public static void ResetSessionState() => readKeys.Clear();

    private Control listView;
    private VBoxContainer listBox;
    private Control detailView;
    private Label dSubject;
    private Label dMeta;
    private VBoxContainer dBody;
    private bool detailOpen;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var (_, box, _) = MakeHeader(QqBlue);
        AddBackAndTitle(box, PhoneData.App("mail")?.Name ?? DataStore.Text("phone.fallback_mail"), Colors.White);

        // ---- 列表视图 ----
        listView = new Control { MouseFilter = MouseFilterEnum.Ignore };
        listView.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        listView.OffsetTop = 116;
        AddChild(listView);

        listBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        listBox.AddThemeConstantOverride("separation", 14);
        // 包一层边距 + 铺满（listView 是普通 Control 不是容器，光 WrapMargin 不会撑开宽度）
        var listWrap = UiKit.WrapMargin(listBox, 26, 0, 26, 20);
        listWrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        listView.AddChild(listWrap);

        // ---- 详情视图 ----
        detailView = new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        detailView.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        detailView.OffsetTop = 116;
        AddChild(detailView);

        var dcol = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        dcol.AddThemeConstantOverride("separation", 14);
        var dWrap = UiKit.WrapMargin(dcol, 40, 8, 40, 28);
        dWrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        detailView.AddChild(dWrap);

        dSubject = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore };
        dSubject.AddThemeFontSizeOverride("font_size", 32);
        dSubject.AddThemeColorOverride("font_color", MailDark);
        dcol.AddChild(dSubject);

        dMeta = new Label { MouseFilter = MouseFilterEnum.Ignore };
        dMeta.AddThemeFontSizeOverride("font_size", 22);
        dMeta.AddThemeColorOverride("font_color", MailGrey);
        dcol.AddChild(dMeta);

        var sep = new ColorRect { Color = new Color(0, 0, 0, 0.08f), MouseFilter = MouseFilterEnum.Ignore };
        sep.CustomMinimumSize = new Vector2(0, 1);
        dcol.AddChild(sep);

        dBody = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        dBody.AddThemeConstantOverride("separation", 12);
        dcol.AddChild(dBody);

        RebuildList();
    }

    private static string MailKey(PhoneData.MailEntry m) => $"{m.From}|{m.Subject}";

    private void RebuildList()
    {
        foreach (var child in listBox.GetChildren())
        {
            if (child is Control c)
                c.Visible = false;
            child.QueueFree();
        }

        foreach (var m in PhoneData.Data.Mail)
        {
            var row = new Button
            {
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 126),
            };
            var normal = new StyleBoxFlat { BgColor = Colors.White };
            normal.SetCornerRadiusAll(16);
            normal.ShadowColor = new Color(0, 0, 0, 0.06f);
            normal.ShadowSize = 5;
            normal.ShadowOffset = new Vector2(0, 2);
            var hover = new StyleBoxFlat { BgColor = new Color(0.955f, 0.955f, 0.965f) };
            hover.SetCornerRadiusAll(16);
            var pressedSb = new StyleBoxFlat { BgColor = new Color(0.91f, 0.91f, 0.92f) };
            pressedSb.SetCornerRadiusAll(16);
            row.AddThemeStyleboxOverride("normal", normal);
            row.AddThemeStyleboxOverride("hover", hover);
            row.AddThemeStyleboxOverride("pressed", pressedSb);
            row.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            row.Pressed += () => OpenMail(m);
            UiSounds.Wire(row); // 行是动态建的，补挂音效
            listBox.AddChild(row);

            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            line.AddThemeConstantOverride("separation", 18);
            row.AddChild(UiKit.WrapMargin(line, 22, 16, 22, 16));

            bool unread = m.Unread && !readKeys.Contains(MailKey(m));
            var dot = new PanelContainer
            {
                MouseFilter = MouseFilterEnum.Ignore,
                Visible = unread,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                CustomMinimumSize = new Vector2(14, 14),
            };
            var dotStyle = new StyleBoxFlat { BgColor = QqBlue };
            dotStyle.SetCornerRadiusAll(7);
            dot.AddThemeStyleboxOverride("panel", dotStyle);
            line.AddChild(dot);

            var col = new VBoxContainer
            {
                MouseFilter = MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            col.AddThemeConstantOverride("separation", 4);
            line.AddChild(col);

            var from = new Label { Text = m.From, MouseFilter = MouseFilterEnum.Ignore };
            from.AddThemeFontSizeOverride("font_size", 27);
            from.AddThemeColorOverride("font_color", MailDark);
            col.AddChild(from);

            var subject = new Label
            {
                Text = m.Subject,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            subject.AddThemeFontSizeOverride("font_size", 23);
            subject.AddThemeColorOverride("font_color", unread ? new Color(0.30f, 0.30f, 0.33f) : MailGrey);
            col.AddChild(subject);

            var time = new Label
            {
                Text = m.Time,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            time.AddThemeFontSizeOverride("font_size", 20);
            time.AddThemeColorOverride("font_color", MailGrey);
            line.AddChild(time);
        }
    }

    private void OpenMail(PhoneData.MailEntry m)
    {
        readKeys.Add(MailKey(m));
        dSubject.Text = m.Subject;
        dMeta.Text = $"{m.From} · {m.Time}";
        foreach (var c in dBody.GetChildren())
        {
            if (c is Control ctrl)
                ctrl.Visible = false;
            c.QueueFree();
        }
        foreach (var para in m.Body)
        {
            var l = new Label
            {
                Text = para,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            l.AddThemeFontSizeOverride("font_size", 26);
            l.AddThemeConstantOverride("line_spacing", 8);
            l.AddThemeColorOverride("font_color", new Color(0.16f, 0.16f, 0.18f));
            dBody.AddChild(l);
        }
        detailOpen = true;
        listView.Visible = false;
        detailView.Visible = true;
    }

    private void ShowList()
    {
        detailOpen = false;
        detailView.Visible = false;
        listView.Visible = true;
        RebuildList(); // 红点按最新已读状态重画
    }

    protected override void OnHeaderBack()
    {
        if (detailOpen)
        {
            ShowList();
            return;
        }
        RequestBack();
    }

    public override bool GoBack()
    {
        if (detailOpen)
        {
            ShowList();
            return true;
        }
        return false;
    }
}

// ==================== DeepSeek ====================

/// <summary>DeepSeek：选个问题问它，它"思考"一会儿再一字一字答</summary>
public partial class AiChatPage : PhoneAppPage
{
    private static readonly Color DeepBlue = new(0.239f, 0.357f, 0.878f); // #3D5BE0
    private static readonly Color AiTextColor = new(0.12f, 0.12f, 0.14f);

    private ScrollContainer scroll;
    private VBoxContainer rows;
    private PanelContainer thinkingChip;
    private Control thinkingRow;
    private Tween thinkingTween;
    private readonly List<Button> chips = new();
    private readonly List<bool> chipUsed = new();
    private PanelContainer inputBar;

    private bool thinking;
    private bool revealing;
    private Label revealLabel;
    private string revealFull = "";
    private float revealTimer;
    private int revealedChars;
    private const float CharsPerSecond = 46f;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var (_, box, _) = MakeHeader(DeepBlue);
        AddBackAndTitle(box, PhoneData.App("ai")?.Name ?? "问问", Colors.White);

        scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.AnchorRight = 1f;
        scroll.AnchorBottom = 1f;
        scroll.OffsetTop = 102;
        scroll.OffsetBottom = -128;
        scroll.GrowHorizontal = GrowDirection.Both;
        scroll.GrowVertical = GrowDirection.Both;
        AddChild(scroll);

        var pad = new MarginContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        pad.AddThemeConstantOverride("margin_left", 24);
        pad.AddThemeConstantOverride("margin_right", 24);
        pad.AddThemeConstantOverride("margin_top", 26);
        pad.AddThemeConstantOverride("margin_bottom", 20);
        scroll.AddChild(pad);

        rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 16);
        pad.AddChild(rows);

        // 开场白
        AppendAiBubble(PhoneData.Data.Ai.Greeting);

        // 提问快捷条
        var chipTitle = new Label
        {
            Text = DataStore.Text("phone.ai.chips_title"),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        chipTitle.AddThemeFontSizeOverride("font_size", 22);
        chipTitle.AddThemeColorOverride("font_color", new Color(0.45f, 0.45f, 0.5f));
        var chipTitlePad = UiKit.WrapMargin(chipTitle, 0, 8, 0, 0);
        rows.AddChild(chipTitlePad);

        var qs = PhoneData.Data.Ai.Questions;
        for (int i = 0; i < qs.Count; i++)
        {
            int idx = i;
            chipUsed.Add(false); // 与 qs 下标对齐（RefreshChips 按同一下标删"用过的"条）
            // 伏笔提问：到章节才出现（如「复合」之问 ch03 分手后才显示）
            if (!StoryClock.Reached(qs[i].After))
            {
                chips.Add(null); // 占位：跳过的提问也不能压缩下标，否则会删错条
                continue;
            }
            var chip = new Button
            {
                Text = qs[i].Q,
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0, 62),
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            };
            var normal = new StyleBoxFlat { BgColor = Colors.White };
            normal.SetCornerRadiusAll(18);
            normal.SetBorderWidthAll(1);
            normal.BorderColor = new Color(0.34f, 0.42f, 0.58f, 0.35f);
            var hover = new StyleBoxFlat { BgColor = new Color(0.93f, 0.95f, 0.99f) };
            hover.SetCornerRadiusAll(18);
            hover.SetBorderWidthAll(1);
            hover.BorderColor = new Color(0.34f, 0.42f, 0.58f, 0.5f);
            var pressedSb = new StyleBoxFlat { BgColor = new Color(0.87f, 0.90f, 0.96f) };
            pressedSb.SetCornerRadiusAll(18);
            chip.AddThemeStyleboxOverride("normal", normal);
            chip.AddThemeStyleboxOverride("hover", hover);
            chip.AddThemeStyleboxOverride("pressed", pressedSb);
            chip.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            chip.AddThemeFontSizeOverride("font_size", 24);
            chip.AddThemeColorOverride("font_color", new Color(0.34f, 0.42f, 0.58f));
            chip.Pressed += () => Ask(idx);
            rows.AddChild(chip);
            chips.Add(chip);
        }

        // ---- 假输入栏（点一下弹 toast）----
        inputBar = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        var inputStyle = new StyleBoxFlat { BgColor = Colors.White };
        inputStyle.SetCornerRadiusAll(22);
        inputStyle.ShadowColor = new Color(0, 0, 0, 0.08f);
        inputStyle.ShadowSize = 6;
        inputStyle.ShadowOffset = new Vector2(0, 2);
        inputBar.AddThemeStyleboxOverride("panel", inputStyle);
        inputBar.AnchorLeft = 0f;
        inputBar.AnchorRight = 1f;
        inputBar.AnchorTop = 1f;
        inputBar.AnchorBottom = 1f;
        inputBar.OffsetLeft = 24;
        inputBar.OffsetRight = -24;
        inputBar.OffsetTop = -112;
        inputBar.OffsetBottom = -30;
        inputBar.GrowHorizontal = GrowDirection.Both;
        inputBar.GrowVertical = GrowDirection.Begin;
        inputBar.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                AcceptEvent();
                Toast(DataStore.Text("phone.ai.input_toast"));
            }
        };
        AddChild(inputBar);

        var placeholder = new Label
        {
            Text = DataStore.Text("phone.ai.placeholder"),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        placeholder.AddThemeFontSizeOverride("font_size", 24);
        placeholder.AddThemeColorOverride("font_color", new Color(0.62f, 0.62f, 0.65f));
        inputBar.AddChild(UiKit.WrapMargin(placeholder, 22, 0, 22, 0));
    }

    // ---------- 消息 ----------

    private static Control MakeAiAvatar()
    {
        var avatar = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            CustomMinimumSize = new Vector2(52, 52),
        };
        var st = new StyleBoxFlat { BgColor = new Color(0.16f, 0.36f, 0.94f) };
        st.SetCornerRadiusAll(26);
        avatar.AddThemeStyleboxOverride("panel", st);
        var label = new Label
        {
            Text = DataStore.Text("phone.ai_initial"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 24);
        label.AddThemeColorOverride("font_color", Colors.White);
        avatar.AddChild(label);
        return avatar;
    }

    /// <summary>
    /// 按文字量给气泡定宽：宽了自动换行、窄了随字生长。
    /// 【坑】纯中文的 Autowrap Label 最小宽度≈一个字——空文本建出来的气泡
    /// 不打这个补丁就永远是一列竖条（打字机动画每帧都要重算）。
    /// </summary>
    private void FitBubbleWidth(Label label, string text)
    {
        float w = GetThemeDefaultFont()
            .GetStringSize(text, HorizontalAlignment.Left, -1, 26).X;
        label.CustomMinimumSize = new Vector2(Mathf.Min(w + 4f, 540f), 0);
    }

    private (PanelContainer bubble, Label label) MakeBubble(string text, bool mine)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 26);
        label.AddThemeConstantOverride("line_spacing", 6);
        label.AddThemeColorOverride("font_color", mine ? Colors.White : AiTextColor);
        FitBubbleWidth(label, text);

        var bubble = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
        };
        var style = new StyleBoxFlat { BgColor = mine ? DeepBlue : Colors.White };
        style.SetCornerRadiusAll(16);
        style.ContentMarginLeft = 20;
        style.ContentMarginRight = 20;
        style.ContentMarginTop = 14;
        style.ContentMarginBottom = 14;
        if (mine)
            style.CornerRadiusTopRight = 4;
        else
            style.CornerRadiusTopLeft = 4;
        style.ShadowColor = new Color(0, 0, 0, 0.08f);
        style.ShadowSize = 3;
        style.ShadowOffset = new Vector2(0, 1);
        bubble.AddThemeStyleboxOverride("panel", style);
        bubble.AddChild(label);
        return (bubble, label);
    }

    private Label AppendAiBubble(string text)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 12);
        row.AddChild(MakeAiAvatar());
        var (bubble, label) = MakeBubble(text, false);
        row.AddChild(bubble);
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        rows.AddChild(row);
        return label;
    }

    private void AppendMineBubble(string text)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 12);
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        var (bubble, _) = MakeBubble(text, true);
        row.AddChild(bubble);
        rows.AddChild(row);
    }

    // ---------- 问与答 ----------

    private void Ask(int index)
    {
        if (thinking || revealing)
            return;
        var qs = PhoneData.Data.Ai.Questions;
        if (index < 0 || index >= qs.Count)
            return;

        thinking = true;
        chipUsed[index] = true;
        RefreshChips();

        var q = qs[index];
        AppendMineBubble(q.Q);
        ShowThinking();
        ScrollDownSoon();

        GetTree().CreateTimer(0.9).Timeout += () =>
        {
            if (!IsInsideTree())
                return;
            HideThinking();
            thinking = false;

            string full = q.A ?? "";
            var label = AppendAiBubble("");
            revealLabel = label;
            revealFull = full;
            revealedChars = 0;
            revealTimer = 0f;
            revealing = full.Length > 0;
            RefreshChips();
        };
    }

    private void ShowThinking()
    {
        thinkingRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        ((HBoxContainer)thinkingRow).AddThemeConstantOverride("separation", 12);
        thinkingRow.AddChild(MakeAiAvatar());

        thinkingChip = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
        };
        var style = new StyleBoxFlat { BgColor = Colors.White };
        style.SetCornerRadiusAll(16);
        style.ContentMarginLeft = 20;
        style.ContentMarginRight = 20;
        style.ContentMarginTop = 13;
        style.ContentMarginBottom = 13;
        thinkingChip.AddThemeStyleboxOverride("panel", style);
        var label = new Label
        {
            Text = DataStore.Text("phone.ai.thinking"),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 24);
        label.AddThemeColorOverride("font_color", new Color(0.5f, 0.5f, 0.55f));
        thinkingChip.AddChild(label);
        thinkingRow.AddChild(thinkingChip);
        thinkingRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        rows.AddChild(thinkingRow);

        thinkingTween?.Kill();
        thinkingTween = CreateTween();
        thinkingTween.SetLoops(-1);
        thinkingTween.TweenProperty(thinkingChip, "modulate:a", 0.5f, 0.5).SetTrans(Tween.TransitionType.Sine);
        thinkingTween.TweenProperty(thinkingChip, "modulate:a", 1f, 0.5).SetTrans(Tween.TransitionType.Sine);
    }

    private void HideThinking()
    {
        thinkingTween?.Kill();
        thinkingTween = null;
        if (thinkingRow != null)
        {
            thinkingRow.Visible = false;
            thinkingRow.QueueFree();
            thinkingRow = null;
        }
        thinkingChip = null;
    }

    private void RefreshChips()
    {
        bool busy = thinking || revealing;
        for (int i = 0; i < chips.Count; i++)
        {
            var chip = chips[i];
            if (chip == null || !IsInstanceValid(chip))
                continue;
            bool used = i < chipUsed.Count && chipUsed[i];
            if (used)
            {
                // 问过的建议直接收走，不留灰色死条
                rows.RemoveChild(chip);
                chip.QueueFree();
                chips[i] = null;
                continue;
            }
            // 思考/逐字期间只是不接点击，外观保持原样，避免整排变灰
            chip.Disabled = false;
            chip.MouseFilter = busy ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
        }
    }

    private void ScrollDownSoon()
    {
        GetTree().CreateTimer(0.05).Timeout += () =>
        {
            if (IsInsideTree() && scroll != null)
                scroll.ScrollVertical = (int)scroll.GetVScrollBar().MaxValue;
        };
    }

    public override void OnShown() => ScrollDownSoon();

    public override void _Process(double delta)
    {
        if (!revealing || revealLabel == null)
            return;
        revealTimer += (float)delta;
        int target = Mathf.Min(revealFull.Length, (int)(revealTimer * CharsPerSecond));
        if (target != revealedChars)
        {
            revealedChars = target;
            revealLabel.Text = revealFull.Substring(0, revealedChars);
            FitBubbleWidth(revealLabel, revealLabel.Text); // 气泡跟着字数长
            if (revealedChars % 10 == 0)
                scroll.ScrollVertical = (int)scroll.GetVScrollBar().MaxValue;
        }
        if (revealedChars >= revealFull.Length)
        {
            revealing = false;
            revealLabel = null;
            RefreshChips();
            ScrollDownSoon();
        }
    }

    public override bool GoBack()
    {
        if (revealing)
        {
            // 别急着走：先把这句一次说完
            revealedChars = revealFull.Length;
            revealLabel.Text = revealFull;
            FitBubbleWidth(revealLabel, revealFull);
            revealing = false;
            revealLabel = null;
            RefreshChips();
            return true;
        }
        return false;
    }
}

// ==================== 百度（搜索历史） ====================

/// <summary>
/// 百度做实：不是搜索框，是一份"半夜搜过什么"的历史。
/// 搜过什么跟着剧情长——人到哪一章，心事就搜到哪一章。
/// </summary>
public partial class SearchAppPage : PhoneAppPage
{
    private static readonly Color BaiduBlue = new(0.16f, 0.20f, 0.85f);
    private static readonly Color InkDark = new(0.13f, 0.13f, 0.15f);
    private static readonly Color InkGrey = new(0.55f, 0.55f, 0.58f);

    private VBoxContainer listBox;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var (_, box, _) = MakeHeader(BaiduBlue);
        AddBackAndTitle(box, PhoneData.App("baidu")?.Name ?? "搜索", Colors.White);

        var scroll = new ScrollContainer { MouseFilter = MouseFilterEnum.Stop };
        scroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        scroll.OffsetTop = 116;
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        AddChild(scroll);

        listBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        listBox.AddThemeConstantOverride("separation", 14);
        var wrap = UiKit.WrapMargin(listBox, 26, 0, 26, 20);
        wrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        scroll.AddChild(wrap);

        Rebuild();
    }

    public override void OnShown() => Rebuild();

    private void Rebuild()
    {
        if (listBox == null)
            return;
        foreach (var child in listBox.GetChildren())
            child.QueueFree();

        int chapter = GameManager.Instance?.StoryChapter ?? 0;
        var visible = new List<PhoneData.SearchEntry>();
        foreach (var e in PhoneData.Data.Search)
            if (e.AfterChapter <= chapter)
                visible.Add(e);
        visible.Reverse(); // 最近搜的在最上面

        var head = new Label
        {
            Text = DataStore.Text("phone.search_history"),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        head.AddThemeFontSizeOverride("font_size", 24);
        head.AddThemeColorOverride("font_color", InkGrey);
        listBox.AddChild(head);

        if (visible.Count == 0)
        {
            var empty = new Label { Text = DataStore.Text("phone.search_empty"), MouseFilter = MouseFilterEnum.Ignore };
            empty.AddThemeFontSizeOverride("font_size", 22);
            empty.AddThemeColorOverride("font_color", InkGrey);
            listBox.AddChild(empty);
            return;
        }

        foreach (var e in visible)
        {
            var row = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 2);

            var q = new Label
            {
                Text = "⌕ " + e.Query,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            q.AddThemeFontSizeOverride("font_size", 26);
            q.AddThemeColorOverride("font_color", InkDark);
            row.AddChild(q);

            if (!string.IsNullOrEmpty(e.Note))
            {
                var n = new Label
                {
                    Text = e.Note,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                n.AddThemeFontSizeOverride("font_size", 20);
                n.AddThemeColorOverride("font_color", InkGrey);
                row.AddChild(n);
            }

            listBox.AddChild(row);

            var sep = new ColorRect { Color = new Color(0, 0, 0, 0.06f), MouseFilter = MouseFilterEnum.Ignore };
            sep.CustomMinimumSize = new Vector2(0, 1);
            listBox.AddChild(sep);
        }

        var foot = new Label
        {
            Text = DataStore.Text("phone.search_footer"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        foot.AddThemeFontSizeOverride("font_size", 20);
        foot.AddThemeColorOverride("font_color", InkGrey);
        listBox.AddChild(foot);
    }
}

// ==================== 演示页（抖音/支付宝/美团/小红书/淘宝） ====================

/// <summary>演示 App：换个头像板 + 几行彩蛋文案，看看就好</summary>
public partial class DemoAppPage : PhoneAppPage
{
    private StyleBoxFlat headerStyle;
    private Label titleLabel;
    private Control bodyHost;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var (_, box, style) = MakeHeader(new Color(0.30f, 0.30f, 0.35f));
        headerStyle = style;
        titleLabel = AddBackAndTitle(box, "", Colors.White);

        bodyHost = new Control { MouseFilter = MouseFilterEnum.Ignore };
        bodyHost.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        bodyHost.OffsetTop = 100;
        AddChild(bodyHost);
    }

    /// <summary>按桌面点进来的 App 定义整页刷新</summary>
    public void Open(PhoneData.AppEntry def)
    {
        if (def == null)
            return;

        var baseColor = PhoneData.ParseColor(def.Color);
        headerStyle.BgColor = baseColor.Darkened(0.30f);
        titleLabel.Text = def.Name;

        foreach (var c in bodyHost.GetChildren())
        {
            if (c is Control ctrl)
                ctrl.Visible = false;
            c.QueueFree();
        }

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 26);
        // 铺满 bodyHost（普通 Control）；不锚定的话整列会缩成最小宽度挤在左上角
        var bodyWrap = UiKit.WrapMargin(col, 56, 36, 56, 28);
        bodyWrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        bodyHost.AddChild(bodyWrap);

        col.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });

        // 大图标块
        var tileWrap = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddChild(tileWrap);
        var tile = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(148, 148) };
        var tileStyle = new StyleBoxFlat { BgColor = baseColor };
        tileStyle.SetCornerRadiusAll(36);
        tileStyle.ShadowColor = new Color(0, 0, 0, 0.15f);
        tileStyle.ShadowSize = 10;
        tileStyle.ShadowOffset = new Vector2(0, 4);
        tile.AddThemeStyleboxOverride("panel", tileStyle);
        tileWrap.AddChild(tile);
        var glyph = new Label
        {
            Text = def.Glyph,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        glyph.AddThemeFontSizeOverride("font_size", 66);
        glyph.AddThemeColorOverride("font_color", def.DarkGlyph ? new Color(0.15f, 0.12f, 0.06f) : Colors.White);
        tile.AddChild(glyph);

        // 彩蛋文案卡
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var cardStyle = new StyleBoxFlat { BgColor = Colors.White };
        cardStyle.SetCornerRadiusAll(20);
        cardStyle.ShadowColor = new Color(0, 0, 0, 0.08f);
        cardStyle.ShadowSize = 6;
        cardStyle.ShadowOffset = new Vector2(0, 3);
        card.AddThemeStyleboxOverride("panel", cardStyle);
        col.AddChild(card);

        var linesBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        linesBox.AddThemeConstantOverride("separation", 14);
        card.AddChild(UiKit.WrapMargin(linesBox, 28, 24, 28, 24));
        foreach (var line in def.Lines)
        {
            var l = new Label
            {
                Text = line,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            l.AddThemeFontSizeOverride("font_size", 26);
            l.AddThemeConstantOverride("line_spacing", 8);
            l.AddThemeColorOverride("font_color", new Color(0.16f, 0.16f, 0.18f));
            linesBox.AddChild(l);
        }

        // 「关系」App：一期养成总览（现女/前女/社交/自我 + 今日任务）
        if (def.Id == "relations")
        {
            GameManager.Instance?.MarkPageSeen("relations_app");
            // 清掉上面的演示文案卡，改挂养成面板
            foreach (var c in bodyHost.GetChildren())
                (c as Node)?.QueueFree();
            CultivatePanel.FillPhoneBody(bodyHost, requestRefresh: () => Open(def));
            return;
        }

        // 「开始懂了」App：静态文案之外摆真实数据 —— 当前阶段、到下一阶段的进度、逐章曲线点
        if (def.Id == "growth")
        {
            GameManager.Instance?.MarkPageSeen("growth_app"); // 看过了，桌面红点消掉
            AddGrowthCard(linesBox);
        }

        // 「她记得」App：你做过的事，她那边都记着账——随剧情一条一条解锁
        if (def.Id == "remembers")
        {
            // 打开即消红点：记下当前已解锁条数
            int unlockedNow = CountUnlockedRemembers();
            GameManager.Instance?.MarkPageSeen("remembers_app");
            GameManager.Instance?.RecordChoice("remembers_seen_count", unlockedNow);
            AddRemembersCard(linesBox);
        }

        // 「他记得」：与她记得对称的便签账本
        if (def.Id == "he_remembers")
        {
            int unlockedNow = CountUnlockedHeRemembers();
            GameManager.Instance?.MarkPageSeen("he_remembers_app");
            GameManager.Instance?.RecordChoice("he_remembers_seen_count", unlockedNow);
            AddHeRemembersCard(linesBox);
        }

        // 页脚小字
        var footer = new Label
        {
            Text = DataStore.Text("phone.demo_footer"),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        footer.AddThemeFontSizeOverride("font_size", 20);
        footer.AddThemeColorOverride("font_color", new Color(0.58f, 0.58f, 0.62f));
        col.AddChild(footer);

        col.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
    }

    private class RememberEntry
    {
        public string Title { get; set; } = "";
        public string Text { get; set; } = "";
        public string Choice { get; set; } = "";
        /// <summary>-1 = 选过就行；-2 = 选过且不是 99（沉默那条单列）；其它 = 必须是这个值</summary>
        public int Value { get; set; } = -1;
        public string Where { get; set; } = "";
    }

    private class RemembersFile
    {
        public System.Collections.Generic.List<RememberEntry> Entries { get; set; } = new();
    }

    /// <summary>「她记得」已解锁条数（桌面红点与打开消点共用）</summary>
    public static int CountUnlockedRemembers()
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return 0;
        var file = DataStore.LoadJson<RemembersFile>("res://data/text/she_remembers.json") ?? new RemembersFile();
        int unlocked = 0;
        foreach (var e in file.Entries)
        {
            int picked = string.IsNullOrEmpty(e.Choice) ? -1 : gm.GetChoice(e.Choice);
            bool open = picked >= 0 && (e.Value == -1 || (e.Value == -2 && picked != 99) || picked == e.Value);
            if (open)
                unlocked++;
        }
        return unlocked;
    }

    /// <summary>「她记得」账本：条目在 data/text/she_remembers.json，解锁看选择记录（含沉默 99）</summary>
    private void AddRemembersCard(VBoxContainer box)
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return;
        var file = DataStore.LoadJson<RemembersFile>("res://data/text/she_remembers.json") ?? new RemembersFile();

        Label Make(string text, int size, Color color)
        {
            var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore };
            l.AddThemeFontSizeOverride("font_size", size);
            l.AddThemeColorOverride("font_color", color);
            return l;
        }

        int unlocked = 0;
        foreach (var e in file.Entries)
        {
            int picked = string.IsNullOrEmpty(e.Choice) ? -1 : gm.GetChoice(e.Choice);
            bool open = picked >= 0 && (e.Value == -1 || (e.Value == -2 && picked != 99) || picked == e.Value);
            if (open)
            {
                unlocked++;
                box.AddChild(Make($"· {e.Title}", 24, new Color(0.16f, 0.16f, 0.18f)));
                box.AddChild(Make(e.Text, 21, new Color(0.42f, 0.38f, 0.34f)));
            }
            else
            {
                box.AddChild(Make("· 还没记下的事", 24, new Color(0.62f, 0.60f, 0.58f)));
                box.AddChild(Make(string.IsNullOrEmpty(e.Where) ? "走到该走到的时候，她自然会记起来。" : $"（{e.Where}——走到那儿，她就会记起来。）", 21, new Color(0.62f, 0.60f, 0.58f, 0.8f)));
            }
        }
        box.AddChild(Make($"她已经记下了 {unlocked} 件小事。", 21, new Color(0.45f, 0.45f, 0.48f)));
    }

    /// <summary>「他记得」已解锁条数</summary>
    public static int CountUnlockedHeRemembers()
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return 0;
        var file = DataStore.LoadJson<RemembersFile>("res://data/text/he_remembers.json") ?? new RemembersFile();
        int unlocked = 0;
        foreach (var e in file.Entries)
        {
            int picked = string.IsNullOrEmpty(e.Choice) ? -1 : gm.GetChoice(e.Choice);
            bool open = picked >= 0 && (e.Value == -1 || (e.Value == -2 && picked != 99) || picked == e.Value);
            if (open)
                unlocked++;
        }
        return unlocked;
    }

    private void AddHeRemembersCard(VBoxContainer box)
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return;
        var file = DataStore.LoadJson<RemembersFile>("res://data/text/he_remembers.json") ?? new RemembersFile();

        Label Make(string text, int size, Color color)
        {
            var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore };
            l.AddThemeFontSizeOverride("font_size", size);
            l.AddThemeColorOverride("font_color", color);
            return l;
        }

        int unlocked = 0;
        foreach (var e in file.Entries)
        {
            int picked = string.IsNullOrEmpty(e.Choice) ? -1 : gm.GetChoice(e.Choice);
            bool open = picked >= 0 && (e.Value == -1 || (e.Value == -2 && picked != 99) || picked == e.Value);
            if (open)
            {
                unlocked++;
                box.AddChild(Make($"· {e.Title}", 24, new Color(0.16f, 0.16f, 0.18f)));
                box.AddChild(Make(e.Text, 21, new Color(0.34f, 0.40f, 0.46f)));
            }
            else
            {
                box.AddChild(Make("· 还没写下的事", 24, new Color(0.62f, 0.60f, 0.58f)));
                box.AddChild(Make(string.IsNullOrEmpty(e.Where) ? "走到该停的时候，你自然会记一笔。" : $"（{e.Where}——走到那儿，你就会写下来。）", 21, new Color(0.62f, 0.60f, 0.58f, 0.8f)));
            }
        }
        box.AddChild(Make($"你已经记下了 {unlocked} 件小事。", 21, new Color(0.45f, 0.45f, 0.48f)));

        if (TravelScrapbook.HasAnyPage(gm))
        {
            var openBook = new Button
            {
                Text = DataStore.Text("phone.open_album"),
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            openBook.Pressed += () =>
            {
                var host = GetTree()?.CurrentScene as Control ?? this;
                TravelScrapbook.Open(host, markRead: true);
            };
            box.AddChild(openBook);
        }
    }

    /// <summary>成长卡（数值策划线）：阶段称号 + 进度条 + 五阶段台阶 + 逐章累计点，全是存档里的真数。</summary>
    private void AddGrowthCard(VBoxContainer box)
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return;
        var stage = NumericData.StageOf(gm.Growth);
        var next = NumericData.NextStage(gm.Growth);
        var ink = new Color(0.16f, 0.16f, 0.18f);
        var sub = new Color(0.45f, 0.45f, 0.48f);

        Label Make(string text, int size, Color color)
        {
            var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore };
            l.AddThemeFontSizeOverride("font_size", size);
            l.AddThemeColorOverride("font_color", color);
            return l;
        }

        box.AddChild(Make($"当前阶段 · 《{stage.Title}》", 30, ink));
        box.AddChild(Make(stage.Perk, 22, sub));
        box.AddChild(Make($"成长值 {gm.Growth}", 22, ink));
        box.AddChild(Make($"这一路已走 {GameManager.FormatPlayTime(gm.TotalPlaySeconds)}", 22, sub));

        var bar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 18),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        if (next == null)
        {
            bar.Value = 100;
            box.AddChild(bar);
            box.AddChild(Make("已经走到最后一格了。", 22, sub));
        }
        else
        {
            double span = Math.Max(1, next.Min - stage.Min);
            bar.Value = Math.Clamp((gm.Growth - stage.Min) / span * 100.0, 0, 100);
            box.AddChild(bar);
            box.AddChild(Make($"距《{next.Title}》还差 {next.Min - gm.Growth} 点（{next.Perk}）", 22, sub));
        }
        var bg = new StyleBoxFlat { BgColor = new Color(0.88f, 0.87f, 0.82f) };
        bg.SetCornerRadiusAll(9);
        var fill = new StyleBoxFlat { BgColor = new Color(0.48f, 0.61f, 0.43f) };
        fill.SetCornerRadiusAll(9);
        bar.AddThemeStyleboxOverride("background", bg);
        bar.AddThemeStyleboxOverride("fill", fill);

        var ladder = new List<string>();
        foreach (var s in NumericData.Data.Growth.Stages)
            ladder.Add(gm.Growth >= s.Min ? $"✓ 《{s.Title}》" : $"· 《{s.Title}》（{s.Min} 点起）");
        box.AddChild(Make(string.Join("\n", ladder), 22, ink));

        var pts = new List<string>();
        foreach (int ch in ChapterJump.StoryOrder)
            if (gm.HasChoice($"growth_curve_{ch}"))
                pts.Add($"{ChapterJump.DisplayName(ch)} · 累计 {gm.GetChoice($"growth_curve_{ch}")}");
        if (pts.Count > 0)
        {
            box.AddChild(Make("这一路的脚印", 24, ink));
            box.AddChild(Make(string.Join("\n", pts), 21, sub));
        }
        else
        {
            box.AddChild(Make("打完第一章，这里会留下第一个脚印。", 21, sub));
        }

        // 成就墙（中途也能看，不用等通关）：点亮的写名字，没点亮的只留一格
        box.AddChild(Make($"留下的印子 · {gm.AchievementCount} / {Achievements.All.Count}", 24, ink));
        var achLines = new List<string>();
        foreach (var def in Achievements.All)
            achLines.Add(gm.HasAchievement(def.Id) ? $"✓ 《{def.Name}》{def.Desc}" : "· 还没点亮的一格。");
        box.AddChild(Make(string.Join("\n", achLines), 21, sub));
    }
}

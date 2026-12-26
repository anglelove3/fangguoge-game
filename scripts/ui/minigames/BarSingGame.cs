using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 酒吧驻唱节拍：木吉他 / 人声拍点从远处走近，空格或点击跟拍。
/// 曲谱与文案全在 data/minigames/bar_sing.json。
/// </summary>
public partial class BarSingGame : Control
{
    private SidePlay.BarChart chart;
    private readonly List<NoteView> notes = new();
    private float time;
    private bool running;
    private bool finished;
    private int hits;
    private int perfects;
    private int judged;
    private Label titleLabel;
    private Label lyricLabel;
    private Label scoreLabel;
    private Label hintLabel;
    private Label resultLabel;
    private Button closeBtn;
    private ColorRect flash;
    private Action onClosed;
    private Texture2D stageBgTex;
    private Texture2D spotlightTex;
    private float spotlightPulse;

    private class NoteView
    {
        public SidePlay.BarNote Data;
        public bool Judged;
        public bool Hit;
    }

    public static void Show(Control host, Action closed = null)
    {
        var tree = host?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;
        if (tree.Root.GetNodeOrNull("BarSingLayer") != null)
            return;
        if (!SidePlay.BarOpen)
        {
            DialogueManager.Instance?.ShowMetaToast("还没走到", $"走到第 {SidePlay.Bar.FromChapter} 章后，酒吧驻唱会开门。");
            return;
        }
        var canvas = new CanvasLayer { Name = "BarSingLayer", Layer = 90 };
        tree.Root.AddChild(canvas);
        var game = new BarSingGame { onClosed = closed };
        game.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        canvas.AddChild(game);
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var charts = SidePlay.Bar.Charts;
        chart = charts != null && charts.Count > 0
            ? charts[(int)(GD.Randi() % (uint)charts.Count)]
            : new SidePlay.BarChart { Title = "空谱", Bars = new List<SidePlay.BarNote>() };
        foreach (var n in chart.Bars ?? new List<SidePlay.BarNote>())
            notes.Add(new NoteView { Data = n });

        titleLabel = MakeLabel(SidePlay.Bar.Title + " · " + chart.Title, 28, new Color(0.96f, 0.90f, 0.78f));
        titleLabel.Position = new Vector2(80, 36);
        titleLabel.Size = new Vector2(1400, 40);
        AddChild(titleLabel);

        var sub = MakeLabel(SidePlay.Bar.Subtitle, 18, new Color(0.78f, 0.70f, 0.58f));
        sub.Position = new Vector2(80, 82);
        sub.Size = new Vector2(1400, 32);
        AddChild(sub);

        lyricLabel = MakeLabel("", 26, new Color(0.98f, 0.94f, 0.84f));
        lyricLabel.HorizontalAlignment = HorizontalAlignment.Center;
        lyricLabel.Position = new Vector2(360, 200);
        lyricLabel.Size = new Vector2(1200, 48);
        AddChild(lyricLabel);

        scoreLabel = MakeLabel("跟拍 0 / 0", 20, new Color(0.90f, 0.82f, 0.64f));
        scoreLabel.Position = new Vector2(80, 980);
        scoreLabel.Size = new Vector2(600, 32);
        AddChild(scoreLabel);

        hintLabel = MakeLabel(SidePlay.Bar.KeysHint, 18, new Color(0.72f, 0.66f, 0.54f));
        hintLabel.Position = new Vector2(80, 1020);
        hintLabel.Size = new Vector2(900, 28);
        AddChild(hintLabel);

        resultLabel = MakeLabel("", 20, new Color(0.96f, 0.90f, 0.76f));
        resultLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        resultLabel.Position = new Vector2(360, 820);
        resultLabel.Size = new Vector2(1200, 120);
        resultLabel.Visible = false;
        AddChild(resultLabel);

        flash = new ColorRect { Color = new Color(1, 1, 1, 0), MouseFilter = MouseFilterEnum.Ignore };
        flash.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(flash);

        closeBtn = new Button { Text = "先下台" };
        PaperUi.StylePrimaryButton(closeBtn, 18);
        closeBtn.Position = new Vector2(1640, 980);
        closeBtn.Size = new Vector2(200, 48);
        closeBtn.Pressed += Close;
        AddChild(closeBtn);

        AudioManager.Instance?.PlayBgm(AudioManager.BgmPianoBetween, -18f, 1.2f);
        running = true;
        time = 0f;
        QueueRedraw();
        scoreLabel.Text = $"跟拍 0 / {notes.Count} · 完美 0";
    }

    public override void _Process(double delta)
    {
        if (!running || finished)
            return;
        time += (float)delta;
        float missAfter = SidePlay.Bar.HitWindow;
        foreach (var n in notes)
        {
            if (n.Judged)
                continue;
            if (time > n.Data.T + missAfter)
            {
                n.Judged = true;
                judged++;
            }
            if (!string.IsNullOrEmpty(n.Data.Lyric) && Mathf.Abs(time - n.Data.T) < 0.35f)
                lyricLabel.Text = n.Data.Lyric;
        }
        scoreLabel.Text = $"跟拍 {hits} / {notes.Count} · 完美 {perfects}";
        if (judged >= notes.Count && notes.Count > 0)
            Finish();
        if (spotlightPulse > 0f)
            spotlightPulse = Mathf.MoveToward(spotlightPulse, 0f, (float)delta * 0.7f);
        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (finished)
        {
            if (@event.IsActionPressed("ui_accept") || (@event is InputEventMouseButton mb && mb.Pressed))
                Close();
            return;
        }
        bool tap = @event.IsActionPressed("ui_accept")
            || (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Space)
            || (@event is InputEventMouseButton mouse && mouse.Pressed && mouse.ButtonIndex == MouseButton.Left);
        if (!tap)
        {
            if (@event.IsActionPressed("ui_cancel"))
                Close();
            return;
        }
        TryHit();
        GetViewport().SetInputAsHandled();
    }

    public override void _Draw()
    {
        float w = Size.X;
        float h = Size.Y;
        EnsureStageArt();
        if (stageBgTex != null)
            DrawTextureRect(stageBgTex, new Rect2(Vector2.Zero, Size), false);
        else
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.10f, 0.08f, 0.07f, 0.96f));
        if (spotlightTex != null)
        {
            float glow = 0.50f + spotlightPulse;
            DrawTextureRect(spotlightTex, new Rect2(Vector2.Zero, Size), false, new Color(1, 1, 1, glow));
        }
        spotlightPulse = Mathf.MoveToward(spotlightPulse, 0f, 0.02f);
        float hitY = h * 0.68f;
        DrawLine(new Vector2(w * 0.22f, hitY), new Vector2(w * 0.78f, hitY), new Color(0.92f, 0.78f, 0.46f, 0.85f), 3f);
        DrawCircle(new Vector2(w * 0.38f, hitY), 18f, new Color(0.86f, 0.62f, 0.32f, 0.9f));
        DrawCircle(new Vector2(w * 0.62f, hitY), 18f, new Color(0.72f, 0.78f, 0.86f, 0.9f));

        float approach = Mathf.Max(0.4f, SidePlay.Bar.Approach);
        foreach (var n in notes)
        {
            if (n.Judged && !n.Hit)
                continue;
            float dt = n.Data.T - time;
            if (dt > approach || dt < -0.25f)
                continue;
            float k = 1f - Mathf.Clamp(dt / approach, 0f, 1f);
            float y = Mathf.Lerp(h * 0.22f, hitY, k);
            float x = n.Data.Lane == 0 ? w * 0.38f : w * 0.62f;
            var col = n.Hit
                ? new Color(0.62f, 0.86f, 0.58f, 0.9f)
                : n.Data.Lane == 0
                    ? new Color(0.92f, 0.70f, 0.36f, 0.95f)
                    : new Color(0.78f, 0.84f, 0.92f, 0.95f);
            DrawCircle(new Vector2(x, y), 16f + 6f * k, col);
        }
    }

    private void TryHit()
    {
        NoteView best = null;
        float bestAbs = 99f;
        foreach (var n in notes)
        {
            if (n.Judged)
                continue;
            float d = Mathf.Abs(time - n.Data.T);
            if (d < bestAbs)
            {
                bestAbs = d;
                best = n;
            }
        }
        if (best == null || bestAbs > SidePlay.Bar.HitWindow)
        {
            AudioManager.Instance?.PlaySfx(AudioManager.SfxTick, -16f);
            Pulse(new Color(0.6f, 0.2f, 0.16f, 0.18f));
            return;
        }
        best.Judged = true;
        best.Hit = true;
        judged++;
        hits++;
        bool perfect = bestAbs <= SidePlay.Bar.PerfectWindow;
        if (perfect)
            perfects++;
        AudioManager.Instance?.PlaySfx(perfect ? AudioManager.SfxConfirmSoft : AudioManager.SfxMetalTap, -10f, 0.04f);
        if (perfect)
            spotlightPulse = 0.22f;
        Pulse(perfect ? new Color(0.95f, 0.86f, 0.50f, 0.16f) : new Color(0.80f, 0.74f, 0.50f, 0.10f));
        if (!string.IsNullOrEmpty(best.Data.Lyric))
            lyricLabel.Text = best.Data.Lyric;
    }

    private void Finish()
    {
        if (finished)
            return;
        finished = true;
        running = false;
        string msg = SidePlay.SettleBar(GameManager.Instance, hits, notes.Count, perfects);
        resultLabel.Text = msg + "\n点一下或按空格离开";
        resultLabel.Visible = true;
        closeBtn.Text = "下台";
        DialogueManager.Instance?.ShowMetaToast("酒吧驻唱", msg.Replace("\n", " · "));
    }

    private void Close()
    {
        AudioManager.Instance?.PlayBgm(AudioManager.BgmSunTheme, -16f, 1.0f);
        var cb = onClosed;
        var layer = GetParent();
        QueueFree();
        layer?.QueueFree();
        cb?.Invoke();
    }

    private void EnsureStageArt()
    {
        if (stageBgTex != null || spotlightTex != null)
            return;
        if (ResourceLoader.Exists("res://assets/art/minigames/barsing/barsing_stage_bg.jpg"))
            stageBgTex = GD.Load<Texture2D>("res://assets/art/minigames/barsing/barsing_stage_bg.jpg");
        if (ResourceLoader.Exists("res://assets/art/minigames/barsing/barsing_spotlight_glow.png"))
            spotlightTex = GD.Load<Texture2D>("res://assets/art/minigames/barsing/barsing_spotlight_glow.png");
    }

    private void Pulse(Color c)
    {
        flash.Color = c;
        var tw = CreateTween();
        tw.TweenProperty(flash, "color:a", 0f, 0.18f);
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }
}

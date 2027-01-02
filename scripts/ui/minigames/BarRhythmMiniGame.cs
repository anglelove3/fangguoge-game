using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 晚风驻唱酒吧：手墨节奏条。暖琥珀吉他音符穿过墨色拍点区，空格 / 回车 / 点击跟拍。
/// </summary>
public partial class BarRhythmMiniGame : Control
{
    private const int BeatCount = 8;
    private const float Duration = 14f;
    private const float HitWindow = 0.16f;
    private const float PerfectWindow = 0.08f;

    private readonly List<BeatNote> notes = new();
    private float time;
    private bool running;
    private bool finished;
    private int hits;
    private int perfects;
    private int judged;
    private Label titleLabel;
    private Label hintLabel;
    private Label scoreLabel;
    private Label resultLabel;
    private RhythmTrack track;
    private Action<FreeDayMiniResult> onFinished;
    private bool qaAutoHit;

    private class BeatNote
    {
        public float T;
        public bool Judged;
        public bool Hit;
        public bool Perfect;
    }

    public static void Show(Control host, Action<FreeDayMiniResult> finished, bool qaAutoHit = false)
    {
        var tree = host?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;
        if (tree.Root.GetNodeOrNull("BarRhythmLayer") != null)
            return;
        var canvas = new CanvasLayer { Name = "BarRhythmLayer", Layer = 92 };
        tree.Root.AddChild(canvas);
        var game = new BarRhythmMiniGame { onFinished = finished, qaAutoHit = qaAutoHit };
        game.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        canvas.AddChild(game);
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        var paper = new ColorRect { Color = new Color(0.93f, 0.88f, 0.76f), MouseFilter = MouseFilterEnum.Ignore };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(paper);

        track = new RhythmTrack { MouseFilter = MouseFilterEnum.Ignore };
        track.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(track);

        for (int i = 0; i < BeatCount; i++)
            notes.Add(new BeatNote { T = 1.4f + i * 1.45f });

        titleLabel = MakeLabel("晚风驻唱酒吧 · 驻唱弹唱节奏条", 30, PaperUi.Ink);
        titleLabel.Position = new Vector2(80, 48);
        titleLabel.Size = new Vector2(1400, 44);
        AddChild(titleLabel);

        hintLabel = MakeLabel("暖琥珀音符走进墨线时，按空格、回车或点击。一共八拍。", 20, PaperUi.InkSoft);
        hintLabel.Position = new Vector2(80, 104);
        hintLabel.Size = new Vector2(1400, 36);
        AddChild(hintLabel);

        scoreLabel = MakeLabel("跟拍 0 / 8", 20, PaperUi.Accent);
        scoreLabel.Position = new Vector2(80, 980);
        scoreLabel.Size = new Vector2(700, 32);
        AddChild(scoreLabel);

        resultLabel = MakeLabel("", 22, PaperUi.Ink);
        resultLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        resultLabel.Position = new Vector2(360, 820);
        resultLabel.Size = new Vector2(1200, 100);
        resultLabel.Visible = false;
        AddChild(resultLabel);

        var skip = new Button { Text = "跳过演出", Position = new Vector2(1480, 48), Size = new Vector2(180, 48) };
        PaperUi.StyleGhostButton(skip, 18);
        skip.Pressed += () => Finish(true);
        AddChild(skip);

        var close = new Button { Text = "收下今晚", Position = new Vector2(1640, 980), Size = new Vector2(200, 48) };
        PaperUi.StylePrimaryButton(close, 18);
        close.Pressed += CloseOrFinish;
        close.Visible = false;
        close.Name = "CollectBtn";
        AddChild(close);

        running = true;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!running || finished)
            return;
        time += (float)delta;
        if (qaAutoHit)
        {
            foreach (var note in notes)
            {
                if (!note.Judged && Mathf.Abs(time - note.T) <= PerfectWindow)
                    TryHit();
            }
        }
        foreach (var note in notes)
        {
            if (note.Judged)
                continue;
            if (time > note.T + HitWindow)
            {
                note.Judged = true;
                judged++;
            }
        }
        scoreLabel.Text = $"跟拍 {hits} / {BeatCount} · 完美 {perfects}";
        if (judged >= BeatCount || time >= Duration)
            Finish(false);
        track?.QueueRedraw();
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
            || (@event is InputEventKey key && key.Pressed && !key.Echo && (key.Keycode == Key.Space || key.Keycode == Key.Enter))
            || (@event is InputEventMouseButton mouse && mouse.Pressed && mouse.ButtonIndex == MouseButton.Left);
        if (!tap)
            return;
        GetViewport().SetInputAsHandled();
        TryHit();
    }

    private void DrawTrack(CanvasItem canvas)
    {
        var area = new Rect2(160, 360, 1600, 220);
        canvas.DrawRect(area, new Color(0.96f, 0.92f, 0.82f, 0.95f), true);
        canvas.DrawRect(area, PaperUi.Border, false, 2f);
        float beatX = area.Position.X + area.Size.X * 0.78f;
        canvas.DrawRect(new Rect2(beatX - 18, area.Position.Y + 16, 36, area.Size.Y - 32), new Color(0.42f, 0.28f, 0.16f, 0.18f), true);
        canvas.DrawLine(new Vector2(beatX, area.Position.Y + 12), new Vector2(beatX, area.End.Y - 12), new Color(0.32f, 0.20f, 0.12f, 0.85f), 3f);

        foreach (var note in notes)
        {
            float travel = 2.1f;
            float start = note.T - travel;
            float u = Mathf.Clamp((time - start) / travel, 0f, 1.15f);
            float x = area.Position.X + 40 + u * (beatX - area.Position.X - 40);
            float y = area.Position.Y + area.Size.Y * 0.5f;
            var color = note.Judged
                ? (note.Perfect ? new Color(0.78f, 0.48f, 0.18f) : note.Hit ? new Color(0.70f, 0.52f, 0.28f) : new Color(0.62f, 0.52f, 0.42f, 0.45f))
                : new Color(0.86f, 0.58f, 0.22f);
            canvas.DrawCircle(new Vector2(x, y), 18, color);
            canvas.DrawCircle(new Vector2(x, y), 8, new Color(0.98f, 0.90f, 0.70f, 0.9f));
        }
    }

    private partial class RhythmTrack : Control
    {
        public override void _Draw()
        {
            if (GetParent() is BarRhythmMiniGame game)
                game.DrawTrack(this);
        }
    }

    public void DebugForceFinish(string grade = "完美演出")
    {
        hits = grade == "完美演出" ? 8 : grade == "稳健发挥" ? 5 : 2;
        perfects = grade == "完美演出" ? 7 : 2;
        judged = BeatCount;
        Finish(false);
    }

    private void TryHit()
    {
        BeatNote best = null;
        float bestAbs = 99f;
        foreach (var note in notes)
        {
            if (note.Judged)
                continue;
            float d = Mathf.Abs(time - note.T);
            if (d < bestAbs)
            {
                bestAbs = d;
                best = note;
            }
        }
        if (best == null || bestAbs > HitWindow)
            return;
        best.Judged = true;
        best.Hit = true;
        best.Perfect = bestAbs <= PerfectWindow;
        hits++;
        if (best.Perfect)
            perfects++;
        judged++;
        AudioManager.Instance?.PlaySfx(AudioManager.SfxClick, -12f);
    }

    private void CloseOrFinish()
    {
        if (!finished)
            Finish(false);
        else
            Close();
    }

    private void Finish(bool skipped)
    {
        if (finished)
            return;
        finished = true;
        running = false;
        var result = FreeDayMiniResult.Bar(hits, perfects, BeatCount, skipped);
        resultLabel.Visible = true;
        resultLabel.Text = $"{result.Grade}。{result.Note}";
        hintLabel.Text = "今晚这一段唱完了。";
        var collect = GetNodeOrNull<Button>("CollectBtn");
        if (collect != null)
            collect.Visible = true;
        onFinished?.Invoke(result);
        track?.QueueRedraw();
    }

    private void Close()
    {
        GetParent()?.QueueFree();
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}

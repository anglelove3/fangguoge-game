using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 江边骑行绿道：十二秒侧视骑行。上下或 W/S 换道，躲开水洼与行人，接住江岸晚风音符。
/// </summary>
public partial class RiversideRideMiniGame : Control
{
    private const float Duration = 12f;
    private int lane = 1;
    private float time;
    private bool running;
    private bool finished;
    private bool withWanying;
    private bool qaCruise;
    private int caught;
    private int bumps;
    private readonly List<RiderThing> things = new();
    private Label titleLabel;
    private Label hintLabel;
    private Label scoreLabel;
    private Label resultLabel;
    private Action<FreeDayMiniResult> onFinished;
    private float spawnAt;

    private class RiderThing
    {
        public float X;
        public int Lane;
        public bool Breeze;
        public bool Hit;
    }

    public static void Show(Control host, bool ridingWithWanying, Action<FreeDayMiniResult> finished, bool qaCruise = false)
    {
        var tree = host?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;
        if (tree.Root.GetNodeOrNull("RiversideRideLayer") != null)
            return;
        var canvas = new CanvasLayer { Name = "RiversideRideLayer", Layer = 92 };
        tree.Root.AddChild(canvas);
        var game = new RiversideRideMiniGame
        {
            withWanying = ridingWithWanying,
            onFinished = finished,
            qaCruise = qaCruise,
        };
        game.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        canvas.AddChild(game);
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        titleLabel = MakeLabel(withWanying ? "滨江晚风骑行 · 和江晚萤一起" : "滨江晚风骑行", 30, PaperUi.Ink);
        titleLabel.Position = new Vector2(80, 48);
        titleLabel.Size = new Vector2(1400, 44);
        AddChild(titleLabel);

        hintLabel = MakeLabel("↑↓ 或 W/S 换道，也可点上中下三条路。躲开水洼和行人，接住晚风音符。", 20, PaperUi.InkSoft);
        hintLabel.Position = new Vector2(80, 104);
        hintLabel.Size = new Vector2(1600, 36);
        AddChild(hintLabel);

        scoreLabel = MakeLabel("晚风 0 · 颠簸 0", 20, PaperUi.Accent);
        scoreLabel.Position = new Vector2(80, 980);
        scoreLabel.Size = new Vector2(700, 32);
        AddChild(scoreLabel);

        resultLabel = MakeLabel("", 22, PaperUi.Ink);
        resultLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        resultLabel.Position = new Vector2(360, 820);
        resultLabel.Size = new Vector2(1200, 100);
        resultLabel.Visible = false;
        AddChild(resultLabel);

        var skip = new Button { Text = "跳过骑行", Position = new Vector2(1480, 48), Size = new Vector2(180, 48) };
        PaperUi.StyleGhostButton(skip, 18);
        skip.Pressed += () => Finish(true);
        AddChild(skip);

        var collect = new Button { Text = "回到江岸", Position = new Vector2(1640, 980), Size = new Vector2(200, 48), Name = "CollectBtn" };
        PaperUi.StylePrimaryButton(collect, 18);
        collect.Pressed += Close;
        collect.Visible = false;
        AddChild(collect);

        running = true;
        spawnAt = 0.4f;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!running || finished)
            return;
        float dt = (float)delta;
        time += dt;
        if (time >= spawnAt && time < Duration - 1.2f)
        {
            int lanePick = (int)(GD.Randi() % 3);
            bool breeze = GD.Randf() > 0.42f;
            things.Add(new RiderThing { X = 1780, Lane = lanePick, Breeze = breeze });
            spawnAt += 0.72f;
        }
        float speed = 280f;
        foreach (var thing in things)
        {
            if (thing.Hit)
                continue;
            thing.X -= speed * dt;
            if (qaCruise && thing.X < 420 && thing.X > 300)
                lane = thing.Breeze ? thing.Lane : (thing.Lane + 1) % 3;
            if (thing.X < 250 && thing.X > 150 && thing.Lane == lane)
            {
                thing.Hit = true;
                if (thing.Breeze)
                    caught++;
                else
                    bumps++;
            }
        }
        scoreLabel.Text = $"晚风 {caught} · 颠簸 {bumps}";
        if (time >= Duration)
            Finish(false);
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
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode is Key.Up or Key.W)
                lane = Math.Max(0, lane - 1);
            else if (key.Keycode is Key.Down or Key.S)
                lane = Math.Min(2, lane + 1);
            else
                return;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event is InputEventMouseButton mouse && mouse.Pressed && mouse.ButtonIndex == MouseButton.Left)
        {
            float y = mouse.Position.Y;
            if (y < 420) lane = 0;
            else if (y < 620) lane = 1;
            else lane = 2;
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(0, 0, 1920, 1080), new Color(0.90f, 0.82f, 0.66f), true);
        DrawRect(new Rect2(0, 250, 1920, 620), new Color(0.78f, 0.70f, 0.52f), true);
        DrawRect(new Rect2(0, 250, 1920, 70), new Color(0.62f, 0.70f, 0.68f, 0.55f), true);
        for (int i = 0; i < 3; i++)
        {
            float y = LaneY(i);
            DrawLine(new Vector2(80, y + 48), new Vector2(1840, y + 48), new Color(0.46f, 0.34f, 0.20f, 0.28f), 2f);
        }

        float bikeY = LaneY(lane);
        DrawCircle(new Vector2(210, bikeY + 18), 16, new Color(0.36f, 0.24f, 0.14f));
        DrawCircle(new Vector2(258, bikeY + 18), 16, new Color(0.36f, 0.24f, 0.14f));
        DrawLine(new Vector2(210, bikeY + 18), new Vector2(258, bikeY + 18), new Color(0.42f, 0.26f, 0.14f), 4f);
        DrawCircle(new Vector2(236, bikeY - 10), 12, new Color(0.78f, 0.52f, 0.32f));
        if (withWanying)
            DrawCircle(new Vector2(300, bikeY - 6), 11, new Color(0.72f, 0.40f, 0.38f));

        foreach (var thing in things)
        {
            if (thing.Hit && thing.Breeze)
                continue;
            float y = LaneY(thing.Lane);
            if (thing.Breeze)
            {
                DrawCircle(new Vector2(thing.X, y), 14, new Color(0.90f, 0.68f, 0.28f));
                DrawCircle(new Vector2(thing.X, y), 6, new Color(0.98f, 0.92f, 0.74f));
            }
            else
            {
                DrawRect(new Rect2(thing.X - 22, y - 10, 44, 28), new Color(0.48f, 0.42f, 0.34f, 0.85f), true);
            }
        }
    }

    public void DebugForceFinish()
    {
        caught = 5;
        bumps = 0;
        Finish(false);
    }

    private static float LaneY(int lane) => 360 + lane * 160;

    private void Finish(bool skipped)
    {
        if (finished)
            return;
        finished = true;
        running = false;
        var result = FreeDayMiniResult.Ride(caught, bumps, withWanying, skipped);
        resultLabel.Visible = true;
        resultLabel.Text = $"{result.Grade}。{result.Note}";
        hintLabel.Text = "这段江岸骑完了。";
        var collect = GetNodeOrNull<Button>("CollectBtn");
        if (collect != null)
            collect.Visible = true;
        onFinished?.Invoke(result);
        QueueRedraw();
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

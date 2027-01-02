using Godot;
using System;

/// <summary>
/// 旧书与音像店：六处可点的暖纸书架。放大高亮翻找旧卡带、明信片和便宜旧书。
/// </summary>
public partial class BookstoreSearchMiniGame : Control
{
    private static readonly string[] Spots =
    {
        "上层旧谱", "铁盒卡带", "窗边明信片", "下层旧书", "柜台边纸袋", "最里侧木箱",
    };

    private static readonly string[] Finds =
    {
        "一本缺了版权页的民谣谱",
        "一盒受潮但还能听的摇滚卡带",
        "一张老电影明信片，边角发黄",
        "一本便宜的二手诗集",
        "一张没写完地址的明信片",
        "一卷没用过的备用弦",
    };

    private readonly bool[] opened = new bool[6];
    private int found;
    private int hover = -1;
    private bool finished;
    private Label titleLabel;
    private Label hintLabel;
    private Label resultLabel;
    private Action<FreeDayMiniResult> onFinished;

    public static void Show(Control host, Action<FreeDayMiniResult> finished)
    {
        var tree = host?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;
        if (tree.Root.GetNodeOrNull("BookstoreSearchLayer") != null)
            return;
        var canvas = new CanvasLayer { Name = "BookstoreSearchLayer", Layer = 92 };
        tree.Root.AddChild(canvas);
        var game = new BookstoreSearchMiniGame { onFinished = finished };
        game.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        canvas.AddChild(game);
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        titleLabel = MakeLabel("旧书与音像店 · 淘旧物翻找", 30, PaperUi.Ink);
        titleLabel.Position = new Vector2(80, 48);
        titleLabel.Size = new Vector2(1400, 44);
        AddChild(titleLabel);

        hintLabel = MakeLabel("点六处书架。放大的那一格里，可能藏着旧卡带、明信片或便宜旧书。", 20, PaperUi.InkSoft);
        hintLabel.Position = new Vector2(80, 104);
        hintLabel.Size = new Vector2(1600, 36);
        AddChild(hintLabel);

        resultLabel = MakeLabel("", 20, PaperUi.Ink);
        resultLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        resultLabel.Position = new Vector2(80, 900);
        resultLabel.Size = new Vector2(1400, 80);
        AddChild(resultLabel);

        var skip = new Button { Text = "跳过翻找", Position = new Vector2(1480, 48), Size = new Vector2(180, 48) };
        PaperUi.StyleGhostButton(skip, 18);
        skip.Pressed += () => Finish(true);
        AddChild(skip);

        var done = new Button { Text = "翻完了", Position = new Vector2(1640, 980), Size = new Vector2(200, 48) };
        PaperUi.StylePrimaryButton(done, 18);
        done.Pressed += () => Finish(false);
        AddChild(done);

        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        var mouse = GetLocalMousePosition();
        int next = HitSpot(mouse);
        if (next != hover)
        {
            hover = next;
            QueueRedraw();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (finished)
            return;
        if (@event is InputEventMouseButton mouse && mouse.Pressed && mouse.ButtonIndex == MouseButton.Left)
        {
            int idx = HitSpot(mouse.Position);
            if (idx >= 0 && !opened[idx])
            {
                opened[idx] = true;
                found++;
                resultLabel.Text = $"翻到：{Finds[idx]}";
                AudioManager.Instance?.PlaySfx(AudioManager.SfxClick, -12f);
                QueueRedraw();
                if (found >= 6)
                    Finish(false);
            }
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(0, 0, 1920, 1080), new Color(0.93f, 0.88f, 0.76f), true);
        DrawRect(new Rect2(120, 180, 1680, 680), new Color(0.86f, 0.76f, 0.58f), true);
        DrawRect(new Rect2(120, 180, 1680, 680), PaperUi.Border, false, 2f);

        for (int i = 0; i < 6; i++)
        {
            var rect = SpotRect(i);
            bool lit = hover == i;
            var fill = opened[i]
                ? new Color(0.96f, 0.90f, 0.74f)
                : lit
                    ? new Color(0.98f, 0.90f, 0.68f)
                    : new Color(0.92f, 0.84f, 0.68f);
            DrawRect(rect, fill, true);
            DrawRect(rect, lit ? PaperUi.Accent : PaperUi.Border, false, lit ? 4f : 2f);
            if (lit)
            {
                DrawArc(rect.GetCenter() + new Vector2(70, -40), 34, 0, Mathf.Tau, 28, new Color(0.42f, 0.28f, 0.16f, 0.7f), 3f);
                DrawLine(rect.GetCenter() + new Vector2(94, -16), rect.GetCenter() + new Vector2(118, 10), new Color(0.42f, 0.28f, 0.16f, 0.7f), 3f);
            }
            DrawString(ThemeDB.FallbackFont, rect.Position + new Vector2(24, 48), Spots[i], HorizontalAlignment.Left, -1, 22, PaperUi.Ink);
            if (opened[i])
                DrawString(ThemeDB.FallbackFont, rect.Position + new Vector2(24, 92), Finds[i], HorizontalAlignment.Left, (int)rect.Size.X - 40, 18, PaperUi.InkSoft);
        }
    }

    public void DebugRevealAll()
    {
        for (int i = 0; i < 6; i++)
        {
            if (!opened[i])
            {
                opened[i] = true;
                found++;
            }
        }
        Finish(false);
    }

    private void Finish(bool skipped)
    {
        if (finished)
            return;
        finished = true;
        var result = FreeDayMiniResult.Bookstore(found, skipped);
        resultLabel.Text = $"{result.Grade}。{result.Note}";
        hintLabel.Text = "旧物翻完了。可以回去决定买不买。";
        onFinished?.Invoke(result);
        GetTree().CreateTimer(0.8).Timeout += () => GetParent()?.QueueFree();
    }

    private static Rect2 SpotRect(int i)
    {
        int col = i % 3;
        int row = i / 3;
        return new Rect2(180 + col * 540, 230 + row * 300, 500, 250);
    }

    private static int HitSpot(Vector2 pos)
    {
        for (int i = 0; i < 6; i++)
            if (SpotRect(i).HasPoint(pos))
                return i;
        return -1;
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}

using Godot;
using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// 深夜听雨写信：雨声里逐段选句，写成一封可存档、可重读的信。
/// 提示与句子全在 data/minigames/rain_letter.json。
/// </summary>
public partial class RainLetterGame : Control
{
    private int step;
    private readonly List<string> chosen = new();
    private Label titleLabel;
    private Label askLabel;
    private Label paperLabel;
    private VBoxContainer options;
    private Label hintLabel;
    private bool reviewing;
    private Action onClosed;

    public static void Show(Control host, Action closed = null)
    {
        var tree = host?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;
        if (tree.Root.GetNodeOrNull("RainLetterLayer") != null)
            return;
        if (!SidePlay.LetterOpen)
        {
            DialogueManager.Instance?.ShowMetaToast("还没走到", $"走到第 {SidePlay.Letter.FromChapter} 章后，才能在雨夜里写信。");
            return;
        }
        var canvas = new CanvasLayer { Name = "RainLetterLayer", Layer = 90 };
        tree.Root.AddChild(canvas);
        var game = new RainLetterGame { onClosed = closed };
        game.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        canvas.AddChild(game);
    }

    public static void ShowArchive(Control host)
    {
        var latest = SidePlay.LatestLetter;
        if (latest == null)
        {
            DialogueManager.Instance?.ShowMetaToast("深夜的信", SidePlay.Letter.EmptyHint);
            Show(host);
            return;
        }
        var tree = host?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;
        if (tree.Root.GetNodeOrNull("RainLetterLayer") != null)
            return;
        var canvas = new CanvasLayer { Name = "RainLetterLayer", Layer = 90 };
        tree.Root.AddChild(canvas);
        var game = new RainLetterGame { reviewing = true };
        game.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        canvas.AddChild(game);
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        if (ResourceLoader.Exists("res://assets/art/minigames/rainletter/rainletter_desk_bg.jpg"))
        {
            var bg = new TextureRect
            {
                Texture = GD.Load<Texture2D>("res://assets/art/minigames/rainletter/rainletter_desk_bg.jpg"),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(bg);
        }
        else
        {
            var bg = new ColorRect { Color = new Color(0.08f, 0.10f, 0.14f, 0.96f), MouseFilter = MouseFilterEnum.Ignore };
            bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(bg);
        }

        titleLabel = MakeLabel(SidePlay.Letter.Title, 30, new Color(0.90f, 0.92f, 0.96f));
        titleLabel.Position = new Vector2(120, 48);
        titleLabel.Size = new Vector2(1200, 42);
        AddChild(titleLabel);

        var sub = MakeLabel(SidePlay.Letter.Subtitle, 18, new Color(0.70f, 0.76f, 0.84f));
        sub.Position = new Vector2(120, 96);
        sub.Size = new Vector2(1400, 30);
        AddChild(sub);

        Control paper;
        if (ResourceLoader.Exists("res://assets/art/minigames/rainletter/rainletter_paper_panel.png"))
        {
            paper = new TextureRect
            {
                Texture = GD.Load<Texture2D>("res://assets/art/minigames/rainletter/rainletter_paper_panel.png"),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = MouseFilterEnum.Ignore,
            };
        }
        else
        {
            var fallback = new Panel();
            fallback.AddThemeStyleboxOverride("panel", PaperUi.Panel(new Color(0.95f, 0.91f, 0.82f, 0.96f), 12, 1, 8));
            paper = fallback;
        }
        paper.Position = new Vector2(120, 150);
        paper.Size = new Vector2(780, 760);
        AddChild(paper);

        paperLabel = MakeLabel("", 20, PaperUi.Ink);
        paperLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        paperLabel.Position = new Vector2(42, 36);
        paperLabel.Size = new Vector2(696, 688);
        paper.AddChild(paperLabel);

        askLabel = MakeLabel("", 22, new Color(0.94f, 0.90f, 0.80f));
        askLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        askLabel.Position = new Vector2(940, 160);
        askLabel.Size = new Vector2(860, 80);
        AddChild(askLabel);

        options = new VBoxContainer();
        options.Position = new Vector2(940, 260);
        options.Size = new Vector2(860, 520);
        options.AddThemeConstantOverride("separation", 12);
        AddChild(options);

        hintLabel = MakeLabel("Esc 先合上 · 写完的信会留在存档里", 16, new Color(0.66f, 0.70f, 0.76f));
        hintLabel.Position = new Vector2(940, 980);
        hintLabel.Size = new Vector2(620, 28);
        AddChild(hintLabel);

        var close = new Button { Text = "合上信纸" };
        PaperUi.StylePrimaryButton(close, 18);
        close.Position = new Vector2(1600, 970);
        close.Size = new Vector2(200, 46);
        close.Pressed += Close;
        AddChild(close);

        AudioManager.Instance?.PlayAmbience(AudioManager.AmbRain, -16f, 1.2f);
        AudioManager.Instance?.PlayBgm(AudioManager.BgmPianoBetween, -20f, 1.4f);

        if (reviewing)
            ShowSaved();
        else
            ShowStep();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            if (!reviewing && chosen.Count > 0)
                NarrativeLedger.KeepRainLetter(string.Join("\n\n", chosen));
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void ShowSaved()
    {
        var sb = new StringBuilder();
        foreach (var rec in SidePlay.Letters)
        {
            sb.AppendLine(rec.Title);
            sb.AppendLine(rec.Body);
            sb.AppendLine();
        }
        paperLabel.Text = sb.ToString();
        askLabel.Text = "这些信还在。雨停过几次，字没散。";
        ClearOptions();
        var again = new Button { Text = "再写一封", CustomMinimumSize = new Vector2(0, 48) };
        PaperUi.StyleDrawerRow(again, 18);
        again.Pressed += () =>
        {
            reviewing = false;
            step = 0;
            chosen.Clear();
            ShowStep();
        };
        options.AddChild(again);
    }

    private void ShowStep()
    {
        var prompts = SidePlay.Letter.Prompts ?? new List<SidePlay.LetterPrompt>();
        paperLabel.Text = chosen.Count == 0 ? "（信纸还空着。）" : string.Join("\n\n", chosen);
        if (step >= prompts.Count)
        {
            FinishLetter();
            return;
        }
        var p = prompts[step];
        askLabel.Text = p.Ask;
        ClearOptions();
        foreach (var opt in p.Options ?? new List<SidePlay.LetterOption>())
        {
            var btn = new Button
            {
                Text = opt.Text,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(0, 72),
                Alignment = HorizontalAlignment.Left,
            };
            PaperUi.StyleDrawerRow(btn, 17);
            string line = opt.Text;
            btn.Pressed += () =>
            {
                chosen.Add(line);
                step++;
                AudioManager.Instance?.PlaySfx(AudioManager.SfxConfirmSoft, -12f);
                ShowStep();
            };
            options.AddChild(btn);
        }
    }

    private void FinishLetter()
    {
        string body = string.Join("\n\n", chosen);
        SidePlay.SaveLetter(GameManager.Instance, body);
        paperLabel.Text = body;
        askLabel.Text = SidePlay.Letter.FinishToast;
        ClearOptions();
        hintLabel.Text = "信已经收进存档。书桌、回忆和备忘录的未发送草稿箱都能再打开。";
        DialogueManager.Instance?.ShowMetaToast("深夜的信", SidePlay.Letter.FinishToast);
        var drafts = new Button { Text = "放进未发送草稿箱", CustomMinimumSize = new Vector2(0, 48) };
        PaperUi.StyleDrawerRow(drafts, 18);
        drafts.Pressed += () =>
        {
            NarrativeLedger.KeepRainLetter(body);
            DialogueManager.Instance?.ShowMetaToast("未发送草稿箱", "这封信没有寄出。备忘录里能再打开。");
        };
        options.AddChild(drafts);
        var done = new Button { Text = "把信折好", CustomMinimumSize = new Vector2(0, 48) };
        PaperUi.StylePrimaryButton(done, 18);
        done.Pressed += Close;
        options.AddChild(done);
    }

    private void ClearOptions()
    {
        foreach (var c in options.GetChildren())
            c.QueueFree();
    }

    private void Close()
    {
        AudioManager.Instance?.PlayAmbience("", -20f, 0.8f);
        var cb = onClosed;
        var layer = GetParent();
        QueueFree();
        layer?.QueueFree();
        cb?.Invoke();
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }
}

using Godot;
using System;

/// <summary>
/// 旅行夜里的一桌对牌。三轮，她先出一张，你出能接住的那张。
/// v1.36：她的牌 / 手牌色阶拉开；接住瞬间短闪光。
/// </summary>
public partial class TravelCardPanel : Control
{
    public event Action Finished;

    private int chapter;
    private int round;
    private int matched;
    private Label title;
    private Label body;
    private PanelContainer herCardPanel;
    private Label herCard;
    private Label result;
    private HBoxContainer moodRow;
    private HBoxContainer handRow;
    private readonly string[] wants = { "slow", "care", "lamp" };
    private readonly string[] herFaces = { "赶路", "硬撑", "看远处" };
    private readonly string[] wantLines =
    {
        "她把行程表按住：「先别赶。」",
        "她把脚往后收了收：「先看我一眼。」",
        "她抬了抬下巴：「灯那边，再站一会儿。」",
    };
    private readonly string[] winLines =
    {
        "慢一点接住了。她把步子放下来。",
        "你先看她。她没再把疼藏回去。",
        "灯下那一轮对上了。风小了一点。",
    };
    private readonly string[] missLines =
    {
        "这一拍快了。她没怪你，只是没跟上。",
        "你看向别处。她把那一下疼又收了回去。",
        "灯还在，人先走了半步。",
    };

    public static void Open(Control host, int chapter, Action onFinished)
    {
        var gm = GameManager.Instance;
        if (gm?.HasChoice($"travel_cards_{chapter}") == true)
        {
            onFinished?.Invoke();
            return;
        }

        var panel = new TravelCardPanel { chapter = chapter, Name = $"TravelCards{chapter}" };
        if (onFinished != null)
            panel.Finished += onFinished;
        host.AddChild(panel);
    }

    public override void _Ready()
    {
        ZIndex = 310;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        DialogueManager.Instance?.SetUiSuppressed(true);
        DialogueManager.Instance?.SetCornerHudHidden(true);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.72f }, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var paper = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        paper.OffsetLeft = -460;
        paper.OffsetRight = 460;
        paper.OffsetTop = -300;
        paper.OffsetBottom = 300;
        var style = PaperUi.TravelNote(16);
        style.ContentMarginLeft = 28;
        style.ContentMarginRight = 28;
        style.ContentMarginTop = 22;
        style.ContentMarginBottom = 22;
        style.ShadowSize = 14;
        paper.AddThemeStyleboxOverride("panel", style);
        AddChild(paper);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        paper.AddChild(col);

        col.AddChild(PaperUi.MakePlayEyebrow("纸笺局 · 行程牌"));
        title = MakeLabel("接住她这一轮", 28, PaperUi.Ink);
        body = MakeLabel("", 20, PaperUi.InkSoft);
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(title);
        col.AddChild(body);

        // C2：她的牌单独暖金笺，和手牌拉开
        herCardPanel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var herStyle = PaperUi.Panel(new Color(0.96f, 0.86f, 0.62f, 0.96f), 12, 2, 6);
        herStyle.BorderColor = new Color(0.62f, 0.40f, 0.18f, 0.55f);
        herStyle.ContentMarginLeft = herStyle.ContentMarginRight = 18;
        herStyle.ContentMarginTop = herStyle.ContentMarginBottom = 12;
        herCardPanel.AddThemeStyleboxOverride("panel", herStyle);
        herCard = MakeLabel("", 26, PaperUi.Ink);
        herCardPanel.AddChild(herCard);
        var herHold = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        herHold.AddChild(herCardPanel);
        col.AddChild(herHold);

        result = MakeLabel("", 18, PaperUi.Muted);
        result.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(result);

        moodRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        moodRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(moodRow);
        for (int i = 0; i < 3; i++)
            moodRow.AddChild(MakePip(false));

        handRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        handRow.AddThemeConstantOverride("separation", 14);
        col.AddChild(handRow);
        // 手牌：偏冷青绿 / 藕粉 / 浅琥珀，和她的暖金对位
        handRow.AddChild(MakeCard("慢一点", "接住赶路", "slow", new Color(0.78f, 0.88f, 0.82f)));
        handRow.AddChild(MakeCard("先看她", "接住硬撑", "care", new Color(0.92f, 0.80f, 0.78f)));
        handRow.AddChild(MakeCard("去灯下", "接住看远处", "lamp", new Color(0.88f, 0.82f, 0.64f)));

        var skip = new Button { Text = "先这样" };
        PaperUi.StyleGhostButton(skip, 18);
        skip.Pressed += () => Close(false);
        col.AddChild(skip);
        ShowRound();
    }

    private void ShowRound()
    {
        body.Text = $"第 {round + 1} 轮。{wantLines[round]}";
        herCard.Text = $"她先出：{herFaces[round]}";
        result.Text = "出一张能接住的牌。慢一点接赶路，先看她接硬撑，去灯下接看远处。";
        herCardPanel.Modulate = Colors.White;
        herCardPanel.Scale = Vector2.One;
    }

    private Button MakeCard(string text, string hint, string id, Color fill)
    {
        var btn = new Button
        {
            Text = $"{text}\n{hint}",
            CustomMinimumSize = new Vector2(200, 108),
        };
        btn.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(20));
        PaperUi.StyleCardButton(btn, fill, selected: false);
        btn.Pressed += () => Play(id, btn);
        return btn;
    }

    private void Play(string id, Button chosen)
    {
        bool hit = id == wants[round];
        if (hit)
            matched++;
        if (round < moodRow.GetChildCount())
        {
            var pip = moodRow.GetChild<Panel>(round);
            pip.AddThemeStyleboxOverride("panel", PipStyle(hit));
        }
        result.Text = hit ? winLines[round] : missLines[round];

        // C2：接住瞬间短闪光
        if (GameSettings.Instance?.ReduceMotion != true)
        {
            herCardPanel.PivotOffset = herCardPanel.Size * 0.5f;
            chosen.PivotOffset = chosen.Size * 0.5f;
            var flash = CreateTween();
            if (hit)
            {
                herCardPanel.Modulate = new Color(1.25f, 1.12f, 0.85f);
                chosen.Modulate = new Color(1.18f, 1.10f, 0.92f);
                flash.TweenProperty(herCardPanel, "scale", new Vector2(1.06f, 1.06f), 0.12f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                flash.Parallel().TweenProperty(chosen, "scale", new Vector2(1.05f, 1.05f), 0.12f);
                flash.TweenProperty(herCardPanel, "scale", Vector2.One, 0.22f);
                flash.Parallel().TweenProperty(chosen, "scale", Vector2.One, 0.22f);
                flash.Parallel().TweenProperty(herCardPanel, "modulate", Colors.White, 0.22f);
                flash.Parallel().TweenProperty(chosen, "modulate", Colors.White, 0.22f);
            }
            else
            {
                flash.TweenProperty(chosen, "modulate", new Color(0.92f, 0.88f, 0.84f), 0.1f);
                flash.TweenProperty(chosen, "modulate", Colors.White, 0.28f);
            }
        }

        round++;
        var tw = CreateTween();
        tw.TweenInterval(0.58);
        tw.TweenCallback(Callable.From(() =>
        {
            if (round >= wants.Length)
                Close(true);
            else
                ShowRound();
        }));
    }

    private bool closing;

    private void Close(bool played)
    {
        if (closing)
            return;
        closing = true;
        var gm = GameManager.Instance;
        gm?.RecordChoice($"travel_cards_{chapter}", played ? matched : 0);
        if (!played)
            DialogueManager.Instance?.ShowMetaToast("先这样", "牌先放这儿。不算接过。");
        else
        {
            string line = matched >= 2
                ? "三轮里她点了头。今天不用再证明什么。"
                : "有两轮没接住。她没怪你，只是把步子放得更慢。";
            DialogueManager.Instance?.ShowMetaToast("行程牌 · 收好", line);
        }
        var tw = CreateTween();
        tw.TweenProperty(this, "modulate:a", 0f, 0.34f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tw.TweenCallback(Callable.From(() =>
        {
            DialogueManager.Instance?.SetCornerHudHidden(false);
            DialogueManager.Instance?.SetUiSuppressed(false);
            Finished?.Invoke();
            QueueFree();
        }));
    }

    private static Panel MakePip(bool on)
    {
        var pip = new Panel { CustomMinimumSize = new Vector2(18, 18) };
        pip.AddThemeStyleboxOverride("panel", PipStyle(on));
        return pip;
    }

    private static StyleBoxFlat PipStyle(bool on)
    {
        var box = new StyleBoxFlat
        {
            BgColor = on ? PaperUi.Accent : new Color(0.78f, 0.72f, 0.64f),
        };
        box.SetCornerRadiusAll(9);
        return box;
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}

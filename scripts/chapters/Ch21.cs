using Godot;

/// <summary>
/// 后日谈·旅行篇（三）：潮水
///
/// 第二趟旅行去海边，兑现《赣江的夜》里的话。
/// 结构：抵达 → 下不下水三选 → 潮水与一对贝壳 → 贝壳怎么办三选
///      → 日落（换黄昏景）→ 回程收尾接结算页。
/// </summary>
public partial class Ch21 : ChapterBase
{
    private const string ChapterId = "ch21";

    private TextureRect bgDusk;
    private Control flavor;
    private Button proceed;
    private Label hintLabel;
    private bool finished, proceeded;

    protected override void OnChapterReady()
    {
        GD.Print("旅行篇（三）：潮水。");

        bgDusk = GetNode<TextureRect>("Dusk");
        var hotspots = GetNode<Control>("Hotspots");
        hintLabel = GetNode<Label>("HintLabel");
        flavor = MakeFlavorLayer(hotspots);
        flavor.Visible = false;

        proceed = new Button
        {
            Name = "ProceedBtn",
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            Flat = true,
            FocusMode = Control.FocusModeEnum.None,
            Visible = false,
        };
        hotspots.AddChild(proceed);
        ArtAnchor.TrackFraction(proceed, new Rect2(0.38f, 0.72f, 0.30f, 0.18f));
        proceed.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        proceed.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        proceed.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
        proceed.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        HotspotGlow.Attach(proceed);
        proceed.Pressed += OnProceed;

        UiSounds.WireAll(this);
        if (hintLabel != null)
        {
            hintLabel.Text = "在海边慢慢待一会儿。待够了，往潮水那边走。";
            hintLabel.Visible = false;
        }

        var tw = CreateTween();
        tw.SetParallel(true);
        if (titleLabel != null)
            tw.TweenProperty(titleLabel, "modulate:a", 0.0f, 1.8f);
        if (subtitleLabel != null)
            tw.TweenProperty(subtitleLabel, "modulate:a", 0.0f, 1.8f);
        tw.Chain().TweenCallback(Callable.From(StartBeach));
    }

    private Control MakeFlavorLayer(Control hotspotsRoot)
    {
        var layer = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hotspotsRoot.AddChild(layer);
        hotspotsRoot.MoveChild(layer, 0);
        AddChild(FlavorSpots.Create(layer, "ch21"));
        return layer;
    }

    private void StartBeach()
    {
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, "intro", () =>
            dm.ShowChoice(ChapterId, "swim", OnSwimChosen));
    }

    private void OnSwimChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch21_swim_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"swim_{index}", () =>
            dm.PlaySequence(ChapterId, "tide", () =>
                dm.ShowChoice(ChapterId, "shell", OnShellChosen)));
    }

    private void OnShellChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch21_shell_{index}", index);
        if (index != 1)
            GameManager.Instance.AddItem("shell_pair"); // 拍照放回的那支，贝壳留在了海边
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"shell_{index}", OpenLane);
    }

    private void OpenLane()
    {
        // 回声：贝壳入抽屉——选完就排期，结前打开手机会震一下
        LiveEvents.Fire(this, "ch21", "echo_ch21_jie_shell");
        flavor.Visible = true;
        proceed.Visible = true;
        if (hintLabel != null)
            hintLabel.Visible = true;
    }

    private void OnProceed()
    {
        if (proceeded || finished)
            return;
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy)
            return;

        proceeded = true;
        proceed.Visible = false;
        flavor.Visible = false;
        if (hintLabel != null)
            hintLabel.Visible = false;
        HotspotGlow.Sparkle(proceed);

        bgDusk.Visible = true;
        bgDusk.Modulate = new Color(1, 1, 1, 0);
        var tw = CreateTween();
        tw.TweenProperty(bgDusk, "modulate:a", 1.0f, 1.4f);
        dm.PlaySequence(ChapterId, "dusk", () =>
            dm.PlaySequence(ChapterId, "outro", FinishChapter));
    }

    private void FinishChapter()
    {
        if (finished)
            return;
        finished = true;
        GameManager.Instance.RecordRelationshipEvent("jie", "ch21_tide");
        GoToNextChapter("res://scenes/ui/demo_end/demo_end.tscn", 99);
    }
}

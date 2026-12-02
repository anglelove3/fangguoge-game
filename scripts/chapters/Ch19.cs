using Godot;

/// <summary>
/// 后日谈·旅行篇（一）：去南昌
///
/// 第十七章之后，两人第一次一起出远门。她的规矩：不赶行程。
/// 结构：车上选座 → 抵达收车票 → 拌粉选辣 → 滕王阁落日（换江景）
///      → 江晚萤视角 → 万寿宫老街自由逛 → 夜里收尾接第二章。
/// </summary>
public partial class Ch19 : ChapterBase
{
    private const string ChapterId = "ch19";

    private TextureRect bgRiver, bgStreet;
    private Control flavor;
    private Button proceed;
    private Label hintLabel;
    private bool finished, proceeded;

    protected override void OnChapterReady()
    {
        GD.Print("旅行篇（一）：去南昌。");

        bgRiver = GetNode<TextureRect>("River");
        bgStreet = GetNode<TextureRect>("Street");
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
        ArtAnchor.TrackFraction(proceed, new Rect2(0.40f, 0.74f, 0.28f, 0.18f));
        proceed.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        proceed.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        proceed.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
        proceed.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        HotspotGlow.Attach(proceed);
        proceed.Pressed += OnProceed;

        UiSounds.WireAll(this);
        if (hintLabel != null)
        {
            hintLabel.Text = "在老街慢慢逛。逛够了，往灯最亮的地方走。";
            hintLabel.Visible = false;
        }

        var tw = CreateTween();
        tw.SetParallel(true);
        if (titleLabel != null)
            tw.TweenProperty(titleLabel, "modulate:a", 0.0f, 1.8f);
        if (subtitleLabel != null)
            tw.TweenProperty(subtitleLabel, "modulate:a", 0.0f, 1.8f);
        tw.Chain().TweenCallback(Callable.From(StartTrip));
    }

    private Control MakeFlavorLayer(Control hotspotsRoot)
    {
        var layer = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hotspotsRoot.AddChild(layer);
        hotspotsRoot.MoveChild(layer, 0);
        AddChild(FlavorSpots.Create(layer, "ch19"));
        return layer;
    }

    private void SwapTo(TextureRect layer)
    {
        layer.Visible = true;
        layer.Modulate = new Color(1, 1, 1, 0);
        var tw = CreateTween();
        tw.TweenProperty(layer, "modulate:a", 1.0f, 1.2f);
    }

    private void StartTrip()
    {
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, "intro", () =>
            dm.ShowChoice(ChapterId, "seat", OnSeatChosen));
    }

    private void OnSeatChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch19_seat_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"seat_{index}", () =>
        {
            GameManager.Instance.AddItem("train_tickets");
            dm.PlaySequence(ChapterId, "arrive", () =>
                dm.ShowChoice(ChapterId, "powder", OnPowderChosen));
        });
    }

    private void OnPowderChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch19_powder_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"powder_{index}", () =>
        {
            SwapTo(bgRiver);
            dm.PlaySequence(ChapterId, "river", () =>
                dm.PlaySequence(ChapterId, "her_view", () =>
                {
                    SwapTo(bgStreet);
                    dm.PlaySequence(ChapterId, "street", OpenLane);
                }));
        });
    }

    private void OpenLane()
    {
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

        dm.PlaySequence(ChapterId, "night_end", FinishChapter);
    }

    private void FinishChapter()
    {
        if (finished)
            return;
        finished = true;
        GameManager.Instance.RecordRelationshipEvent("jie", "ch19_nanchang");
        GoToNextChapter("res://scenes/chapters/ch20/ch20.tscn", 20);
    }
}

using Godot;

/// <summary>
/// 后日谈·旅行篇（二）：赣江的夜
///
/// 旅行的第二天才见真章：行程要不要赶、她脚磨破了先做什么。
/// 结构：清晨拌粉 → 行程三选 → 小摩擦 → 先做什么三选 → 赣江夜（合影）
///      → 回程把车票夹进书里 → 下一趟去哪三选 → 收尾接结算页。
/// </summary>
public partial class Ch20 : ChapterBase
{
    private const string ChapterId = "ch20";

    private TextureRect bgDay, bgNight, bgRoad;
    private Control flavor;
    private Button proceed;
    private Label hintLabel;
    private bool finished, proceeded;

    protected override void OnChapterReady()
    {
        GD.Print("旅行篇（二）：赣江的夜。");

        bgDay = GetNode<TextureRect>("Day");
        bgNight = GetNode<TextureRect>("Night");
        bgRoad = GetNode<TextureRect>("Road");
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
            hintLabel.Text = "在江边多站一会儿。走的时候，沿着灯往回走。";
            hintLabel.Visible = false;
        }

        // 回声：拌粉的辣度，她记着呢（没去南昌就不会来）
        LiveEvents.Fire(this, "ch20", "echo_ch20_jie_powder");

        var tw = CreateTween();
        tw.SetParallel(true);
        if (titleLabel != null)
            tw.TweenProperty(titleLabel, "modulate:a", 0.0f, 1.8f);
        if (subtitleLabel != null)
            tw.TweenProperty(subtitleLabel, "modulate:a", 0.0f, 1.8f);
        tw.Chain().TweenCallback(Callable.From(StartDay));
    }

    private Control MakeFlavorLayer(Control hotspotsRoot)
    {
        var layer = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hotspotsRoot.AddChild(layer);
        hotspotsRoot.MoveChild(layer, 0);
        AddChild(FlavorSpots.Create(layer, "ch20"));
        return layer;
    }

    private void SwapTo(TextureRect layer)
    {
        layer.Visible = true;
        layer.Modulate = new Color(1, 1, 1, 0);
        var tw = CreateTween();
        tw.TweenProperty(layer, "modulate:a", 1.0f, 1.2f);
    }

    private void StartDay()
    {
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, "morning", () =>
            dm.ShowChoice(ChapterId, "plan", OnPlanChosen));
    }

    private void OnPlanChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch20_plan_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"plan_{index}", () =>
        {
            SwapTo(bgDay);
            dm.PlaySequence(ChapterId, "friction", () =>
                dm.ShowChoice(ChapterId, "sorry", OnSorryChosen));
        });
    }

    private void OnSorryChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch20_sorry_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"sorry_{index}", () =>
        {
            SwapTo(bgNight);
            dm.PlaySequence(ChapterId, "night_river", () =>
            {
                var gm = GameManager.Instance;
                gm.RecordChoice("ch20_photo", 0);
                gm.AddItem("ganjiang_photo");
                // 江边自由停一会儿：喷泉和票根两处闲笔（data/flavor/ch20.json），逛够了再回程
                flavor.Visible = true;
                proceed.Visible = true;
                if (hintLabel != null)
                    hintLabel.Visible = true;
            });
        });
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

        SwapTo(bgRoad);
        dm.PlaySequence(ChapterId, "return", () =>
            dm.ShowChoice(ChapterId, "next", OnNextChosen));
    }

    private void OnNextChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch20_next_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"next_{index}", () =>
            dm.PlaySequence(ChapterId, "outro", FinishChapter));
    }

    private void FinishChapter()
    {
        if (finished)
            return;
        finished = true;
        GameManager.Instance.RecordRelationshipEvent("jie", "ch20_ganjiang");
        GoToNextChapter("res://scenes/chapters/ch21/ch21.tscn", 21);
    }
}

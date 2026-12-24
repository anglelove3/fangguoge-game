using Godot;

/// <summary>
/// 后日谈·旅行篇（一）：去南昌
///
/// 第十六章之后，两人第一次一起出远门。她的规矩：不赶行程。
/// 结构：车上选座 → 抵达收车票 → 拌粉选辣 → 滕王阁落日（换江景）
///      → 江晚萤视角 → 万寿宫老街自由逛 → 夜里收尾接第二章。
/// </summary>
public partial class Ch19 : ChapterBase
{
    private const string ChapterId = "ch19";

    private TextureRect bgRiver, bgStreet, bgStation, bgPowder;
    private Control flavor;
    private Button proceed, journal;
    private Label hintLabel;
    private bool finished, proceeded;

    protected override void OnChapterReady()
    {
        GD.Print("旅行篇（一）：去南昌。");

        bgRiver = GetNode<TextureRect>("River");
        bgStreet = GetNode<TextureRect>("Street");
        bgStation = GetNode<TextureRect>("Station");
        bgPowder = GetNode<TextureRect>("Powder");
        ArtAnchor.BindVisible(GetNode<TextureRect>("Background"));
        var hotspots = GetNode<Control>("Hotspots");
        hotspots.ZIndex = 10; // 高于换景底图，避免 ZIndex 抬景时挡住热点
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
        ArtAnchor.TrackFraction(proceed, new Rect2(0.70f, 0.46f, 0.22f, 0.22f));
        proceed.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        proceed.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        proceed.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
        proceed.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        HotspotGlow.Attach(proceed);
        proceed.Pressed += OnProceed;

        journal = new Button
        {
            Name = "JournalBtn",
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            Flat = true,
            FocusMode = Control.FocusModeEnum.None,
            Visible = false,
        };
        hotspots.AddChild(journal);
        // 票根在画面左下，和往前走的路各留一边。
        ArtAnchor.TrackFraction(journal, new Rect2(0.16f, 0.68f, 0.16f, 0.16f));
        journal.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        journal.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        journal.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
        journal.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        HotspotGlow.Attach(journal);
        journal.Pressed += OnJournal;

        UiSounds.WireAll(this);
        if (hintLabel != null)
        {
            hintLabel.Text = "在夜里的广场慢慢逛。手账可以不写。逛够了，往亮着的厅走。";
            hintLabel.Visible = false;
        }

        if (TryResumeChapter())
            return;
        FadeOutChapterTitles(titleLabel, subtitleLabel, 1.8f, StartTrip);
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
        // 用 ZIndex 盖住旧景；淡入后再藏其它底图，避免树序靠前的层盖住后景。
        foreach (var bg in BackgroundLayers())
            bg.ZIndex = bg == layer ? 2 : 0;
        layer.Visible = true;
        layer.Modulate = new Color(1, 1, 1, 0);
        ArtAnchor.BindVisible(layer);
        var tw = CreateTween();
        tw.TweenProperty(layer, "modulate:a", 1.0f, 1.2f);
        tw.TweenCallback(Callable.From(() =>
        {
            foreach (var bg in BackgroundLayers())
            {
                if (bg == layer)
                    continue;
                bg.Visible = false;
                bg.Modulate = Colors.White;
                bg.ZIndex = 0;
            }
        }));
    }

    private TextureRect[] BackgroundLayers()
    {
        return new[]
        {
            GetNode<TextureRect>("Background"),
            bgRiver,
            bgStation,
            bgPowder,
            bgStreet,
        };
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
            SwapTo(bgStation);
            dm.PlaySequence(ChapterId, "arrive", () =>
            {
                SwapTo(bgPowder);
                // 先落在夜市桌上，再开「放轻攻略」纸笺，避免站景和纸上地点错位
                dm.PlayLines(new System.Collections.Generic.List<DialogueLine>
                {
                    new() { Speaker = "我", Text = "（夜市的灯刚亮。桌上已经摆了两杯水。）" },
                    new() { Speaker = "我", Text = "（先把攻略放轻一点。辣怎么点，一会儿再说。）" },
                }, () => OpenTravelGesture(() => dm.ShowChoice(ChapterId, "powder", OnPowderChosen)));
            });
        });
    }

    private void OpenTravelGesture(System.Action next)
    {
        var gm = GameManager.Instance;
        if (gm?.HasChoice("travel_gesture_19") == true && gm.HasChoice("travel_pace_19"))
        {
            next?.Invoke();
            return;
        }
        TravelGesturePanel.Open(this, 19, next);
    }

    private void OnPowderChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch19_powder_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"powder_{index}", () =>
        {
            SwapTo(bgRiver);
            dm.PlaySequence(ChapterId, "river", () =>
                SharedFramePause.Open(
                    this,
                    "19",
                    "同框 · 赣江岸",
                    "落霞还在。攻略可以先放下。\n按住一会儿，让风把这一句说完。",
                    "落霞不是编的——这一拍你也记下了。",
                    () => dm.PlaySequence(ChapterId, "her_view", () =>
                    {
                        SwapTo(bgStreet);
                        dm.PlaySequence(ChapterId, "street", () => TravelCardPanel.Open(this, 19, OpenLane));
                    })));
        });
    }

    private void OpenLane()
    {
        flavor.Visible = true;
        proceed.Visible = true;
        journal.Visible = GameManager.Instance?.HasChoice("travel_journal_19") != true;
        if (hintLabel != null)
            hintLabel.Visible = true;
    }

    private void OnJournal()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || journal == null || !journal.Visible)
            return;

        journal.Visible = false;
        HotspotGlow.Sparkle(journal);
        GameManager.Instance?.RecordChoice("travel_journal_19", 1);
        dm.ShowMetaToast("旅行手账", "南昌这一页，夹好了。");
        dm.PlaySequence(ChapterId, "journal", null);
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
        journal.Visible = false;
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

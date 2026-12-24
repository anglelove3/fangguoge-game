using Godot;

/// <summary>
/// 后日谈·旅行篇（二）：赣江的夜
///
/// 旅行的第二天才见真章：行程要不要赶、她脚磨破了先做什么。
/// 结构：清晨拌粉 → 行程三选 → 小摩擦 → 先做什么三选 → 赣江夜（合影）
///      → 回程把车票夹进书里 → 下一趟去哪三选 → 收尾接《潮水》。
/// </summary>
public partial class Ch20 : ChapterBase
{
    private const string ChapterId = "ch20";

    private TextureRect bgDay, bgNight, bgRoad, bgArrive;
    private Control flavor;
    private Button proceed, journal;
    private Label hintLabel;
    private bool finished, proceeded;

    protected override void OnChapterReady()
    {
        GD.Print("旅行篇（二）：赣江的夜。");

        bgDay = GetNode<TextureRect>("Day");
        bgNight = GetNode<TextureRect>("Night");
        bgRoad = GetNode<TextureRect>("Road");
        bgArrive = GetNode<TextureRect>("Arrive");
        ArtAnchor.BindVisible(GetNode<TextureRect>("Background"));
        AudioManager.Instance?.PlayAmbience(AudioManager.AmbStreet, -27f, 1.6f);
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
        ArtAnchor.TrackFraction(proceed, new Rect2(0.36f, 0.70f, 0.28f, 0.18f));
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
        // 合照的一角落在右边，不挡住沿灯回去的路。
        ArtAnchor.TrackFraction(journal, new Rect2(0.74f, 0.62f, 0.18f, 0.18f));
        journal.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        journal.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        journal.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
        journal.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        HotspotGlow.Attach(journal);
        journal.Pressed += OnJournal;

        UiSounds.WireAll(this);
        if (hintLabel != null)
        {
            hintLabel.Text = "在摩天轮底下多站一会儿。手账可以不写。走的时候，沿灯往回走。";
            hintLabel.Visible = false;
        }

        // 回声：拌粉的辣度，她记着呢（没去南昌就不会来）
        LiveEvents.Fire(this, "ch20", "echo_ch20_jie_powder");

        if (TryResumeChapter())
            return;
        FadeOutChapterTitles(titleLabel, subtitleLabel, 1.8f, StartDay);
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
            bgDay,
            bgNight,
            bgRoad,
            bgArrive,
        };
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
            {
                // 脚疼看见了，再掏创可贴纸笺——别让「蹲下来看」出现在纸笺之后
                dm.PlayLines(new System.Collections.Generic.List<DialogueLine>
                {
                    new() { Speaker = "我", Text = "（包里还有创可贴。先蹲下来，看一眼那块红。）" },
                }, () => OpenTravelGesture(() => dm.ShowChoice(ChapterId, "sorry", OnSorryChosen)));
            });
        });
    }

    private void OpenTravelGesture(System.Action next)
    {
        var gm = GameManager.Instance;
        if (gm?.HasChoice("travel_gesture_20") == true && gm.HasChoice("travel_pace_20"))
        {
            next?.Invoke();
            return;
        }
        TravelGesturePanel.Open(this, 20, next);
    }

    private void OnSorryChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch20_sorry_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"sorry_{index}", () =>
        {
            SwapTo(bgNight);
            AudioManager.Instance?.PlayAmbience(AudioManager.AmbWind, -27f, 1.8f);
            dm.PlaySequence(ChapterId, "night_river", () =>
            {
                var gm = GameManager.Instance;
                gm.RecordChoice("ch20_photo", 0);
                gm.AddItem("ganjiang_photo");
                TravelCardPanel.Open(this, 20, () =>
                {
                    flavor.Visible = true;
                    proceed.Visible = true;
                    journal.Visible = gm.HasChoice("travel_journal_20") == false;
                    if (hintLabel != null)
                        hintLabel.Visible = true;
                });
            });
        });
    }

    private void OnJournal()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || journal == null || !journal.Visible)
            return;

        journal.Visible = false;
        HotspotGlow.Sparkle(journal);
        GameManager.Instance?.RecordChoice("travel_journal_20", 1);
        dm.ShowMetaToast("旅行手账", "赣江的风，也收进去了。");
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

        SwapTo(bgRoad);
        dm.PlaySequence(ChapterId, "return", () =>
            dm.ShowChoice(ChapterId, "next", OnNextChosen));
    }

    private void OnNextChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch20_next_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"next_{index}", () =>
        {
            SwapTo(bgArrive);
            dm.PlaySequence(ChapterId, "outro", FinishChapter);
        });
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

using Godot;
using System.Linq;

/// <summary>
/// 后日谈·旅行篇（三）：潮水
///
/// 第二趟旅行去海边，兑现《赣江的夜》里的话。
/// 结构：抵达 → 下不下水三选 → 潮水与一对贝壳 → 贝壳怎么办三选
///      → 日落（换黄昏景）→ 回程收尾接第十七章《后来》。
/// </summary>
public partial class Ch21 : ChapterBase
{
    private const string ChapterId = "ch21";

    private TextureRect bgDusk;
    private Control flavor;
    private Button proceed, journal;
    private Label hintLabel;
    private bool finished, proceeded;

    protected override void OnChapterReady()
    {
        GD.Print("旅行篇（三）：潮水。");

        bgDusk = GetNode<TextureRect>("Dusk");
        ArtAnchor.BindVisible(GetNode<TextureRect>("Background"));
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
        ArtAnchor.TrackFraction(proceed, new Rect2(0.36f, 0.52f, 0.26f, 0.18f));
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
        // 贝壳盒的小纸片留在左下，和潮水那边的出口错开。
        ArtAnchor.TrackFraction(journal, new Rect2(0.03f, 0.70f, 0.20f, 0.20f));
        journal.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        journal.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        journal.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
        journal.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        HotspotGlow.Attach(journal);
        journal.Pressed += OnJournal;

        UiSounds.WireAll(this);
        if (hintLabel != null)
        {
            hintLabel.Text = "在海边慢慢待一会儿。手账可以不写。待够了，往潮水那边的踏脚石走。";
            hintLabel.Visible = false;
        }

        // 先垫海风，对白后再起主题曲（BgmFor 为空是故意的）
        AudioManager.Instance?.PlayAmbience(AudioManager.AmbWind, -18f, 2.0f);
        if (TryResumeChapter())
            return;
        FadeOutChapterTitles(titleLabel, subtitleLabel, 1.8f, StartBeach);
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
        var gm = GameManager.Instance;
        int earlierPace = TravelGesturePanel.GetPaceMode(gm, 20);
        if (earlierPace >= 0)
        {
            // v1.27：把前两程节奏说清楚；压到开场对白之后，别盖住第一句海风
            string p19 = TravelGesturePanel.PaceSummary(gm?.GetChoice("travel_pace_19") ?? -1);
            string p20 = TravelGesturePanel.PaceSummary(gm?.GetChoice("travel_pace_20") ?? -1);
            string detail = string.Join("\n", new[] { p19, p20 }.Where(s => !string.IsNullOrEmpty(s)));
            if (string.IsNullOrEmpty(detail))
                detail = TravelGesturePanel.PaceSummary(earlierPace);
            dm.HoldMetaToasts(4.2f);
            dm.ShowMetaToast("前两程留下的小节奏", detail + "\n潮水这页，按同一拍走。");
        }
        // 兑现《赣江的夜》「下一趟」：三种开场轻差分（同海边景，不泄新美术）
        int next = GameManager.Instance?.GetChoice("ch20_next") ?? 1;
        string open = next switch
        {
            0 => "intro_home",
            2 => "intro_photo",
            _ => "intro_beach",
        };
        dm.PlaySequence(ChapterId, open, () =>
            dm.PlaySequence(ChapterId, "intro", () =>
            {
                // 先听海风，开场说完再把释然曲轻轻送上来。
                AudioManager.Instance?.PlayBgm(AudioManager.BgmRelease, -16f, 2.6f);
                dm.ShowChoice(ChapterId, "swim", OnSwimChosen);
            }));
    }

    private void OnSwimChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch21_swim_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"swim_{index}", () =>
            dm.PlaySequence(ChapterId, "tide", () =>
                SharedFramePause.Open(
                    this,
                    "21",
                    "同框 · 潮水",
                    "浪一下一下过来。贝壳还不急。\n先停住——沙滩上还能写两个字。",
                    "进进退退，不用抢涨潮。",
                    () => dm.PlayLines(new System.Collections.Generic.List<DialogueLine>
                    {
                        new() { Speaker = "我", Text = "（潮线边的沙还软。先写下这一拍，再去捡贝壳。）" },
                    }, () => OpenTravelGesture(() => dm.ShowChoice(ChapterId, "shell", OnShellChosen))))));
    }

    private void OpenTravelGesture(System.Action next)
    {
        var gm = GameManager.Instance;
        if (gm?.HasChoice("travel_gesture_21") == true && gm.HasChoice("travel_pace_21"))
        {
            next?.Invoke();
            return;
        }
        TravelGesturePanel.Open(this, 21, next);
    }

    private void OnShellChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch21_shell_{index}", index);
        if (index != 1)
            GameManager.Instance.AddItem("shell_pair"); // 拍照放回的那支，贝壳留在了海边
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"shell_{index}", () =>
            TravelCardPanel.Open(this, 21, () =>
            {
                // 三程收束：合订手账可翻完再进自由段
                if (TravelScrapbook.HasAnyPage(GameManager.Instance)
                    && GameManager.Instance?.HasChoice("travel_scrapbook_opened") != true)
                {
                    TravelScrapbook.Open(this, OpenLane, markRead: true);
                }
                else
                {
                    OpenLane();
                }
            }));
    }

    private void OpenLane()
    {
        // 回声：贝壳入抽屉——选完就排期，结前打开手机会震一下
        LiveEvents.Fire(this, "ch21", "echo_ch21_jie_shell");
        flavor.Visible = true;
        proceed.Visible = true;
        journal.Visible = GameManager.Instance?.HasChoice("travel_journal_21") != true;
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
        GameManager.Instance?.RecordChoice("travel_journal_21", 1);
        dm.ShowMetaToast("旅行手账", "潮水这一页，晒干了。");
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

        bgDusk.Visible = true;
        bgDusk.Modulate = new Color(1, 1, 1, 0);
        ArtAnchor.BindVisible(bgDusk);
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
        GoToNextChapter("res://scenes/chapters/ch17/ch17.tscn", 17);
    }
}

using Godot;

/// <summary>
/// 约会：只有两个人
///
/// 插在第十三章和第十四章之间。2 月 28 日，开学后的第一个周六，他自己买票来见她。
/// 玻璃房子前面可以先看看，再决定那句「好看」说不说出口。
/// 菜上来之后打一场冷场保卫战：五波，评 S/A/B，不记输。评级改夜里微信、背包纪念物、手机相册和一点好感勇气。
/// 饭桌上再把下周六定下来。三条路她都会说「别接」，三月七日仍是她自己找到校门。
/// </summary>
public partial class Ch18 : ChapterBase
{
    private const string ChapterId = "ch18";

    private Control flavor;
    private Button proceed;
    private Label hintLabel;
    private bool finished;
    private bool proceeded;
    private bool coldAwarded;
    private int coldStoryGrade = 2;

    protected override void OnChapterReady()
    {
        GD.Print("约会：只有两个人。");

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
        ArtAnchor.TrackFraction(proceed, new Rect2(0.46f, 0.78f, 0.24f, 0.16f));
        proceed.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        proceed.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        proceed.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
        proceed.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        HotspotGlow.Attach(proceed);
        proceed.Pressed += OnProceed;

        UiSounds.WireAll(this);
        StoryClock.ClearSegment();

        if (hintLabel != null)
        {
            hintLabel.Text = "还可以再看看。看完了，往前走。";
            hintLabel.Visible = false;
        }

        // 场景切入本身也在淡入；先完整停留一拍，避免标题跟着转场一起消失。
        bool calm = GameSettings.Instance?.ReduceMotion == true;
        if (TryResumeChapter())
            return;

        var tw = CreateTween();
        tw.TweenInterval(calm ? 0.35 : 1.35);
        tw.TweenCallback(Callable.From(() =>
            FadeOutChapterTitles(titleLabel, subtitleLabel, 1.8f, StartDate)));
    }

    private Control MakeFlavorLayer(Control hotspotsRoot)
    {
        var layer = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hotspotsRoot.AddChild(layer);
        hotspotsRoot.MoveChild(layer, 0);
        AddChild(FlavorSpots.Create(layer, "ch18"));
        return layer;
    }

    private void StartDate()
    {
        var dm = DialogueManager.Instance;
        var gm = GameManager.Instance;
        bool ng = gm != null && (gm.HasChoice("ng_plus")
            || gm.HasChoice("ending_seen_1") || gm.HasChoice("ending_seen_2")
            || gm.HasChoice("ending_seen_3") || gm.HasChoice("ending_seen_4"));
        if (ng && gm != null && !gm.HasChoice("ch18_ng"))
        {
            gm.RecordChoice("ch18_ng", 1);
            dm.PlaySequence(ChapterId, "intro_ng", () =>
                dm.PlaySequence(ChapterId, "arrive", OpenLane));
        }
        else
        {
            dm.PlaySequence(ChapterId, "arrive", OpenLane);
        }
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

        dm.ShowChoice(ChapterId, "notice", OnNoticeChosen);
    }

    private void OnNoticeChosen(int index)
    {
        string branch = index switch
        {
            0 => "ch18_notice_said",
            1 => "ch18_notice_seat",
            2 => "ch18_notice_cup",
            _ => "",
        };
        if (branch != "")
            GameManager.Instance.RecordChoice(branch, index);

        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"notice_{index}", () =>
        {
            StoryClock.UseSegment("table");
            dm.PlaySequence(ChapterId, "table", () =>
            {
                dm.PlaySequence(ChapterId, "cold_intro", () => StartCold());
            });
        });
    }

    private void StartCold(bool practice = false, bool acquireLock = true)
    {
        if (acquireLock)
        {
            DialogueManager.Instance?.SetUiSuppressed(true);
            DialogueManager.Instance?.SetCornerHudHidden(true);
        }
        ChapterObjectives.Complete(18, "talk");
        ChapterObjectives.SetBeat(18, "守住这桌：布阵 → 插话 → 连携");
        var cold = new ColdTable { PracticeMode = practice };
        cold.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(cold);
        cold.Finished += result =>
        {
            bool again = cold.WantPractice;
            if (GodotObject.IsInstanceValid(cold))
                cold.QueueFree();
            ChapterObjectives.ClearBeatOverride();
            OnColdFinished(result, practice, again);
        };
    }

    private void OnColdFinished(ColdTable.Result result, bool practice, bool practiceAgain)
    {
        var gm = GameManager.Instance;
        if (result.Waves <= 0)
        {
            DialogueManager.Instance?.ShowMetaToast("这桌还没守住", "守住至少一波，才记进约会。");
            Callable.From(() => StartCold(practice, acquireLock: false)).CallDeferred();
            return;
        }
        foreach (var cardId in result.CardsUsed)
            gm.RecordChoice($"ch18_card_{cardId}", 1);

        if (!practice && !coldAwarded)
        {
            coldAwarded = true;
            coldStoryGrade = result.Grade;
            string key = result.Grade switch
            {
                0 => "ch18_cold_s",
                1 => "ch18_cold_a",
                _ => "ch18_cold_b",
            };
            // 新牌 / 成长 / 成就纸卡压到余韵对白之后，别盖住 cold_s
            DialogueManager.Instance?.HoldMetaToasts(6.5f);
            gm.RecordChoice("ch18_cold", result.Grade);
            gm.RecordChoice(key, result.Grade);
            ChapterObjectives.Complete(18, "after");
            gm.RecordChoice("ch18_remark_echo", result.Grade);
            gm.RecordRelationshipEvent("jie", "ch18_remark_echo");
            ColdTable.UnlockProgressFromResult(result, storyFirstClear: true);

            // 卡册全等级发放；具体收了哪几张，背包详情按 ch18_card_* 逐张翻。
            gm.AddItem("cold_album");
            gm.AddItem("moment_stub");
            if (result.Grade <= 1)
            {
                gm.RecordChoice("ch18_reward_photo", 0);
                gm.AddItem("moment_photo");
            }
            if (result.Grade == 0)
            {
                gm.RecordChoice("ch18_reward_gold", 0);
                gm.AddItem("gold_card");
            }

            if (result.Grade == 0) { gm.AddAffection(4); gm.AddCourage(3); }
            else if (result.Grade == 1) { gm.AddAffection(3); gm.AddCourage(2); }
            else { gm.AddAffection(2); gm.AddCourage(1); }

            int want = NumericData.BattleAward(result.Grade);
            int already = gm.HasChoice("ch18_growth_awarded") ? gm.GetChoice("ch18_growth_awarded") : 0;
            if (want > already)
            {
                gm.AddGrowth(want - already);
                gm.RecordChoice("ch18_growth_awarded", want);
            }
        }
        else if (practice)
        {
            ColdTable.UnlockProgressFromResult(result, storyFirstClear: false);
        }

        if (practiceAgain)
        {
            Callable.From(() => StartCold(true, acquireLock: false)).CallDeferred();
            return;
        }

        DialogueManager.Instance?.SetCornerHudHidden(false);
        DialogueManager.Instance?.SetUiSuppressed(false);
        int grade = coldAwarded ? coldStoryGrade : result.Grade;
        string seq = grade switch { 0 => "cold_s", 1 => "cold_a", _ => "cold_b" };
        string route = grade switch { 0 => "cold_route_s", 1 => "cold_route_a", _ => "cold_route_b" };
        DialogueManager.Instance.PlaySequence(ChapterId, seq, () =>
        {
            DialogueManager.Instance.PlaySequence(ChapterId, route, () =>
            {
                DialogueManager.Instance.ShowChoice(ChapterId, "next", OnNextChosen);
            });
        });
    }

    private void OnNextChosen(int index)
    {
        string branch = index switch
        {
            0 => "ch18_next_said",
            1 => "ch18_next_ticket",
            2 => "ch18_next_note",
            _ => "",
        };
        if (branch != "")
            GameManager.Instance.RecordChoice(branch, index);

        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"next_{index}", () =>
        {
            // v1.28：出门前同框停顿——两个人先不说话
            SharedFramePause.Open(
                this,
                "18",
                "同框 · 玻璃房外",
                "店门还没关严。街上的风先到。\n你们可以先说下一句，也可以先停几秒。",
                "这一拍，她后来还记得。",
                () => dm.PlaySequence(ChapterId, "leave", FinishChapter));
        });
    }

    private void FinishChapter()
    {
        if (finished)
            return;
        finished = true;
        GameManager.Instance.RecordRelationshipEvent("jie", "ch18_date");
        GoToNextChapter("res://scenes/chapters/ch14/ch14.tscn", 14);
    }

    public override void _ExitTree()
    {
        StoryClock.ClearSegment();
        base._ExitTree();
    }
}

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

        var tw = CreateTween();
        tw.SetParallel(true);
        if (titleLabel != null)
            tw.TweenProperty(titleLabel, "modulate:a", 0.0f, 1.8f);
        if (subtitleLabel != null)
            tw.TweenProperty(subtitleLabel, "modulate:a", 0.0f, 1.8f);
        tw.Chain().TweenCallback(Callable.From(StartDate));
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
        DialogueManager.Instance.PlaySequence(ChapterId, "arrive", OpenLane);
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
                dm.PlaySequence(ChapterId, "cold_intro", StartCold);
            });
        });
    }

    private void StartCold()
    {
        DialogueManager.Instance?.SetUiSuppressed(true);
        var cold = new ColdTable();
        cold.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(cold);
        cold.Finished += result =>
        {
            if (GodotObject.IsInstanceValid(cold))
                cold.QueueFree();
            OnColdFinished(result);
        };
    }

    private void OnColdFinished(ColdTable.Result result)
    {
        var gm = GameManager.Instance;
        string key = result.Grade switch
        {
            0 => "ch18_cold_s",
            1 => "ch18_cold_a",
            _ => "ch18_cold_b",
        };
        gm.RecordChoice("ch18_cold", result.Grade);
        gm.RecordChoice(key, result.Grade);
        gm.RecordChoice("ch18_remark_echo", result.Grade);
        gm.RecordRelationshipEvent("jie", "ch18_remark_echo");
        foreach (var cardId in result.CardsUsed)
            gm.RecordChoice($"ch18_card_{cardId}", 1);

        // 卡册全等级发放；具体收了哪几张，背包详情按 ch18_card_* 逐张翻。
        gm.AddItem("cold_album");
        // 纪念物：票根人人有，合照要 A 以上，金卡只有 S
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

        // 战斗成长奖（数值策划线）：按历史最佳评级记账，重玩只补差额，不重复刷
        int want = NumericData.BattleAward(result.Grade);
        int already = gm.HasChoice("ch18_growth_awarded") ? gm.GetChoice("ch18_growth_awarded") : 0;
        if (want > already)
        {
            gm.AddGrowth(want - already);
            gm.RecordChoice("ch18_growth_awarded", want);
        }

        DialogueManager.Instance?.SetUiSuppressed(false);
        string seq = result.Grade switch { 0 => "cold_s", 1 => "cold_a", _ => "cold_b" };
        string route = result.Grade switch { 0 => "cold_route_s", 1 => "cold_route_a", _ => "cold_route_b" };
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
            dm.PlaySequence(ChapterId, "leave", FinishChapter);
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

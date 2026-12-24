using Godot;

/// <summary>
/// 第十七章：后来
///
/// 所有路径都走到同一件事：他靠自己的准备，到了说好的城市；
/// 几年后是一间有阳台的小屋，一张桌子，两把吉他，一串珠，一只猫。
/// 第十六章那五个字发没发出去，只改她记得的方式。
/// 桌上剩什么，看第十四章有没有把耳机分出去，以及那句好看有没有发出去。
/// 好感与勇气只改最后那一句的语气，不改他们有没有见面。
/// </summary>
public partial class Ch17 : ChapterBase
{
    private const string ChapterId = "ch17";

    private TextureRect home;
    private Control flavor;
    private bool finished;

    protected override void OnChapterReady()
    {
        GD.Print("第十七章：后来 —— 谁也不用放下自己的事。");

        // 回声：备忘录「今天天气晴」发出去之后，她存了截图
        LiveEvents.Fire(this, "ch17", "echo_ch16_jie_final");
        LiveEvents.Fire(this, "ch17", "echo_ch16_jie_silence"); // 沉默终选：requiresValue=99 才送达

        home = GetNode<TextureRect>("Home");
        var hotspots = GetNode<Control>("Hotspots");
        flavor = MakeFlavorLayer(hotspots, "ch17_home");
        flavor.Visible = false;

        UiSounds.WireAll(this);
        StoryClock.ClearSegment();
        RememberDesk();

        if (TryResumeChapter())
            return;
        FadeOutChapterTitles(titleLabel, subtitleLabel, 1.8f, StartMeet);
    }

    private Control MakeFlavorLayer(Control hotspotsRoot, string flavorId)
    {
        var layer = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hotspotsRoot.AddChild(layer);
        AddChild(FlavorSpots.Create(layer, flavorId));
        return layer;
    }

    private void StartMeet()
    {
        DialogueManager.Instance.PlaySequence(ChapterId, "meet", PlaySaid);
    }

    private void PlaySaid()
    {
        int idx = GameManager.Instance.GetChoice("ch16_final");
        string seq = idx switch
        {
            0 => "said_sent",
            1 => "said_soft",
            2 or 99 => "said_deleted", // 删掉 / 限时沉默：都是没发出去
            _ => "said_quiet",
        };
        DialogueManager.Instance.PlaySequence(ChapterId, seq, ShowHome);
    }

    private void ShowHome()
    {
        var tw = CreateTween();
        tw.TweenProperty(home, "modulate:a", 1.0f, 1.6f)
          .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tw.TweenCallback(Callable.From(() =>
        {
            flavor.Visible = true;
            var dm = DialogueManager.Instance;
            // 阳台亮起来时轻提桌面回声，不挡结局分支
            dm.ShowMetaToast("后来 · 桌面", "耳机、便签、那一点光——屋里还有几处能点。");
            dm.PlaySequence(ChapterId, "home", () =>
            {
                dm.PlaySequence(ChapterId, DeskSequence(), () =>
                {
                    if (GameManager.Instance.HasChoice("ch18_notice_seat"))
                        dm.PlaySequence(ChapterId, "home_draft", () => dm.PlaySequence(ChapterId, "home_close", PlayTravelEcho));
                    else
                        dm.PlaySequence(ChapterId, "home_close", PlayTravelEcho);
                });
            });
        }));
    }

    /// <summary>第十四章把右边那只耳机分出去，后来桌上就是一对。没分，就收在抽屉里。</summary>
    private void RememberDesk()
    {
        var gm = GameManager.Instance;
        if (gm.HasChoice("ch17_desk_pair") || gm.HasChoice("ch17_desk_his") || gm.HasChoice("ch17_desk_quiet"))
            return;
        string key = gm.GetChoice("ch14_heartbeat") switch
        {
            2 => "ch17_desk_pair",
            0 or 1 => "ch17_desk_his",
            _ => "ch17_desk_quiet",
        };
        gm.RecordChoice(key, 0);
    }

    private static string DeskSequence() => GameManager.Instance.GetChoice("ch14_heartbeat") switch
    {
        2 => "home_desk_pair",
        0 or 1 => "home_desk_his",
        _ => "home_desk_quiet",
    };

    private void PlayTone()
    {
        string seq = GameManager.Instance.GetEndingType() switch
        {
            EndingType.SunnyDay => "tone_sunny",
            EndingType.SouthWind => "tone_south",
            EndingType.NowIUnderstand => "tone_understand",
            _ => "tone_slow",
        };
        DialogueManager.Instance.PlaySequence(ChapterId, seq, PlayCard);
    }

    /// <summary>
    /// 旅行不只留在结算标签里。旧档可能只存了汇总节奏，因此同时认逐程记录、
    /// 手账和带回家的小东西；手势只认真正完成（值为 1）的记录。
    /// </summary>
    private void PlayTravelEcho()
    {
        var gm = GameManager.Instance;
        if (!HasTravelTrace(gm))
        {
            PlayTone();
            return;
        }

        int pace = TravelGesturePanel.GetPaceMode(gm);
        if (pace < 0 && gm.HasChoice("travel_pace_mode"))
            pace = gm.GetChoice("travel_pace_mode");
        string seq = pace switch
        {
            0 => "travel_echo_slow",
            1 => "travel_echo_care",
            2 => "travel_echo_play",
            _ => "travel_echo_keepsake",
        };
        // v1.28：先翻合订手账（若有），再进旅行回声对白
        if (TravelScrapbook.HasAnyPage(gm))
        {
            TravelScrapbook.Open(this, () =>
            {
                DialogueManager.Instance.PlaySequence(ChapterId, "travel_scrapbook_echo", () =>
                    DialogueManager.Instance.PlaySequence(ChapterId, seq, PlayTone));
            }, markRead: true);
        }
        else
        {
            DialogueManager.Instance.PlaySequence(ChapterId, seq, PlayTone);
        }
    }

    private static bool HasTravelTrace(GameManager gm)
    {
        if (gm == null)
            return false;
        if (TravelGesturePanel.GetPaceMode(gm) >= 0 || gm.HasChoice("travel_pace_mode"))
            return true;
        for (int chapter = 19; chapter <= 21; chapter++)
        {
            if (gm.GetChoice($"travel_gesture_{chapter}") == 1
                || gm.HasChoice($"travel_journal_{chapter}")
                || gm.HasChoice($"travel_pace_{chapter}"))
                return true;
        }
        return gm.HasItem("train_tickets") || gm.HasItem("ganjiang_photo") || gm.HasItem("shell_pair");
    }

    private void PlayCard()
    {
        DialogueManager.Instance.PlaySequence(ChapterId, "card", FinishChapter);
    }

    private void FinishChapter()
    {
        if (finished)
            return;
        finished = true;
        GameManager.Instance.RecordRelationshipEvent("jie", "ch17_home");
        GoToNextChapter("res://scenes/ui/demo_end/demo_end.tscn", 99);
    }

    public override void _ExitTree()
    {
        StoryClock.ClearSegment();
        base._ExitTree();
    }
}

using Godot;

/// <summary>
/// 第十七章：后来
///
/// 所有路径都走到同一件事：他靠自己的准备，到了说好的城市；
/// 几年后是一间有阳台的小屋。抵达之后，四种后来各自走独立终章。
/// 第十六章那五个字发没发出去，只改她记得的方式。
/// 桌上剩什么，看第十四章有没有把耳机分出去，以及那句好看有没有发出去。
/// 好感、勇气与隐藏物决定终章走晴天 / 南风 / 寄居蟹 / 开始懂了。
/// </summary>
public partial class Ch17 : ChapterBase
{
    private const string ChapterId = "ch17";

    private TextureRect home;
    private Control flavor;
    private bool finished;
    private bool endingHomeArtApplied;
    private string resumeSequence = "";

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

    public override bool RestoreChapterProgress(ChapterProgressSave progress)
    {
        if (progress == null)
            return false;
        if (string.IsNullOrEmpty(progress.sequenceId) && string.IsNullOrEmpty(progress.choiceGroupId))
            return false;

        resumeSequence = progress.sequenceId ?? "";
        if (titleLabel != null)
            titleLabel.Modulate = new Color(1, 1, 1, 0);
        if (subtitleLabel != null)
            subtitleLabel.Modulate = new Color(1, 1, 1, 0);

        if (ResumeShowsHome(resumeSequence) && home != null)
        {
            home.Modulate = Colors.White;
            ArtAnchor.BindVisible(home);
            if (ResumeShowsFinale(resumeSequence))
                ApplyEndingHomeArt();
            else
                SetHomeFlavorVisible(true);
        }
        return true;
    }

    protected override void OnResumeSequenceFinished()
    {
        ContinueAfterResume(resumeSequence);
    }

    private static bool ResumeShowsHome(string sequenceId)
    {
        if (string.IsNullOrEmpty(sequenceId))
            return false;
        return sequenceId == "home"
            || sequenceId.StartsWith("home_")
            || sequenceId.StartsWith("travel_")
            || ResumeShowsFinale(sequenceId);
    }

    private static bool ResumeShowsFinale(string sequenceId)
    {
        if (string.IsNullOrEmpty(sequenceId))
            return false;
        return sequenceId.StartsWith("finale_")
            || sequenceId.StartsWith("card_")
            || sequenceId.StartsWith("tone_");
    }

    private void ContinueAfterResume(string sequenceId)
    {
        string key = EndingKey();
        if (sequenceId == "meet")
        {
            PlaySaid();
            return;
        }
        if (sequenceId.StartsWith("said_"))
        {
            ShowHome();
            return;
        }
        if (sequenceId == "home")
        {
            DialogueManager.Instance.PlaySequence(ChapterId, DeskSequence(), () =>
            {
                if (GameManager.Instance.HasChoice("ch18_notice_seat"))
                    DialogueManager.Instance.PlaySequence(ChapterId, "home_draft", () => DialogueManager.Instance.PlaySequence(ChapterId, "home_close", PlayTravelEcho));
                else
                    DialogueManager.Instance.PlaySequence(ChapterId, "home_close", PlayTravelEcho);
            });
            return;
        }
        if (sequenceId.StartsWith("home_desk_"))
        {
            if (GameManager.Instance.HasChoice("ch18_notice_seat"))
                DialogueManager.Instance.PlaySequence(ChapterId, "home_draft", () => DialogueManager.Instance.PlaySequence(ChapterId, "home_close", PlayTravelEcho));
            else
                DialogueManager.Instance.PlaySequence(ChapterId, "home_close", PlayTravelEcho);
            return;
        }
        if (sequenceId == "home_draft")
        {
            DialogueManager.Instance.PlaySequence(ChapterId, "home_close", PlayTravelEcho);
            return;
        }
        if (sequenceId == "home_close" || sequenceId == "travel_scrapbook_echo" || sequenceId.StartsWith("travel_echo_"))
        {
            PlayTravelEcho();
            return;
        }
        if (sequenceId == $"finale_{key}_open")
        {
            PlayKeepsakeEcho();
            return;
        }
        if (sequenceId == $"finale_{key}_keepsakes")
        {
            PlayRideEcho();
            return;
        }
        if (sequenceId == $"finale_{key}_ride_safe" || sequenceId == $"finale_{key}_ride_gamble")
        {
            PlayFinaleClose();
            return;
        }
        if (sequenceId == $"finale_{key}_close")
        {
            PlayCard();
            return;
        }
        if (sequenceId == $"card_{key}" || sequenceId.StartsWith("tone_"))
        {
            FinishChapter();
            return;
        }
        PlayFinale();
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
            ArtAnchor.BindVisible(home);
            SetHomeFlavorVisible(true);
            var dm = DialogueManager.Instance;
            // 阳台亮起来时轻提桌面回声，不挡结局分支
            dm.ShowMetaToast("后来 · 桌面", "吉他、绿植、那一点光——屋里还有几处能点。");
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

    /// <summary>四种后来换不同的屋里光。缺图时仍用原来的阳台。</summary>
    private void ApplyEndingHomeArt()
    {
        string path = GameManager.Instance.GetEndingType() switch
        {
            EndingType.SunnyDay => "res://assets/art/backgrounds/ending_sunny_cg.jpg",
            EndingType.SouthWind => "res://assets/art/backgrounds/ending_south_cg.jpg",
            EndingType.NowIUnderstand => "res://assets/art/backgrounds/ending_hidden_cg.jpg",
            _ => "res://assets/art/backgrounds/ending_hermit_cg.jpg",
        };
        if (home != null && ResourceLoader.Exists(path))
        {
            home.Texture = GD.Load<Texture2D>(path);
            endingHomeArtApplied = true;
            ArtAnchor.BindVisible(home);
            SetHomeFlavorVisible(false);
        }
    }

    /// <summary>小屋闲笔只在原来的阳台底图上开。结局 CG 构图对不上，换图后关掉。</summary>
    private void SetHomeFlavorVisible(bool visible)
    {
        if (flavor != null)
            flavor.Visible = visible && !endingHomeArtApplied;
    }

    private static string EndingKey() => GameManager.Instance.GetEndingType() switch
    {
        EndingType.SunnyDay => "sunny",
        EndingType.SouthWind => "south",
        EndingType.NowIUnderstand => "hidden",
        _ => "hermit",
    };

    private void PlayFinale()
    {
        ApplyEndingHomeArt();
        string key = EndingKey();
        TryPlayEndingVoice(key);
        DialogueManager.Instance.PlaySequence(ChapterId, $"finale_{key}_open", PlayKeepsakeEcho);
    }

    /// <summary>结局独白可选实录。把 ending_{key}_open.ogg 放进 assets/audio/voice 即可。</summary>
    private void TryPlayEndingVoice(string key)
    {
        string path = VoiceClip.Resolve("", $"ending_{key}_open");
        if (string.IsNullOrEmpty(path))
            return;
        var player = new AudioStreamPlayer { Name = "EndingVoice", VolumeDb = -6f };
        AddChild(player);
        player.Stream = GD.Load<AudioStream>(path);
        player.Play();
    }

    private void PlayKeepsakeEcho()
    {
        var gm = GameManager.Instance;
        bool any = gm.HasHiddenItem("lighter") || gm.HasHiddenItem("light_orb")
            || gm.HasHiddenItem("earphone") || gm.HasHiddenItem("cracker");
        if (!any)
        {
            PlayRideEcho();
            return;
        }
        DialogueManager.Instance.PlaySequence(ChapterId, $"finale_{EndingKey()}_keepsakes", PlayRideEcho);
    }

    private void PlayRideEcho()
    {
        var gm = GameManager.Instance;
        if (!gm.HasChoice("ch12_charge1"))
        {
            PlayFinaleClose();
            return;
        }
        string ride = gm.GetChoice("ch12_charge1") == 1 ? "ride_gamble" : "ride_safe";
        DialogueManager.Instance.PlaySequence(ChapterId, $"finale_{EndingKey()}_{ride}", PlayFinaleClose);
    }

    private void PlayFinaleClose()
    {
        string key = EndingKey();
        DialogueManager.Instance.PlaySequence(ChapterId, $"finale_{key}_close", PlayCard);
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
            PlayFinale();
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
                    DialogueManager.Instance.PlaySequence(ChapterId, seq, PlayFinale));
            }, markRead: true);
        }
        else
        {
            DialogueManager.Instance.PlaySequence(ChapterId, seq, PlayFinale);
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
        DialogueManager.Instance.PlaySequence(ChapterId, $"card_{EndingKey()}", FinishChapter);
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

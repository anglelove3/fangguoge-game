using Godot;
using System.Collections.Generic;

/// <summary>
/// 第四章：星月（正式分手章，第三轮立项）
///
/// 电话里那句「对不起」之后，他跑到星月广场。她站在喷泉边上，没回头。
/// 以前分过一次又复合过——这次是真的。
///
/// 【流程】
/// 开场独白 → 热点探索（喷泉/门楼/灯柱）→ 见她 → 拉扯演出（TugOfWar）→
/// 心声三选一（再抱一下/问一个问题/看着她走）→ 放手长镜头 → 尾声 → 接《晚安》
///
/// 【拉扯演出】她说要走 → TugOfWar：按住=抓住手腕，追不上=滑脱，松开=主动放手。
/// 两条路同一个结局，演出文本不同。主动松开勇气 +4，滑脱 +2。
///
/// 【放手长镜头】outro 前背景缓拉远（Scale 1.0→0.94），月亮变大，只剩喷泉声。
/// </summary>
public partial class Ch04 : ChapterBase
{
    private const string ChapterId = "ch04"; // 对应 data/dialogues/ch04.json
    private Button fountainBtn, gateBtn, lampBtn, herBtn;
    private Label hintLabel;
    private Control hotspotsRoot;
    private readonly HashSet<string> foundItems = new();
    private readonly Dictionary<string, Tween> guides = new();
    private readonly Dictionary<string, Control> glows = new();
    private bool meetDone;
    private bool tugDone;
    private bool finished;

    public override void _Ready()
    {
        try
        {
        base._Ready();

        hintLabel = GetNode<Label>("HintLabel");
        hotspotsRoot = GetNode<Control>("Hotspots");
        fountainBtn = GetNode<Button>("Hotspots/FountainBtn");
        gateBtn = GetNode<Button>("Hotspots/GateBtn");
        lampBtn = GetNode<Button>("Hotspots/LampBtn");
        herBtn = GetNode<Button>("Hotspots/HerBtn");

        fountainBtn.Pressed += () => OnHotspot("fountain", fountainBtn);
        gateBtn.Pressed += () => OnHotspot("gate", gateBtn);
        lampBtn.Pressed += () => OnHotspot("lamp", lampBtn);
        herBtn.Pressed += OnHerPressed;
        // 三处没看完之前，她不接点击，也不挡住喷泉。
        herBtn.Disabled = true;
        herBtn.MouseFilter = Control.MouseFilterEnum.Ignore;

        // 热点按美术图钉住
        ArtAnchor.TrackFraction(fountainBtn, new Rect2(0.34f, 0.50f, 0.36f, 0.42f)); // 喷泉
        ArtAnchor.TrackFraction(gateBtn, new Rect2(0.78f, 0.30f, 0.20f, 0.38f));    // 右侧玻璃门楼
        ArtAnchor.TrackFraction(lampBtn, new Rect2(0.16f, 0.28f, 0.09f, 0.50f));    // 左边最近的那根灯柱
        ArtAnchor.TrackFraction(herBtn, new Rect2(0.42f, 0.58f, 0.12f, 0.20f));     // 坐在喷泉左沿的她
        
        UiSounds.WireAll(this);

        // "点万物有回应"：月亮、门楼上沿、路灯（data/flavor/ch04.json，坐标避开主线热点）
        AddChild(FlavorSpots.Create(hotspotsRoot, "ch04"));
        fountainBtn.MoveToFront();
        gateBtn.MoveToFront();
        lampBtn.MoveToFront();
        herBtn.MoveToFront();


        // 标题淡出
        FadeOutChapterTitles(titleLabel, subtitleLabel);

        // 第三轮 F6 修复：intro 播完必须放开热点——旧版回调传 null，
        // hotspotsRoot 永远不可见，玩家点哪儿都没反应（整个章卡死在开场）
        var dm = DialogueManager.Instance;
        var gm = GameManager.Instance;
        bool ng = IsNgRun(gm);

        void OpenExplore()
        {
            // 二周目若已经认真走过这三处，就不再把同一条路硬走一遍。
            // 只替玩家省去找路，见她之后的每一步仍要亲手走。
            if (ng && gm != null && gm.HasChoice("ch04_done_explore") && !gm.HasChoice("ch04_ng_skip"))
            {
                gm.RecordChoice("ch04_ng_skip", 1);
                dm.PlaySequence(ChapterId, "explore_skip", SkipExploration);
                return;
            }

            hotspotsRoot.Visible = true;
            hintLabel.Visible = true;
            ShowPlaceGuides();
            ChapterObjectives.SetBeat(4, "先走一圈，再去喷泉边见她");
            HotspotGlow.AttachClickCue(fountainBtn, "click_cue_ch04_fountain", "点这里");
            // 重锤章不弹 MetaToast 闲笔；探索若半天不点，hint 再轻提一句 + 弱箭头
            GetTree().CreateTimer(7.5).Timeout += () =>
            {
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
                    return;
                if (foundItems.Count > 0 || !hintLabel.Visible)
                    return;
                hintLabel.Text = "喷泉、门楼、灯柱——先走一圈，再去见她。";
                HotspotGlow.ShowIdleArrow(fountainBtn);
            };
        }

        void PlayIntro()
        {
            dm.PlaySequence(ChapterId, "intro", OpenExplore);
        }

        if (TryResumeChapter())
        {
            GD.Print("[星月] 从章内进度续上");
        }
        else if (ng && gm != null && !gm.HasChoice("ch04_ng"))
        {
            gm.RecordChoice("ch04_ng", 1);
            dm.PlaySequence(ChapterId, "intro_ng", PlayIntro);
        }
        else
        {
            PlayIntro();
        }
        GD.Print("[星月] _Ready 完成，热点已放开");
        }
        catch (System.Exception e)
        {
            GD.PrintErr($"[星月] _Ready 异常: {e}");
        }
    }

    private void OnHotspot(string id, Button btn)
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || foundItems.Contains(id))
            return;
        foundItems.Add(id);
        StopGuide(id);
        HotspotGlow.Sparkle(btn);
        btn.Disabled = true;
        dm.PlaySequence(ChapterId, $"explore_{id}", () =>
        {
            if (foundItems.Count >= 3 && !meetDone)
            {
                if (GameManager.Instance?.HasChoice("ch04_done_explore") != true)
                    GameManager.Instance?.RecordChoice("ch04_done_explore", 1);
                UnlockHer();
                dm.PlaySequence(ChapterId, "all_found", null);
                hintLabel.Text = "（她在喷泉边。点她走过去。）";
            }
        });
    }

    private static bool IsNgRun(GameManager gm) =>
        gm != null && (gm.HasChoice("ng_plus")
            || gm.HasChoice("ending_seen_1") || gm.HasChoice("ending_seen_2")
            || gm.HasChoice("ending_seen_3") || gm.HasChoice("ending_seen_4"));

    /// <summary>走过一遍的路不再设卡；认出喷泉边的人，故事仍从见她开始。</summary>
    private void SkipExploration()
    {
        foundItems.Add("fountain");
        foundItems.Add("gate");
        foundItems.Add("lamp");
        OnHerPressed();
    }

    /// <summary>开场之后，喷泉、门楼、灯柱轮流轻轻发光。</summary>
    private void ShowPlaceGuides()
    {
        Guide("fountain", fountainBtn, 0f);
        Guide("gate", gateBtn, 0.35f);
        Guide("lamp", lampBtn, 0.7f);
    }

    private void Guide(string id, Button btn, float delay)
    {
        var glowRoot = HotspotGlow.Attach(btn);
        glows[id] = glowRoot;
        var glow = glowRoot.GetNode<TextureRect>("SoftGlow");
        if (GameSettings.Instance?.ReduceMotion == true)
        {
            glow.Modulate = new Color(1, 1, 1, 0.35f);
            guides[id] = null;
            return;
        }
        var tween = glow.CreateTween();
        tween.SetLoops();
        tween.TweenInterval(delay);
        tween.TweenProperty(glow, "modulate:a", 0.55f, 0.7f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", 0.1f, 0.9f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        guides[id] = tween;
    }

    private void StopGuide(string id)
    {
        if (guides.TryGetValue(id, out var tween) && tween != null && tween.IsValid())
            tween.Kill();
        guides.Remove(id);
    }

    /// <summary>三处都看过，光改到她身上，这才点得动。</summary>
    private void UnlockHer()
    {
        herBtn.Disabled = false;
        herBtn.MouseFilter = Control.MouseFilterEnum.Stop;
        Guide("her", herBtn, 0f);
        ChapterObjectives.SetBeat(4, "她在喷泉边——点她走过去");
        HotspotGlow.AttachClickCue(herBtn, "click_cue_ch04_her", "点她");
    }

    /// <summary>见她 → 拉扯演出</summary>
    private void OnHerPressed()
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsBusy || meetDone || foundItems.Count < 3)
            return;
        meetDone = true;
        StopGuide("her");
        herBtn.Visible = false;
        HotspotGlow.Sparkle(herBtn);
        ChapterObjectives.Complete(4, "meet");
        ChapterObjectives.SetBeat(4, "抓住或松开——这一下只改心情");

        dm.PlaySequence(ChapterId, "meet", () =>
        {
            // 第三轮：她视角的 13 秒——他走过去之前，她的手机震过。
            // 那条消息他没看见。谁发的、她为什么没回——不解释。
            AddChild(new HerPovMoment(() =>
            {
            // 拉扯演出：抓住她的手腕
            AddChild(new TugOfWar(released =>
            {
                tugDone = true;
                ChapterObjectives.Complete(4, "tug");
                ChapterObjectives.ClearBeatOverride();
                // 主动松开勇气 +4（放手的人更勇敢），滑脱 +2
                GameManager.Instance.AddCourage(released ? 4 : 2);
                string seq = released ? "tug_release" : "tug_slip";
                DialogueManager.Instance.PlaySequence(ChapterId, seq, OnTugResolved);
            }));
            }));
        });
    }

    /// <summary>拉扯落幕 → 余波 → 心声三选一 → 放手长镜头 → 尾声</summary>
    private void OnTugResolved()
    {
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, "aftermath", () =>
        {
            dm.PlaySequence(ChapterId, "outro", () =>
            {
                if (finished)
                    return;
                finished = true;

                // 放手长镜头：背景缓缓拉远；减弱动效跳过长推镜
                bool calm = GameSettings.Instance?.ReduceMotion == true;
                var bg = GetNodeOrNull<TextureRect>("Background");
                if (bg != null && !calm)
                {
                    bg.PivotOffset = GetViewportRect().Size / 2f;
                    var drift = CreateTween();
                    drift.SetParallel(true);
                    drift.TweenProperty(bg, "scale", new Vector2(0.94f, 0.94f), 18.0)
                        .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
                }
                // BGM 停（只剩喷泉的环境音），再接下一章
                AudioManager.Instance?.PlayBgm("", 0f, calm ? 1.2f : 3.0f);

                GetTree().CreateTimer(calm ? 1.6 : 5.0).Timeout += () =>
                {
                    GoToNextChapter("res://scenes/chapters/ch05/ch05.tscn", 5);
                };
            });
        });
    }
}

using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// "点万物有回应"（第十二轮）
///
/// 【这是什么】
/// 每个章节的场景里，除了主线热点之外，还藏着 2~3 处"没任务、没奖励"的小地方：
/// 窗边的月亮、柜门上的照片、桌上的泡面……点一下，主角会冒一句心里话。
/// 不看也不会卡关，看了就像在场景里多待了一会儿——这是给"喜欢乱点"的玩家的礼物。
///
/// 【数据在哪】
/// data/flavor/{章节id}.json：每个点带 id、坐标（0~1 的比例）、是否只看一次、要说的话。
/// 改文案、调位置都不用碰代码。
///
/// 【交互约定】
///   - 隐形按钮（和主线热点同一套：悬停柔光、点击星光、没有框）；
///   - 对白进行中：角落仍会弱闪；点一下先「心声掠过」，不打断主对白（R1·H1）；
///   - 手机等全屏模态开着 → 仍不响应；
///   - 发呆 20 秒 → 还没点过的小地方轻轻眨一下光。
/// </summary>
public partial class FlavorSpots : Control
{
    private class Spot
    {
        public string Id = "";
        public bool Once = true;
        public List<DialogueLine> Lines = new();
        public Button Btn;
        public Control Glow;
        public bool Used;
    }

    private readonly List<Spot> spots = new();
    private ulong lastActivityMsec;
    private ulong lastDialoguePulseMsec;
    private const ulong IdleHintDelayMsec = 20000;
    private const ulong DialoguePulseMsec = 4500;
    private string chapterKey = "";

    /// <summary>这一幕里还没点开的"只看一次"小地方（章末错过计数用）</summary>
    public int UnusedOnceCount
    {
        get
        {
            int n = 0;
            foreach (var s in spots)
                if (s.Once && !s.Used)
                    n++;
            return n;
        }
    }

    /// <summary>
    /// 数据文件结构：{ "spots": [ { id, x, y, w, h, once, lines:[{speaker,text}] } ] }
    /// x/y/w/h 都是 0~1 的比例（相对整个屏幕）
    /// </summary>
    private class FlavorFile
    {
        public List<FlavorSpotEntry> Spots { get; set; } = new();
    }

    private class FlavorSpotEntry
    {
        public string Id { get; set; } = "";
        public float X { get; set; }
        public float Y { get; set; }
        public float W { get; set; } = 0.08f;
        public float H { get; set; } = 0.08f;
        public bool Once { get; set; } = true;
        public List<DialogueLine> Lines { get; set; } = new();
    }

    /// <summary>
    /// 给章节挂上"点万物有回应"。挂完返回这个节点（挂着发呆提示的计时器）。
    /// 章节在 OnChapterReady 里调用：
    ///   AddChild(FlavorSpots.Create(hotspotsRoot, "ch01"));
    /// </summary>
    public static FlavorSpots Create(Control hotspotsRoot, string chapterId)
    {
        var host = new FlavorSpots();
        host.Name = "FlavorSpots";
        host.chapterKey = chapterId;

        // 【第三轮】先看一眼文件在不在：缺表是"这一幕没配点位"，不是故障——
        // 以前直接走 LoadJson 会打出"[数据] 找不到文件"，看着像 bug，其实只是这一幕没写。
        string path = $"res://data/flavor/{chapterId}.json";
        if (!FileAccess.FileExists(path))
        {
            GD.Print($"[风味] 本场景没有点位表，跳过：{chapterId}");
            return host;
        }
        var file = DataStore.LoadJson<FlavorFile>(path);
        if (file == null || file.Spots.Count == 0)
            return host; // 没配数据就静静地什么都不做

        foreach (var def in file.Spots)
        {
            var spot = new Spot { Id = def.Id, Once = def.Once, Lines = def.Lines };

            var btn = new Button
            {
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                Flat = true,
                FocusMode = FocusModeEnum.None,
            };
            // 先挂进树里再登记坐标：ArtAnchor 要拿得到 Viewport 才算得出位置。
            // （老顺序里按钮还是"孤儿节点"，GetViewport() 为空 → 位置尺寸全停在 0×0，
            //  结果"点万物有回应"变成一个躲在左上角、面积零点的小点，玩家永远点不到。）
            hotspotsRoot.AddChild(btn);
            // 比例（1920×1080 设计稿）→ 美术图坐标：背景 cover 缩放时小地方也贴在原处
            ArtAnchor.TrackFraction(btn, new Rect2(def.X, def.Y, def.W, def.H));
            btn.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            btn.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
            btn.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
            btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

            spot.Btn = btn;
            spot.Glow = HotspotGlow.Attach(btn);
            btn.Pressed += () => host.OnSpotPressed(spot);

            host.spots.Add(spot);
        }

        return host;
    }

    private void OnSpotPressed(Spot spot)
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsUiSuppressed)
            return; // 手机/背包等全屏模态：不理
        if (spot.Once && spot.Used)
            return;
        if (spot.Lines == null || spot.Lines.Count == 0)
            return;

        lastActivityMsec = Time.GetTicksMsec();
        HotspotGlow.Sparkle(spot.Btn);
        AudioManager.Instance?.PlaySfx(AudioManager.SfxConfirmSoft, -14f, 0.05f);
        var ripple = new RippleFx
        {
            Position = spot.Btn.GlobalPosition + spot.Btn.Size / 2f,
        };
        GetTree().CurrentScene?.AddChild(ripple);

        // H1：对白进行中不抢主线——心声掠过一句，仍算点过
        if (dm.IsBusy)
        {
            spot.Used = true;
            if (spot.Once && !string.IsNullOrEmpty(chapterKey))
                GameManager.Instance?.MarkPageSeen($"flavor_{chapterKey}_{spot.Id}");
            string whisper = spot.Lines[0]?.Text ?? "";
            if (whisper.Length > 36)
                whisper = whisper.Substring(0, 36) + "…";
            dm.ShowMetaToast("角落还活着", string.IsNullOrEmpty(whisper) ? "对白空档时，角落也能点。" : whisper);
            return;
        }

        spot.Used = true;
        if (spot.Once && !string.IsNullOrEmpty(chapterKey))
            GameManager.Instance?.MarkPageSeen($"flavor_{chapterKey}_{spot.Id}");

        dm.PlayLines(spot.Lines);
    }

    /// <summary>
    /// 真接线闲笔白名单（代码里 FlavorSpots.Create 用过的 stem）。
    /// 选章完成度 /「这一路」下一步共用；归档孤儿不进分母。
    /// </summary>
    public static readonly string[] WiredStems =
    {
        "prologue",
        "ch01", "ch02", "ch03", "ch04", "ch05", "ch06",
        "ch07_lab", "ch07_lanting",
        "ch08",
        "ch09_dorm", "ch09_rmt", "ch09_wjy",
        "ch10_dorm", "ch10_lab", "ch10_wedding",
        "ch11_dorm", "ch11_lab", "ch11_river",
        "ch12_dorm", "ch12_shop",
        "ch13_street", "ch13_bank",
        "ch14_gate", "ch14_campus", "ch14_xiaoguan", "ch14_lab",
        "ch15_hall", "ch15_booth",
        "ch16_lab",
        "ch17_home",
        "ch18", "ch19", "ch20", "ch21",
    };

    private class FlavorCountFile
    {
        public List<FlavorSpotEntry> Spots { get; set; } = new();
    }

    /// <summary>某一章的闲笔完成度（seen/total）。只统计白名单里、且文件名前缀对得上的表。</summary>
    public static void CountForChapter(int chapter, GameManager gm, out int seen, out int total)
    {
        seen = 0;
        total = 0;
        if (gm == null)
            return;
        string prefix = chapter == 0 ? "prologue" : $"ch{chapter:00}";
        foreach (var stem in WiredStems)
        {
            if (stem != prefix && !stem.StartsWith(prefix + "_"))
                continue;
            string path = $"res://data/flavor/{stem}.json";
            if (!FileAccess.FileExists(path))
                continue;
            var file = DataStore.LoadJson<FlavorCountFile>(path);
            if (file?.Spots == null)
                continue;
            foreach (var spot in file.Spots)
            {
                total++;
                if (gm.HasSeenPage($"flavor_{stem}_{spot.Id}"))
                    seen++;
            }
        }
    }

    /// <summary>发呆 20 秒 → 未点处呼吸；对白中每 4.5 秒弱闪（H1，不被跳过吃掉）。</summary>
    public override void _Process(double delta)
    {
        var dm = DialogueManager.Instance;
        if (dm == null || dm.IsUiSuppressed)
        {
            lastActivityMsec = Time.GetTicksMsec();
            return;
        }

        if (dm.IsBusy)
        {
            // 对白/已读跳过时仍提示「角落可点」，不把计时清零吃掉引导
            if (Time.GetTicksMsec() - lastDialoguePulseMsec < DialoguePulseMsec)
                return;
            lastDialoguePulseMsec = Time.GetTicksMsec();
            PulseUnused(0.25f);
            return;
        }

        if (Time.GetTicksMsec() - lastActivityMsec < IdleHintDelayMsec)
            return;

        lastActivityMsec = Time.GetTicksMsec();
        PulseUnused(0.35f);
    }

    private void PulseUnused(float step)
    {
        float delay = 0f;
        foreach (var spot in spots)
        {
            if (spot.Once && spot.Used)
                continue;
            if (!GodotObject.IsInstanceValid(spot.Btn) || !spot.Btn.IsVisibleInTree())
                continue;
            HotspotGlow.Pulse(spot.Glow, delay);
            delay += step;
        }
    }
}

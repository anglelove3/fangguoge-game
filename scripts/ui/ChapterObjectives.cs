using Godot;
using System.Collections.Generic;
using System.Text.Json.Serialization;

/// <summary>
/// 章目标清单 + 本幕眉题（S2：让系统从「插曲」变成看得见的主循环）。
/// 数据在 data/text/chapter_objectives.json；完成度读存档 choice。
/// </summary>
public static class ChapterObjectives
{
    public class GoalDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("text")] public string Text { get; set; } = "";
        [JsonPropertyName("done_choice")] public string DoneChoice { get; set; } = "";
        [JsonPropertyName("optional")] public bool Optional { get; set; }
    }

    public class ChapterDef
    {
        [JsonPropertyName("beat")] public string Beat { get; set; } = "";
        [JsonPropertyName("goals")] public List<GoalDef> Goals { get; set; } = new();
    }

    public class FileRoot
    {
        [JsonPropertyName("chapters")] public Dictionary<string, ChapterDef> Chapters { get; set; } = new();
    }

    private static FileRoot cache;
    private static string beatOverride = "";
    private static int beatChapter = -1;

    public static ChapterDef Get(int chapter)
    {
        cache ??= DataStore.LoadJson<FileRoot>("res://data/text/chapter_objectives.json") ?? new FileRoot();
        return cache.Chapters != null && cache.Chapters.TryGetValue(chapter.ToString(), out var def)
            ? def
            : null;
    }

    public static bool IsDone(GoalDef goal, GameManager gm)
    {
        if (goal == null || gm == null || string.IsNullOrEmpty(goal.DoneChoice))
            return false;
        return gm.HasChoice(goal.DoneChoice);
    }

    /// <summary>
    /// 标记目标完成。只写 obj_ 命名空间，避免覆盖剧情用的 done_choice（如 ch18_cold 评级）。
    /// JSON 里若 done_choice 已是剧情键，由章内原逻辑记账，HUD 靠 ChoiceRecorded 刷新。
    /// </summary>
    public static void Complete(int chapter, string goalId)
    {
        var gm = GameManager.Instance;
        if (gm == null || string.IsNullOrEmpty(goalId))
            return;
        string key = $"obj_ch{chapter:D2}_{goalId}";
        var def = Get(chapter);
        var goal = def?.Goals?.Find(g => g.Id == goalId);
        // JSON 指定了 obj_ 键则用它，否则用约定键
        if (goal != null && !string.IsNullOrEmpty(goal.DoneChoice) && goal.DoneChoice.StartsWith("obj_"))
            key = goal.DoneChoice;
        if (!gm.HasChoice(key))
            gm.RecordChoice(key, 1);
        else
            ChapterObjectiveHud.RefreshAll();
    }

    /// <summary>临时覆盖本幕眉题（组件开场时用，空串则恢复 JSON）。</summary>
    public static void SetBeat(int chapter, string beat)
    {
        beatChapter = chapter;
        beatOverride = beat ?? "";
        ChapterObjectiveHud.RefreshAll();
    }

    public static void ClearBeatOverride()
    {
        beatOverride = "";
        beatChapter = -1;
        ChapterObjectiveHud.RefreshAll();
    }

    public static string CurrentBeat(int chapter)
    {
        if (beatChapter == chapter && !string.IsNullOrEmpty(beatOverride))
            return beatOverride;
        return Get(chapter)?.Beat ?? "";
    }

    public static void AttachToChapter(ChapterBase host)
    {
        if (host == null || Get(host.ChapterIndex) == null)
            return;
        // 序章靠场景里的微光带路，不挂说明书式目标条
        if (host.ChapterIndex == 0)
            return;
        ChapterObjectiveHud.Show(host);
    }
}

/// <summary>左上角纸笺目标条：本幕一句 + 2～3 条勾选。可收成一条窄纸签。</summary>
public partial class ChapterObjectiveHud : Control
{
    private int chapter;
    private Label beatLabel;
    private VBoxContainer goalBox;
    private PanelContainer panel;
    private Button foldBtn;
    private bool collapsed;
    private const float HudWidth = 304f;
    private static readonly List<ChapterObjectiveHud> Live = new();

    public static void Show(ChapterBase host)
    {
        if (host == null)
            return;
        var existing = host.GetNodeOrNull<ChapterObjectiveHud>("ChapterObjectiveHud");
        if (existing != null)
        {
            existing.Refresh();
            return;
        }
        var hud = new ChapterObjectiveHud { Name = "ChapterObjectiveHud" };
        host.AddChild(hud);
        // 挂到 HudLayer，跟背包同层，全屏玩法时可一并藏
        var layer = host.GetNodeOrNull<CanvasLayer>("HudLayer");
        if (layer != null)
            hud.Reparent(layer, false);
        hud.Build(host.ChapterIndex);
    }

    public static void RefreshAll()
    {
        for (int i = Live.Count - 1; i >= 0; i--)
        {
            var h = Live[i];
            if (!GodotObject.IsInstanceValid(h) || !h.IsInsideTree())
            {
                Live.RemoveAt(i);
                continue;
            }
            h.Refresh();
        }
    }

    public static void SetVisibleGlobal(bool visible)
    {
        foreach (var h in Live)
        {
            if (GodotObject.IsInstanceValid(h))
                h.Visible = visible;
        }
    }

    public override void _EnterTree()
    {
        if (!Live.Contains(this))
            Live.Add(this);
        GameManager.ChoiceRecorded += OnChoice;
    }


    private void OnChoice(string _id, int _opt) => Refresh();

    private void Build(int chapterIndex)
    {
        chapter = chapterIndex;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.TopLeft);
        OffsetLeft = 24;
        OffsetTop = 86; // 让开左上角「背包」按钮，避免叠成一团
        OffsetRight = 24 + HudWidth;
        OffsetBottom = 280;
        CustomMinimumSize = new Vector2(HudWidth, 0);

        panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", PanelStyle());
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        panel.CustomMinimumSize = new Vector2(HudWidth, 0);
        AddChild(panel);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 6);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        panel.AddChild(col);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 8);
        col.AddChild(head);

        var title = new Label
        {
            Text = "这一章",
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        title.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(14));
        title.AddThemeColorOverride("font_color", PaperUi.Muted);
        head.AddChild(title);

        foldBtn = new Button
        {
            Text = "收起",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(52, 26),
        };
        foldBtn.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(13));
        foldBtn.AddThemeColorOverride("font_color", PaperUi.InkSoft);
        foldBtn.AddThemeStyleboxOverride("normal", FoldStyle(new Color(0.93f, 0.88f, 0.78f, 0.9f)));
        foldBtn.AddThemeStyleboxOverride("hover", FoldStyle(new Color(0.98f, 0.94f, 0.86f, 0.96f)));
        foldBtn.AddThemeStyleboxOverride("pressed", FoldStyle(new Color(0.86f, 0.78f, 0.64f, 0.96f)));
        foldBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        foldBtn.Pressed += ToggleCollapsed;
        head.AddChild(foldBtn);
        DialogueManager.RegisterPriorityControl(foldBtn);
        DialogueManager.RegisterPriorityControl(panel);

        beatLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(HudWidth - 28f, 0),
        };
        beatLabel.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(17));
        beatLabel.AddThemeColorOverride("font_color", PaperUi.Ink);
        col.AddChild(beatLabel);

        goalBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        goalBox.AddThemeConstantOverride("separation", 3);
        goalBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        col.AddChild(goalBox);

        Refresh();
        CallDeferred(nameof(FitHeight));
    }

    public override void _ExitTree()
    {
        Live.Remove(this);
        GameManager.ChoiceRecorded -= OnChoice;
        if (foldBtn != null)
            DialogueManager.UnregisterPriorityControl(foldBtn);
        if (panel != null)
            DialogueManager.UnregisterPriorityControl(panel);
    }

    private void ToggleCollapsed()
    {
        collapsed = !collapsed;
        ApplyCollapsed();
    }

    private void ApplyCollapsed()
    {
        if (beatLabel != null)
            beatLabel.Visible = !collapsed && !string.IsNullOrEmpty(beatLabel.Text);
        if (goalBox != null)
            goalBox.Visible = !collapsed;
        if (foldBtn != null)
            foldBtn.Text = collapsed ? "展开" : "收起";
        FitHeight();
    }

    private void FitHeight()
    {
        if (panel == null)
            return;
        float h = Mathf.Max(collapsed ? 40f : 88f, panel.GetCombinedMinimumSize().Y);
        OffsetBottom = OffsetTop + h;
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public void Refresh()
    {
        var def = ChapterObjectives.Get(chapter);
        var gm = GameManager.Instance;
        if (def == null || beatLabel == null || goalBox == null)
        {
            Visible = false;
            return;
        }

        string beat = ChapterObjectives.CurrentBeat(chapter);
        beatLabel.Text = string.IsNullOrEmpty(beat) ? "把这一页走完" : beat;
        beatLabel.Visible = !string.IsNullOrEmpty(beatLabel.Text);

        foreach (var c in goalBox.GetChildren())
            (c as Node)?.QueueFree();

        int openRequired = 0;
        int totalRequired = 0;
        if (def.Goals != null)
        {
            foreach (var g in def.Goals)
            {
                bool done = ChapterObjectives.IsDone(g, gm);
                if (!g.Optional)
                {
                    totalRequired++;
                    if (!done)
                        openRequired++;
                }
                var row = new Label
                {
                    Text = (done ? "✓ " : "· ") + g.Text + (g.Optional && !done ? "（可做）" : ""),
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    MouseFilter = MouseFilterEnum.Ignore,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    CustomMinimumSize = new Vector2(HudWidth - 28f, 0),
                };
                row.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(15));
                row.AddThemeColorOverride("font_color",
                    done ? PaperUi.Muted : PaperUi.InkSoft);
                goalBox.AddChild(row);
            }
        }

        // 必做全勾完：收成一行，少占画面
        if (totalRequired > 0 && openRequired == 0 && def.Goals != null && def.Goals.Count > 0)
        {
            beatLabel.Text = "这一章的事，差不多齐了";
            foreach (var c in goalBox.GetChildren())
                (c as Node)?.QueueFree();
            var done = new Label
            {
                Text = "必做已勾完 · 角落还能慢慢点",
                MouseFilter = MouseFilterEnum.Ignore,
            };
            done.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(15));
            done.AddThemeColorOverride("font_color", PaperUi.Muted);
            goalBox.AddChild(done);
        }

        ApplyCollapsed();
        CallDeferred(nameof(FitHeight));
    }

    private static StyleBoxFlat PanelStyle()
    {
        return new StyleBoxFlat
        {
            BgColor = new Color(0.97f, 0.94f, 0.88f, 0.82f),
            BorderColor = new Color(0.78f, 0.70f, 0.55f, 0.55f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 8,
            ContentMarginBottom = 10,
            ShadowColor = new Color(0.12f, 0.07f, 0.03f, 0.22f),
            ShadowSize = 8,
            ShadowOffset = new Vector2(0, 3),
        };
    }

    private static StyleBoxFlat FoldStyle(Color bg)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg,
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 2,
            ContentMarginBottom = 2,
        };
        sb.SetCornerRadiusAll(6);
        return sb;
    }
}

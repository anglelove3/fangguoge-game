using Godot;
using System.Collections.Generic;

/// <summary>
/// 对白回想（Backlog）：H 键打开，看这一路说过的话。
///
/// 数据由 DialogueManager 喂进来（章节 + 说话人 + 正文，选择也会记一行），
/// 这里只负责摆：暗幕 + 纸卡 + 章节筛选 + 可滚列表。点任意处关闭（滚轮留给列表滚动）。
/// </summary>
public partial class BacklogPanel : Control
{
    private VBoxContainer list;
    private ScrollContainer scroll;
    private HBoxContainer chipRow;

    private IReadOnlyList<(string Chapter, string Speaker, string Text)> all
        = new List<(string, string, string)>();
    private string filter = ""; // "" = 全部

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;

        var dim = new ColorRect
        {
            Color = new Color(0.04f, 0.04f, 0.06f, 0.72f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.11f, 0.14f, 0.97f),
            BorderColor = new Color(0.90f, 0.80f, 0.55f, 0.5f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            ContentMarginLeft = 28, ContentMarginRight = 28,
            ContentMarginTop = 22, ContentMarginBottom = 22,
        };
        style.SetCornerRadiusAll(14);
        panel.AddThemeStyleboxOverride("panel", style);
        panel.AnchorLeft = 0.5f; panel.AnchorRight = 0.5f;
        panel.AnchorTop = 0.5f; panel.AnchorBottom = 0.5f;
        panel.OffsetLeft = -520; panel.OffsetRight = 520;
        panel.OffsetTop = -330; panel.OffsetBottom = 330;
        AddChild(panel);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 10);
        panel.AddChild(col);

        var title = new Label
        {
            Text = "回想 · 说过的话",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        title.AddThemeFontSizeOverride("font_size", 26);
        title.AddThemeColorOverride("font_color", new Color(0.95f, 0.88f, 0.68f));
        col.AddChild(title);

        var hint = new Label
        {
            Text = "H 或点击任意处合上",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        hint.AddThemeFontSizeOverride("font_size", 17);
        hint.AddThemeColorOverride("font_color", new Color(0.6f, 0.62f, 0.68f, 0.8f));
        col.AddChild(hint);

        // 章节筛选条（横向可滚：章数多了也不挤）
        var chipScroll = new ScrollContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, 44),
        };
        col.AddChild(chipScroll);
        chipRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        chipRow.AddThemeConstantOverride("separation", 8);
        chipScroll.AddChild(chipRow);

        scroll = new ScrollContainer { MouseFilter = MouseFilterEnum.Stop };
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        col.AddChild(scroll);

        list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(list);
    }

    private static string ChapterLabel(string id)
    {
        if (string.IsNullOrEmpty(id))
            return "（过场）";
        if (id == "prologue")
            return ChapterJump.DisplayName(0);
        if (id.StartsWith("ch") && int.TryParse(id.Substring(2), out int n))
            return ChapterJump.DisplayName(n);
        return id;
    }

    /// <summary>用最新历史重建并打开（滚到底，从最近一句看起）</summary>
    public void Open(IReadOnlyList<(string Chapter, string Speaker, string Text)> history)
    {
        all = history;
        // 上次选的章不在了（比如换了周目）就回全部
        if (!string.IsNullOrEmpty(filter))
        {
            bool found = false;
            foreach (var row in all)
                if (row.Chapter == filter) { found = true; break; }
            if (!found)
                filter = "";
        }
        RebuildChips();
        RebuildList();

        Visible = true;
        Callable.From(() =>
        {
            if (IsInstanceValid(scroll))
                scroll.ScrollVertical = (int)scroll.GetVScrollBar().MaxValue;
        }).CallDeferred();
    }

    private void RebuildChips()
    {
        foreach (var child in chipRow.GetChildren())
            child.QueueFree();

        // 章节按首次出现的顺序列出来
        var chapters = new List<string>();
        foreach (var row in all)
        {
            string ch = row.Chapter ?? "";
            if (!chapters.Contains(ch))
                chapters.Add(ch);
        }

        AddChip("全部", "");
        foreach (var ch in chapters)
            AddChip(ChapterLabel(ch), ch);
    }

    private void AddChip(string text, string chapterId)
    {
        bool active = filter == chapterId;
        var btn = new Button
        {
            Text = text,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        btn.AddThemeFontSizeOverride("font_size", 18);
        btn.AddThemeColorOverride("font_color", active
            ? new Color(0.16f, 0.12f, 0.08f)
            : new Color(0.75f, 0.70f, 0.60f, 0.85f));
        var sb = new StyleBoxFlat { BgColor = active ? new Color(0.90f, 0.80f, 0.55f) : new Color(1, 1, 1, 0.06f) };
        sb.SetCornerRadiusAll(10);
        btn.AddThemeStyleboxOverride("normal", sb);
        btn.AddThemeStyleboxOverride("hover", sb);
        btn.AddThemeStyleboxOverride("pressed", sb);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        string captured = chapterId;
        btn.Pressed += () =>
        {
            filter = captured;
            RebuildChips();
            RebuildList();
            if (IsInstanceValid(scroll))
                scroll.ScrollVertical = (int)scroll.GetVScrollBar().MaxValue;
        };
        chipRow.AddChild(btn);
    }

    private void RebuildList()
    {
        foreach (var child in list.GetChildren())
            child.QueueFree();

        int shown = 0;
        foreach (var (chapter, speaker, text) in all)
        {
            if (!string.IsNullOrEmpty(filter) && chapter != filter)
                continue;
            shown++;
            var row = new Label
            {
                Text = string.IsNullOrEmpty(speaker) ? text : $"{speaker}：{text}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            row.AddThemeFontSizeOverride("font_size", 21);
            row.AddThemeColorOverride("font_color", string.IsNullOrEmpty(speaker)
                ? new Color(0.68f, 0.70f, 0.76f, 0.9f)
                : new Color(0.92f, 0.90f, 0.84f));
            list.AddChild(row);
        }

        if (shown == 0)
        {
            var empty = new Label
            {
                Text = "还没说过什么。",
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            empty.AddThemeFontSizeOverride("font_size", 20);
            empty.AddThemeColorOverride("font_color", new Color(0.6f, 0.62f, 0.68f));
            list.AddChild(empty);
        }
    }

    public void ClosePanel() => Visible = false;
}

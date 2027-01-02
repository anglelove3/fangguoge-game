using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 深夜备忘录：暖纸、横线、划掉的句子、留下的句子，以及玩家补上的脚注。
/// 备忘录 App 打开这一页；原来的草稿与手账仍从页脚进去。
/// </summary>
public partial class MidnightMemoAppPage : PhoneAppPage
{
    private static readonly Color Paper = new(0.945f, 0.910f, 0.812f);
    private static readonly Color PaperDeep = new(0.925f, 0.878f, 0.760f);
    private static readonly Color Ink = new(0.20f, 0.14f, 0.09f);
    private static readonly Color InkSoft = new(0.40f, 0.32f, 0.22f);
    private static readonly Color Faded = new(0.58f, 0.50f, 0.40f);
    private static readonly Color Rule = new(0.72f, 0.62f, 0.46f, 0.38f);
    private static readonly Color Accent = new(0.62f, 0.36f, 0.22f);
    private static readonly Color Unread = new(0.72f, 0.38f, 0.24f);

    /// <summary>点「草稿与手账」时抛给 ChatOverlay，打开原来的备忘录草稿页。</summary>
    public event Action DraftsRequested;

    private Label titleLabel;
    private Control listView;
    private VBoxContainer listColumn;
    private Control detailView;
    private VBoxContainer detailColumn;
    private Control recapView;
    private VBoxContainer recapColumn;
    private MidnightMemoData.MemoEntry openMemo;
    private bool pickerOpen;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var paper = new ColorRect { Color = Paper, MouseFilter = MouseFilterEnum.Ignore };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(paper);

        var (header, box, _) = MakeHeader(PaperDeep);
        titleLabel = AddBackAndTitle(box, "备忘录", Ink);

        BuildListView();
        BuildDetailView();
        BuildRecapView();
        MoveChild(header, GetChildCount() - 1);
        ShowList();
    }

    public override void OnShown()
    {
        if (recapView != null && recapView.Visible)
            ShowRecap();
        else if (detailView != null && detailView.Visible && openMemo != null)
            OpenDetail(openMemo);
        else
            ShowList();
    }

    public override bool GoBack()
    {
        if (pickerOpen)
        {
            pickerOpen = false;
            if (openMemo != null)
                OpenDetail(openMemo);
            return true;
        }
        if (recapView != null && recapView.Visible)
        {
            ShowList();
            return true;
        }
        if (detailView != null && detailView.Visible)
        {
            ShowList();
            return true;
        }
        return false;
    }

    protected override void OnHeaderBack()
    {
        if (GoBack())
            return;
        RequestBack();
    }

    /// <summary>验收用：直接打开某一条。</summary>
    public void QaOpenMemo(string id)
    {
        var memo = MidnightMemoData.Find(id);
        if (memo != null && MidnightMemoData.IsUnlocked(memo))
            OpenDetail(memo);
        else
            ShowList();
    }

    public void QaOpenPicker()
    {
        if (openMemo == null)
            return;
        pickerOpen = true;
        RebuildDetail();
    }

    public void QaShowList() => ShowList();

    public void QaShowRecap() => ShowRecap();

    // ==================== 列表 ====================

    private void BuildListView()
    {
        listView = new Control { MouseFilter = MouseFilterEnum.Ignore };
        listView.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(listView);

        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pad.OffsetTop = 108;
        pad.OffsetBottom = -16;
        pad.AddThemeConstantOverride("margin_left", 28);
        pad.AddThemeConstantOverride("margin_right", 28);
        listView.AddChild(pad);

        var scroll = new ScrollContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        pad.AddChild(scroll);

        listColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        listColumn.AddThemeConstantOverride("separation", 12);
        listColumn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(listColumn);
    }

    private void ShowList()
    {
        pickerOpen = false;
        openMemo = null;
        if (titleLabel != null)
            titleLabel.Text = "备忘录";
        listView.Visible = true;
        detailView.Visible = false;
        recapView.Visible = false;
        RebuildList();
    }

    private void RebuildList()
    {
        if (listColumn == null)
            return;
        foreach (var child in listColumn.GetChildren())
            child.QueueFree();

        var intro = MakeLabel("夜里写下的，不一定发出去。", 20, InkSoft);
        listColumn.AddChild(intro);

        var recapBtn = MakePaperButton("汇总：没发出去的青春");
        recapBtn.Pressed += ShowRecap;
        listColumn.AddChild(recapBtn);

        var unlocked = MidnightMemoData.UnlockedMemos();
        if (unlocked.Count == 0)
        {
            listColumn.AddChild(MakeLabel("还没有写下的深夜。走到下一章，这里会多一页。", 22, Faded));
        }
        else
        {
            foreach (var memo in unlocked)
                listColumn.AddChild(MakeMemoCard(memo));
        }

        var drafts = MakePaperButton("草稿与手账");
        drafts.Pressed += () => DraftsRequested?.Invoke();
        listColumn.AddChild(drafts);

        var foot = MakeLabel("划掉的句子还在。只是不再打算发出去。", 18, Faded);
        foot.HorizontalAlignment = HorizontalAlignment.Center;
        listColumn.AddChild(foot);
    }

    private Button MakeMemoCard(MidnightMemoData.MemoEntry memo)
    {
        bool unread = !MidnightMemoData.IsRead(memo.Id);
        var btn = new Button
        {
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(0, 168),
        };
        btn.ClipContents = false;
        StylePaperButton(btn, unread ? new Color(0.975f, 0.948f, 0.878f) : new Color(0.962f, 0.932f, 0.858f));

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        col.OffsetLeft = 22;
        col.OffsetRight = -22;
        col.OffsetTop = 12;
        col.OffsetBottom = -10;
        col.AddThemeConstantOverride("separation", 3);
        btn.AddChild(col);

        var titleRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        titleRow.AddThemeConstantOverride("separation", 10);
        col.AddChild(titleRow);

        if (unread)
        {
            var dot = new PanelContainer
            {
                MouseFilter = MouseFilterEnum.Ignore,
                CustomMinimumSize = new Vector2(12, 12),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            var dotStyle = new StyleBoxFlat { BgColor = Unread };
            dotStyle.SetCornerRadiusAll(6);
            dot.AddThemeStyleboxOverride("panel", dotStyle);
            titleRow.AddChild(dot);
        }

        var title = MakeLabel(memo.Title, 28, unread ? Ink : InkSoft);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        titleRow.AddChild(title);

        col.AddChild(MakeLabel(memo.DateLabel, 18, Faded));
        col.AddChild(MakeLabel(memo.EditCount, 17, Faded));

        string preview = memo.FinalLines.Count > 0 ? memo.FinalLines[0] : "";
        var body = MakeLabel(preview, 20, InkSoft);
        body.CustomMinimumSize = new Vector2(0, 28);
        body.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        col.AddChild(body);

        btn.Pressed += () => OpenDetail(memo);
        return btn;
    }

    // ==================== 详情 ====================

    private void BuildDetailView()
    {
        detailView = new Control { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        detailView.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        detailView.OffsetTop = 100;
        AddChild(detailView);

        var ruled = new RuledPaper { MouseFilter = MouseFilterEnum.Ignore };
        ruled.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        detailView.AddChild(ruled);

        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pad.OffsetTop = 8;
        pad.OffsetBottom = -18;
        pad.AddThemeConstantOverride("margin_left", 36);
        pad.AddThemeConstantOverride("margin_right", 36);
        detailView.AddChild(pad);

        var scroll = new ScrollContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        pad.AddChild(scroll);

        detailColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        detailColumn.AddThemeConstantOverride("separation", 12);
        detailColumn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(detailColumn);
    }

    private void OpenDetail(MidnightMemoData.MemoEntry memo)
    {
        if (memo == null)
            return;
        openMemo = memo;
        pickerOpen = false;
        MidnightMemoData.MarkRead(memo.Id);
        if (titleLabel != null)
            titleLabel.Text = memo.Title;
        listView.Visible = false;
        recapView.Visible = false;
        detailView.Visible = true;
        RebuildDetail();
    }

    private void RebuildDetail()
    {
        if (detailColumn == null || openMemo == null)
            return;
        foreach (var child in detailColumn.GetChildren())
            child.QueueFree();

        var memo = openMemo;
        detailColumn.AddChild(MakeLabel(memo.DateLabel, 18, Faded));
        detailColumn.AddChild(MakeLabel(memo.EditCount, 17, Faded));
        detailColumn.AddChild(MakeLabel(memo.Title, 34, Ink));
        detailColumn.AddChild(MakeRule());

        bool hideCrossed = MidnightMemoData.CrossedHidden(memo.Id);
        if (memo.CrossedOutLines.Count > 0)
        {
            detailColumn.AddChild(MakeLabel(hideCrossed ? "划掉的句子，先收起来了。" : "先前写下、又划掉的：", 18, Faded));
            if (!hideCrossed)
            {
                foreach (var line in memo.CrossedOutLines)
                    detailColumn.AddChild(MakeCrossed(line));
            }
        }

        detailColumn.AddChild(MakeLabel("最后留下的：", 18, Faded));
        foreach (var line in memo.FinalLines)
            detailColumn.AddChild(MakeLabel(line, 24, Ink));

        string footnote = MidnightMemoData.FootnoteText(memo);
        if (!string.IsNullOrEmpty(footnote))
        {
            detailColumn.AddChild(MakeRule());
            detailColumn.AddChild(MakeLabel("后来补上的一句：", 18, Accent));
            detailColumn.AddChild(MakeLabel(footnote, 22, InkSoft));
        }

        if (memo.PlayerAppendChoices != null && memo.PlayerAppendChoices.Count > 0)
        {
            detailColumn.AddChild(MakeRule());
            if (pickerOpen)
            {
                detailColumn.AddChild(MakeLabel("补写一句。也可以先空着。", 20, InkSoft));
                for (int i = 0; i < memo.PlayerAppendChoices.Count; i++)
                {
                    int pick = i;
                    var choice = MakePaperButton(memo.PlayerAppendChoices[i]);
                    choice.Pressed += () =>
                    {
                        MidnightMemoData.SetFootnote(memo.Id, pick);
                        pickerOpen = false;
                        RebuildDetail();
                    };
                    detailColumn.AddChild(choice);
                }
                var blank = MakePaperButton("先空着");
                blank.Pressed += () =>
                {
                    MidnightMemoData.SetFootnote(memo.Id, -1);
                    pickerOpen = false;
                    RebuildDetail();
                };
                detailColumn.AddChild(blank);
            }
            else
            {
                var append = MakePaperButton(string.IsNullOrEmpty(footnote) ? "补写一句" : "改一句脚注");
                append.Pressed += () =>
                {
                    pickerOpen = true;
                    RebuildDetail();
                };
                detailColumn.AddChild(append);

                var rethink = MakePaperButton(hideCrossed ? "把划掉的句子翻回来" : "划掉重想");
                rethink.Pressed += () =>
                {
                    MidnightMemoData.ToggleCrossedHidden(memo.Id);
                    if (!hideCrossed)
                        MidnightMemoData.SetFootnote(memo.Id, -1);
                    RebuildDetail();
                };
                detailColumn.AddChild(rethink);
            }
        }
        else
        {
            var rethink = MakePaperButton(hideCrossed ? "把划掉的句子翻回来" : "划掉重想");
            rethink.Pressed += () =>
            {
                MidnightMemoData.ToggleCrossedHidden(memo.Id);
                RebuildDetail();
            };
            detailColumn.AddChild(rethink);
        }
    }

    // ==================== 汇总 ====================

    private void BuildRecapView()
    {
        recapView = new Control { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        recapView.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        recapView.OffsetTop = 100;
        AddChild(recapView);

        var ruled = new RuledPaper { MouseFilter = MouseFilterEnum.Ignore };
        ruled.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        recapView.AddChild(ruled);

        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pad.OffsetTop = 8;
        pad.OffsetBottom = -18;
        pad.AddThemeConstantOverride("margin_left", 36);
        pad.AddThemeConstantOverride("margin_right", 36);
        recapView.AddChild(pad);

        var scroll = new ScrollContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        pad.AddChild(scroll);

        recapColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        recapColumn.AddThemeConstantOverride("separation", 14);
        recapColumn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(recapColumn);
    }

    private void ShowRecap()
    {
        pickerOpen = false;
        openMemo = null;
        if (titleLabel != null)
            titleLabel.Text = "没发出去的青春";
        listView.Visible = false;
        detailView.Visible = false;
        recapView.Visible = true;
        FillRecap(recapColumn);
    }

    /// <summary>回忆画廊 / 结局回顾也能打开同一份汇总。</summary>
    public static void ShowArchive(Control host)
    {
        if (host == null || host.GetNodeOrNull<Control>("MidnightMemoArchive") != null)
            return;

        var layer = new Control { Name = "MidnightMemoArchive", MouseFilter = MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        host.AddChild(layer);

        var dim = new ColorRect { Color = new Color(0.08f, 0.06f, 0.04f, 0.72f), MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
                layer.QueueFree();
        };
        layer.AddChild(dim);

        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", PaperUi.Panel(PaperUi.Paper, 16, 1, 12));
        panel.AnchorLeft = 0.5f;
        panel.AnchorRight = 0.5f;
        panel.AnchorTop = 0.5f;
        panel.AnchorBottom = 0.5f;
        panel.OffsetLeft = -420;
        panel.OffsetRight = 420;
        panel.OffsetTop = -460;
        panel.OffsetBottom = 460;
        panel.GrowHorizontal = GrowDirection.Both;
        panel.GrowVertical = GrowDirection.Both;
        layer.AddChild(panel);

        var root = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        root.AddThemeConstantOverride("separation", 12);
        panel.AddChild(root);

        var top = new HBoxContainer();
        root.AddChild(top);
        var title = new Label { Text = "汇总：没发出去的青春", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        title.AddThemeFontSizeOverride("font_size", 28);
        title.AddThemeColorOverride("font_color", PaperUi.Ink);
        top.AddChild(title);
        var close = new Button { Text = "✕", FocusMode = FocusModeEnum.All };
        close.AddThemeFontSizeOverride("font_size", 26);
        close.AddThemeColorOverride("font_color", PaperUi.Ink);
        close.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        close.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        close.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        close.Pressed += layer.QueueFree;
        top.AddChild(close);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, 760),
        };
        root.AddChild(scroll);
        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 14);
        scroll.AddChild(col);
        FillRecap(col);
    }

    private static void FillRecap(VBoxContainer col)
    {
        if (col == null)
            return;
        foreach (var child in col.GetChildren())
            child.QueueFree();

        var unlocked = MidnightMemoData.UnlockedMemos();
        unlocked.Reverse();
        if (unlocked.Count == 0)
        {
            col.AddChild(MakeLabel("还没有能串起来的深夜。", 22, Faded));
            return;
        }

        col.AddChild(MakeLabel("这些句子没有发出去。它们按走过的顺序，又被读了一遍。", 20, InkSoft));
        foreach (var memo in unlocked)
        {
            col.AddChild(MakeRule());
            col.AddChild(MakeLabel(memo.DateLabel, 17, Faded));
            col.AddChild(MakeLabel(memo.Title, 26, Ink));
            if (!MidnightMemoData.CrossedHidden(memo.Id))
            {
                foreach (var line in memo.CrossedOutLines)
                    col.AddChild(MakeCrossed(line));
            }
            foreach (var line in memo.FinalLines)
                col.AddChild(MakeLabel(line, 22, Ink));
            string footnote = MidnightMemoData.FootnoteText(memo);
            if (!string.IsNullOrEmpty(footnote))
                col.AddChild(MakeLabel("脚注 · " + footnote, 20, Accent));
        }
    }

    // ==================== 零件 ====================

    private static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label
        {
            Text = text ?? "",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeConstantOverride("line_spacing", 6);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private static Control MakeCrossed(string text)
    {
        var rich = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
            Text = $"[s][color=#8a7760]{EscapeBb(text)}[/color][/s]",
        };
        rich.AddThemeFontSizeOverride("normal_font_size", 22);
        rich.AddThemeConstantOverride("line_separation", 4);
        rich.CustomMinimumSize = new Vector2(0, 32);
        return rich;
    }

    private static string EscapeBb(string text) =>
        (text ?? "").Replace("[", "[lb]").Replace("]", "[rb]");

    private static ColorRect MakeRule()
    {
        var rule = new ColorRect
        {
            Color = Rule,
            MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(0, 1),
        };
        return rule;
    }

    private static Button MakePaperButton(string text)
    {
        var btn = new Button
        {
            Text = text,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(0, 56),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        StylePaperButton(btn, new Color(0.968f, 0.938f, 0.868f));
        btn.AddThemeFontSizeOverride("font_size", 22);
        btn.AddThemeColorOverride("font_color", Ink);
        btn.AddThemeColorOverride("font_hover_color", Ink);
        btn.AddThemeColorOverride("font_pressed_color", Ink);
        return btn;
    }

    private static void StylePaperButton(Button btn, Color bg)
    {
        var normal = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = new Color(0.62f, 0.50f, 0.34f, 0.35f),
            ContentMarginLeft = 18,
            ContentMarginRight = 18,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
        };
        normal.SetBorderWidthAll(1);
        normal.SetCornerRadiusAll(12);
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = bg.Lightened(0.04f);
        var pressed = (StyleBoxFlat)normal.Duplicate();
        pressed.BgColor = bg.Darkened(0.06f);
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
    }
}

/// <summary>横线信纸。详情和汇总页铺在字底下。</summary>
public partial class RuledPaper : Control
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.968f, 0.942f, 0.868f));
        float y = 28f;
        var line = new Color(0.70f, 0.60f, 0.44f, 0.28f);
        while (y < Size.Y - 12f)
        {
            DrawLine(new Vector2(28f, y), new Vector2(Size.X - 28f, y), line, 1f);
            y += 36f;
        }
        DrawLine(new Vector2(52f, 8f), new Vector2(52f, Size.Y - 16f), new Color(0.72f, 0.42f, 0.32f, 0.28f), 1.4f);
    }
}

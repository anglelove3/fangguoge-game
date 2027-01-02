using Godot;
using System.Collections.Generic;

/// <summary>
/// 备忘录（第十六章新增的 App，data/notes/notes.json 驱动）
///
/// 【这一章的道具，也是结局章的伏笔】
/// 台风天他在实验室写下「今天天气晴」。三种态由 ch16_final 的选项序号决定：
///   0 发给她   → 暖色脚注「已发送 · 她回：你们那里明明是台风。」
///   1 改成别的 → 灰色「已改成别的发出。这条留在草稿箱。」
///   2 删掉     → 灰色「草稿 · 未发送」
/// 第十七章走完之后，才在脚注下补一行后来的事（states[].extra）。
/// 没走到那一章之前不显示，避免在台风夜里提前看见「后来见了面」。
///
/// 【为什么状态不写进 json】
/// json 是静态文案；玩家选了什么在存档里（choiceHistory）。用存档状态决定显示哪一态，
/// 换档、跳章、重玩都自然跟着变。
/// </summary>
public partial class NotesAppPage : PhoneAppPage
{
    // ==================== 数据 ====================

    public class NoteState
    {
        public string Footer { get; set; } = "";
        public string Tint { get; set; } = "";
        public string Extra { get; set; } = "";   // 结局章回收用（可选）
    }

    public class NoteEntry
    {
        public string Id { get; set; } = "";
        public int Chapter { get; set; }
        /// <summary>非空时，只有存档里有这把钥匙才出现。用来藏「没说出口」的草稿。</summary>
        public string RequiresChoice { get; set; } = "";
        /// <summary>非空时直接用 states 里的这一态，不看 ch16_final。</summary>
        public string FixedState { get; set; } = "";
        public string Date { get; set; } = "";
        public string Title { get; set; } = "";
        public List<string> Body { get; set; } = new();
        public Dictionary<string, NoteState> States { get; set; } = new();
    }

    public class NotesFile
    {
        public List<NoteEntry> Notes { get; set; } = new();
    }

    /// <summary>第十七章的小屋已经记进关系账，或这局已经通关。此前不把「后来」写进备忘录。</summary>
    private static bool EndingRemembered =>
        GameManager.Instance != null
        && (GameManager.Instance.Cleared
            || GameManager.Instance.HasRelationshipEvent("jie", "ch17_home"));

    private static NotesFile data;
    private static NotesFile Data =>
        data ??= DataStore.LoadJson<NotesFile>("res://data/notes/notes.json") ?? new NotesFile();

    // ==================== 配色 ====================

    private static readonly Color PaperBg = new(0.925f, 0.886f, 0.784f);   // 备忘录纸色
    private static readonly Color InkDark = new(0.16f, 0.13f, 0.08f);
    private static readonly Color InkGrey = new(0.42f, 0.40f, 0.36f);
    private static readonly Color DraftGrey = new(0.62f, 0.60f, 0.56f);

    // ==================== 节点 ====================

    private Control listView;
    private Control detailView;
    private Label detailDate;
    private Label detailTitle;
    private VBoxContainer detailBody;
    private Label detailFooter;
    private Button tabNotes;
    private Button tabDrafts;
    private bool showingDrafts;
    private LineEdit draftInput;
    private NarrativeLedger.DraftSave openDraft;

    private readonly List<NoteEntry> notes = new();
    private NoteEntry openNote;

    // ==================== 生命周期 ====================

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var (_, box, _) = MakeHeader(PaperBg);
        AddBackAndTitle(box, PhoneData.App("notes")?.Name ?? "备忘录", InkDark);

        BuildTabs();
        BuildListView();
        BuildDetailView();
    }

    /// <summary>每次打开都重读一遍（章节推进后可能有新内容、也可能换了态）</summary>
    public override void OnShown()
    {
        notes.Clear();
        notes.AddRange(Data.Notes);
        NarrativeLedger.HarvestCuratedDrafts();
        RebuildList();
        if (detailView != null)
            detailView.Visible = false;
    }

    public override bool GoBack()
    {
        if (detailView != null && detailView.Visible)
        {
            detailView.Visible = false;
            return true;
        }
        return false;
    }

    // ==================== 列表 ====================

    private void BuildListView()
    {
        listView = new Control { MouseFilter = MouseFilterEnum.Ignore };
        listView.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(listView);

        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pad.OffsetTop = 168;
        pad.OffsetBottom = -18;
        pad.AddThemeConstantOverride("margin_left", 36);
        pad.AddThemeConstantOverride("margin_right", 36);
        listView.AddChild(pad);

        var scroll = new ScrollContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        pad.AddChild(scroll);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 14);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(col);
        listColumn = col;
    }

    private VBoxContainer listColumn;

    private void RebuildList()
    {
        if (listColumn == null)
            return;
        foreach (var child in listColumn.GetChildren())
            child.QueueFree();

        if (showingDrafts)
        {
            RebuildDraftList();
            return;
        }

        if (notes.Count == 0)
        {
            var empty = new Label
            {
                Text = DataStore.Text("notes.empty"),
                MouseFilter = MouseFilterEnum.Ignore,
            };
            empty.AddThemeFontSizeOverride("font_size", 24);
            empty.AddThemeColorOverride("font_color", InkGrey);
            listColumn.AddChild(empty);
            return;
        }

        int story = GameManager.Instance?.StoryChapter ?? 0;
        int shown = 0;
        foreach (var note in notes)
        {
            if (!string.IsNullOrEmpty(note.RequiresChoice))
            {
                if (GameManager.Instance?.HasChoice(note.RequiresChoice) != true)
                    continue;
            }
            else if (note.Chapter > story)
            {
                continue;
            }
            listColumn.AddChild(MakeNoteCard(note));
            shown++;
        }
        if (shown == 0)
        {
            var empty = new Label
            {
                Text = DataStore.Text("notes.empty"),
                MouseFilter = MouseFilterEnum.Ignore,
            };
            empty.AddThemeFontSizeOverride("font_size", 24);
            empty.AddThemeColorOverride("font_color", InkGrey);
            listColumn.AddChild(empty);
        }
    }

    /// <summary>一条备忘录卡片：标题 + 日期 + 首行预览 + 状态角标</summary>
    private Button MakeNoteCard(NoteEntry note)
    {
        var state = StateOf(note);
        bool draft = state != null && state.Tint != "warm";

        var btn = new Button
        {
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(0, 152),
        };
        var normal = new StyleBoxFlat
        {
            BgColor = new Color(0.975f, 0.952f, 0.886f),
            CornerRadiusTopLeft = 14,
            CornerRadiusTopRight = 14,
            CornerRadiusBottomLeft = 14,
            CornerRadiusBottomRight = 14,
            ContentMarginLeft = 26,
            ContentMarginRight = 26,
            ContentMarginTop = 18,
            ContentMarginBottom = 16,
        };
        btn.AddThemeStyleboxOverride("normal", normal);
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(0.995f, 0.975f, 0.918f);
        btn.AddThemeStyleboxOverride("hover", hover);
        var pressed = (StyleBoxFlat)normal.Duplicate();
        pressed.BgColor = new Color(0.935f, 0.905f, 0.83f);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        col.OffsetLeft = 26;
        col.OffsetRight = -26;
        col.OffsetTop = 16;
        col.AddThemeConstantOverride("separation", 6);
        btn.AddChild(col);

        var title = new Label
        {
            Text = note.Title,
            MouseFilter = MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        title.AddThemeFontSizeOverride("font_size", 30);
        title.AddThemeColorOverride("font_color", draft ? InkGrey : InkDark);
        col.AddChild(title);

        var date = new Label
        {
            Text = note.Date,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        date.AddThemeFontSizeOverride("font_size", 19);
        date.AddThemeColorOverride("font_color", InkGrey);
        col.AddChild(date);

        string preview = note.Body.Count > 0 ? note.Body[0] : "";
        var body = new Label
        {
            Text = draft ? Truncate(preview, 22) : preview,
            MouseFilter = MouseFilterEnum.Ignore,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        body.AddThemeFontSizeOverride("font_size", 20);
        body.AddThemeColorOverride("font_color", InkGrey);
        col.AddChild(body);

        if (state != null && !string.IsNullOrEmpty(state.Footer) && state.Tint != "warm")
        {
            var badge = new Label
            {
                Text = DataStore.Text("notes.draft_badge"),
                MouseFilter = MouseFilterEnum.Ignore,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            badge.AddThemeFontSizeOverride("font_size", 17);
            badge.AddThemeColorOverride("font_color", DraftGrey);
            badge.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
            badge.OffsetLeft = -80;
            badge.OffsetTop = 18;
            badge.OffsetRight = -16;
            btn.AddChild(badge);
        }

        btn.Pressed += () => OpenDetail(note);
        return btn;
    }

    private static string Truncate(string s, int max) =>
        string.IsNullOrEmpty(s) || s.Length <= max ? s : s.Substring(0, max) + "…";

    // ==================== 详情 ====================

    private void BuildDetailView()
    {
        detailView = new Control { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        detailView.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(detailView);

        var paper = new ColorRect
        {
            Color = new Color(0.968f, 0.945f, 0.876f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        detailView.AddChild(paper);

        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pad.OffsetTop = 116;
        pad.OffsetBottom = -60;
        pad.AddThemeConstantOverride("margin_left", 46);
        pad.AddThemeConstantOverride("margin_right", 46);
        detailView.AddChild(pad);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 18);
        pad.AddChild(col);

        detailDate = new Label { MouseFilter = MouseFilterEnum.Ignore };
        detailDate.AddThemeFontSizeOverride("font_size", 19);
        detailDate.AddThemeColorOverride("font_color", InkGrey);
        col.AddChild(detailDate);

        detailTitle = new Label { MouseFilter = MouseFilterEnum.Ignore };
        detailTitle.AddThemeFontSizeOverride("font_size", 42);
        detailTitle.AddThemeColorOverride("font_color", InkDark);
        col.AddChild(detailTitle);

        var rule = new ColorRect
        {
            Color = new Color(0.72f, 0.68f, 0.58f, 0.45f),
            MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(0, 1),
        };
        col.AddChild(rule);

        detailBody = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        detailBody.AddThemeConstantOverride("separation", 12);
        col.AddChild(detailBody);

        detailFooter = new Label
        {
            MouseFilter = MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        detailFooter.AddThemeFontSizeOverride("font_size", 18);
        detailFooter.AddThemeColorOverride("font_color", InkGrey);
        col.AddChild(detailFooter);

        var hint = new Label
        {
            Text = DataStore.Text("notes.tap_back"),
            MouseFilter = MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        hint.AddThemeFontSizeOverride("font_size", 17);
        hint.AddThemeColorOverride("font_color", new Color(0.55f, 0.52f, 0.46f, 0.7f));
        hint.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        hint.OffsetTop = -42;
        hint.OffsetBottom = -12;
        detailView.AddChild(hint);

        // 点任意处返回列表
        detailView.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
                detailView.Visible = false;
        };
    }

    private void OpenDetail(NoteEntry note)
    {
        openNote = note;
        var state = StateOf(note);

        openDraft = null;
        detailDate.Text = note.Date;
        detailTitle.Text = note.Title;

        foreach (var child in detailBody.GetChildren())
            child.QueueFree();
        foreach (var line in note.Body)
        {
            var l = new Label
            {
                Text = line,
                MouseFilter = MouseFilterEnum.Ignore,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            l.AddThemeFontSizeOverride("font_size", 24);
            l.AddThemeColorOverride("font_color", new Color(0.22f, 0.19f, 0.14f));
            detailBody.AddChild(l);
        }

        string footer = state?.Footer ?? "";
        if (EndingRemembered && !string.IsNullOrEmpty(state?.Extra))
            footer = string.IsNullOrEmpty(footer) ? state.Extra : footer + "\n" + state.Extra;
        detailFooter.Text = footer;
        // 暖色（已发出）用一点赭红，草稿用灰
        detailFooter.AddThemeColorOverride("font_color",
            state != null && state.Tint == "warm" ? new Color(0.56f, 0.33f, 0.22f) : InkGrey);

        detailView.Visible = true;
    }

    /// <summary>
    /// 这一条现在是什么态：按 ch16_final 的选项序号（0 发出 / 1 改成别的 / 2 删掉）。
    /// 没选过（还没到那一幕）→ 返回 null，按"刚写下的原样"显示。
    /// </summary>
    private static NoteState StateOf(NoteEntry note)
    {
        if (note.States == null || note.States.Count == 0)
            return null;
        if (!string.IsNullOrEmpty(note.FixedState)
            && note.States.TryGetValue(note.FixedState, out var fixedState))
            return fixedState;
        int idx = GameManager.Instance?.GetChoice("ch16_final") ?? -1;
        // 0 发出 / 1 改成别的 / 2 删掉 / 99 限时沉默——沉默与删掉同一态（草稿未发送）
        string key = idx switch
        {
            0 => "sent",
            1 => "soft",
            2 or 99 => "deleted",
            _ => "",
        };
        if (string.IsNullOrEmpty(key))
            return null;
        return note.States.TryGetValue(key, out var st) ? st : null;
    }

    private void BuildTabs()
    {
        var tabs = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        tabs.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        tabs.OffsetTop = 108;
        tabs.OffsetBottom = 160;
        tabs.OffsetLeft = 24;
        tabs.OffsetRight = -24;
        tabs.AddThemeConstantOverride("separation", 10);
        AddChild(tabs);
        tabNotes = MakeTab("备忘", true);
        tabDrafts = MakeTab("未发送草稿箱", false);
        tabNotes.Pressed += () => ShowNotesTab(false);
        tabDrafts.Pressed += () => ShowNotesTab(true);
        tabs.AddChild(tabNotes);
        tabs.AddChild(tabDrafts);
    }

    private void ShowNotesTab(bool drafts)
    {
        showingDrafts = drafts;
        StyleTab(tabNotes, !drafts);
        StyleTab(tabDrafts, drafts);
        if (detailView != null)
            detailView.Visible = false;
        RebuildList();
    }

    private Button MakeTab(string text, bool on)
    {
        var btn = new Button
        {
            Text = text,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 44),
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        StyleTab(btn, on);
        return btn;
    }

    private static void StyleTab(Button btn, bool on)
    {
        if (btn == null)
            return;
        var sb = new StyleBoxFlat { BgColor = on ? new Color(0.72f, 0.52f, 0.22f) : new Color(0.90f, 0.84f, 0.70f) };
        sb.SetCornerRadiusAll(14);
        btn.AddThemeStyleboxOverride("normal", sb);
        btn.AddThemeStyleboxOverride("hover", sb);
        btn.AddThemeStyleboxOverride("pressed", sb);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeColorOverride("font_color", on ? Colors.White : InkDark);
        btn.AddThemeFontSizeOverride("font_size", 20);
    }

    private void RebuildDraftList()
    {
        var file = NarrativeLedger.Drafts;
        var hint = new Label
        {
            Text = file.ComposeHint,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        hint.AddThemeFontSizeOverride("font_size", 18);
        hint.AddThemeColorOverride("font_color", InkGrey);
        listColumn.AddChild(hint);

        draftInput = new LineEdit
        {
            PlaceholderText = "写一句不发出去的话",
            CustomMinimumSize = new Vector2(0, 48),
        };
        StylePaperField(draftInput);
        listColumn.AddChild(draftInput);

        var save = new Button { Text = file.SaveLabel, CustomMinimumSize = new Vector2(0, 48) };
        StylePaperButton(save, true);
        save.Pressed += () =>
        {
            string text = draftInput?.Text ?? "";
            if (string.IsNullOrWhiteSpace(text))
            {
                Toast("先写一句。");
                return;
            }
            NarrativeLedger.KeepDraft("", "自己留下的", text.Trim(), "刚才", "custom");
            draftInput.Text = "";
            RebuildList();
        };
        listColumn.AddChild(save);

        foreach (var preset in file.Presets ?? new List<string>())
        {
            string line = preset;
            var chip = new Button { Text = line, CustomMinimumSize = new Vector2(0, 44) };
            StylePaperButton(chip, false);
            chip.Pressed += () =>
            {
                NarrativeLedger.KeepDraft("", "自己留下的", line, "刚才", "preset");
                RebuildList();
            };
            listColumn.AddChild(chip);
        }

        var saved = NarrativeLedger.SavedDrafts;
        if (saved.Count == 0)
        {
            var empty = new Label { Text = file.EmptyHint, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore };
            empty.AddThemeFontSizeOverride("font_size", 20);
            empty.AddThemeColorOverride("font_color", InkGrey);
            listColumn.AddChild(empty);
            return;
        }
        foreach (var draft in saved)
            listColumn.AddChild(MakeDraftCard(draft));
    }

    private static void StylePaperField(LineEdit edit)
    {
        var sb = new StyleBoxFlat { BgColor = new Color(0.99f, 0.97f, 0.93f) };
        sb.SetCornerRadiusAll(12);
        sb.SetBorderWidthAll(1);
        sb.BorderColor = new Color(0.72f, 0.64f, 0.50f, 0.55f);
        sb.ContentMarginLeft = 14;
        sb.ContentMarginRight = 14;
        edit.AddThemeStyleboxOverride("normal", sb);
        edit.AddThemeStyleboxOverride("focus", sb);
        edit.AddThemeColorOverride("font_color", InkDark);
        edit.AddThemeColorOverride("font_placeholder_color", DraftGrey);
        edit.AddThemeFontSizeOverride("font_size", 20);
    }

    private static void StylePaperButton(Button btn, bool primary)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = primary ? new Color(0.72f, 0.52f, 0.22f) : new Color(0.96f, 0.92f, 0.84f),
        };
        sb.SetCornerRadiusAll(12);
        btn.AddThemeStyleboxOverride("normal", sb);
        btn.AddThemeStyleboxOverride("hover", sb);
        btn.AddThemeStyleboxOverride("pressed", sb);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeColorOverride("font_color", primary ? Colors.White : InkDark);
        btn.AddThemeFontSizeOverride("font_size", 20);
    }

    private Button MakeDraftCard(NarrativeLedger.DraftSave draft)
    {
        var btn = new Button
        {
            CustomMinimumSize = new Vector2(0, 120),
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        var sb = new StyleBoxFlat { BgColor = new Color(0.975f, 0.952f, 0.886f) };
        sb.SetCornerRadiusAll(14);
        btn.AddThemeStyleboxOverride("normal", sb);
        btn.AddThemeStyleboxOverride("hover", sb);
        btn.AddThemeStyleboxOverride("pressed", sb);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        col.OffsetLeft = 18;
        col.OffsetRight = -18;
        col.OffsetTop = 12;
        btn.AddChild(col);
        var title = new Label { Text = draft.Title, MouseFilter = MouseFilterEnum.Ignore };
        title.AddThemeFontSizeOverride("font_size", 24);
        title.AddThemeColorOverride("font_color", InkGrey);
        col.AddChild(title);
        var date = new Label { Text = draft.Date + " · 未发送", MouseFilter = MouseFilterEnum.Ignore };
        date.AddThemeFontSizeOverride("font_size", 16);
        date.AddThemeColorOverride("font_color", DraftGrey);
        col.AddChild(date);
        var body = new Label
        {
            Text = Truncate(draft.Text, 28),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        body.AddThemeFontSizeOverride("font_size", 18);
        body.AddThemeColorOverride("font_color", InkGrey);
        col.AddChild(body);
        var captured = draft;
        btn.Pressed += () => OpenDraft(captured);
        return btn;
    }

    private void OpenDraft(NarrativeLedger.DraftSave draft)
    {
        openDraft = draft;
        openNote = null;
        detailDate.Text = draft.Date + " · 草稿 · 未发送";
        detailTitle.Text = draft.Title;
        foreach (var child in detailBody.GetChildren())
            child.QueueFree();
        var l = new Label
        {
            Text = draft.Text,
            MouseFilter = MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        l.AddThemeFontSizeOverride("font_size", 24);
        l.AddThemeColorOverride("font_color", new Color(0.22f, 0.19f, 0.14f));
        detailBody.AddChild(l);
        var echoes = NarrativeLedger.EchoNotesFor(draft);
        detailFooter.Text = echoes.Count == 0 ? "还没有后来的回声。" : string.Join("\n", echoes);
        detailFooter.AddThemeColorOverride("font_color", InkGrey);
        detailView.Visible = true;
    }
}

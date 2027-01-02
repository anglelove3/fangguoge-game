using Godot;
using System.Collections.Generic;

/// <summary>
/// 「她记得」做成真 App：旧账本还在，旁边加一栏「她那边」。
/// 她那边花 1 点精力解锁，重读免费。不改好感/勇气。
/// </summary>
public partial class RemembersAppPage : PhoneAppPage
{
    private static readonly Color HeaderBg = new(0.55f, 0.32f, 0.38f);
    private static readonly Color Paper = new(0.96f, 0.93f, 0.88f);
    private static readonly Color Ink = new(0.18f, 0.14f, 0.12f);
    private static readonly Color Soft = new(0.42f, 0.36f, 0.32f);

    private Button tabLedger;
    private Button tabHer;
    private VBoxContainer list;
    private Label energyLabel;
    private Control detail;
    private Label detailTitle;
    private VBoxContainer detailBody;
    private string openId = "";
    private bool showingHer;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var bg = new ColorRect { Color = Paper, MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var (_, box, _) = MakeHeader(HeaderBg);
        AddBackAndTitle(box, PhoneData.App("remembers")?.Name ?? "她记得", Colors.White);

        var tabs = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        tabs.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        tabs.OffsetTop = 108;
        tabs.OffsetBottom = 164;
        tabs.OffsetLeft = 24;
        tabs.OffsetRight = -24;
        tabs.AddThemeConstantOverride("separation", 10);
        AddChild(tabs);

        tabLedger = MakeTab("她记得", true);
        tabHer = MakeTab("她那边", false);
        tabLedger.Pressed += () => ShowTab(false);
        tabHer.Pressed += () => ShowTab(true);
        tabs.AddChild(tabLedger);
        tabs.AddChild(tabHer);

        energyLabel = new Label
        {
            MouseFilter = MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        energyLabel.AddThemeFontSizeOverride("font_size", 18);
        energyLabel.AddThemeColorOverride("font_color", Soft);
        energyLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        energyLabel.OffsetTop = 168;
        energyLabel.OffsetBottom = 196;
        energyLabel.OffsetLeft = 28;
        energyLabel.OffsetRight = -28;
        AddChild(energyLabel);

        var scroll = new ScrollContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        scroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        scroll.OffsetTop = 200;
        scroll.OffsetBottom = -16;
        scroll.OffsetLeft = 20;
        scroll.OffsetRight = -20;
        AddChild(scroll);

        list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(list);

        BuildDetail();
    }

    public override void OnShown()
    {
        GameManager.Instance?.MarkPageSeen("remembers_app");
        int unlockedNow = DemoAppPage.CountUnlockedRemembers();
        GameManager.Instance?.RecordChoice("remembers_seen_count", unlockedNow);
        NarrativeLedger.HarvestCuratedDrafts();
        ShowTab(showingHer);
    }

    public override bool GoBack()
    {
        if (detail != null && detail.Visible)
        {
            CloseDetail();
            return true;
        }
        return false;
    }

    private void ShowTab(bool her)
    {
        showingHer = her;
        StyleTab(tabLedger, !her);
        StyleTab(tabHer, her);
        Rebuild();
    }

    private void Rebuild()
    {
        if (list == null)
            return;
        foreach (var c in list.GetChildren())
            c.QueueFree();

        var gm = GameManager.Instance;
        Cultivate.EnsureDay(gm);
        int energy = gm?.Energy ?? 0;
        int max = Cultivate.Data.EnergyMax;
        energyLabel.Text = showingHer
            ? $"精力 {energy}/{max} · 解锁花 1 点，重读免费"
            : $"她已经记下了 {DemoAppPage.CountUnlockedRemembers()} 件小事。";

        if (!showingHer)
        {
            FillLedger();
            return;
        }
        FillHerSide();
    }

    private void FillLedger()
    {
        var gm = GameManager.Instance;
        var file = DataStore.LoadJson<RemembersFile>("res://data/text/she_remembers.json") ?? new RemembersFile();
        foreach (var e in file.Entries ?? new List<RememberEntry>())
        {
            int picked = string.IsNullOrEmpty(e.Choice) ? -1 : (gm?.GetChoice(e.Choice) ?? -1);
            bool open = picked >= 0 && (e.Value == -1 || (e.Value == -2 && picked != 99) || picked == e.Value);
            list.AddChild(MakeCard(
                open ? e.Title : "还没记下的事",
                open ? e.Text : (string.IsNullOrEmpty(e.Where) ? "走到该走到的时候，她自然会记起来。" : $"（{e.Where}）"),
                open));
        }
    }

    private void FillHerSide()
    {
        var file = NarrativeLedger.Perspective;
        list.AddChild(MakeHint(file.UnlockHint));
        foreach (var m in file.Moments ?? new List<NarrativeLedger.PerspectiveMoment>())
        {
            bool eligible = NarrativeLedger.PerspectiveEligible(m);
            bool unlocked = NarrativeLedger.PerspectiveUnlocked(m.Id);
            string status = unlocked ? "已打开 · 可重读" : eligible ? "可回看 · 精力 1" : "还没走到";
            var card = MakeCard(m.Title, status, unlocked || eligible);
            var captured = m;
            card.Pressed += () => OpenMoment(captured);
            list.AddChild(card);
        }
        list.AddChild(MakeHint($"已回看 {NarrativeLedger.PerspectiveUnlockedCount} / {file.Moments?.Count ?? 0}"));
    }

    private void OpenMoment(NarrativeLedger.PerspectiveMoment m)
    {
        if (m == null)
            return;
        if (!NarrativeLedger.PerspectiveUnlocked(m.Id))
        {
            if (!NarrativeLedger.TryUnlockPerspective(m.Id, out string fail))
            {
                Toast(fail);
                return;
            }
            Toast("她那边打开了。");
        }
        openId = m.Id;
        detailTitle.Text = m.Title;
        foreach (var c in detailBody.GetChildren())
            c.QueueFree();
        foreach (var line in m.HerLines ?? new List<string>())
            detailBody.AddChild(MakeBody(line));
        if (!string.IsNullOrEmpty(m.AfterNote))
            detailBody.AddChild(MakeBody(m.AfterNote, Soft));
        detail.Visible = true;
        if (tabLedger != null) tabLedger.GetParent<Control>().Visible = false;
        if (energyLabel != null) energyLabel.Visible = false;
        Rebuild();
    }

    private void BuildDetail()
    {
        detail = new Control { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        detail.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        detail.OffsetTop = 100;
        AddChild(detail);
        var paper = new ColorRect { Color = new Color(0.97f, 0.94f, 0.88f), MouseFilter = MouseFilterEnum.Ignore };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        detail.AddChild(paper);

        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pad.OffsetTop = 20;
        pad.OffsetBottom = -48;
        pad.AddThemeConstantOverride("margin_left", 36);
        pad.AddThemeConstantOverride("margin_right", 36);
        detail.AddChild(pad);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 14);
        pad.AddChild(col);

        detailTitle = new Label { MouseFilter = MouseFilterEnum.Ignore };
        detailTitle.AddThemeFontSizeOverride("font_size", 34);
        detailTitle.AddThemeColorOverride("font_color", Ink);
        col.AddChild(detailTitle);

        detailBody = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        detailBody.AddThemeConstantOverride("separation", 12);
        col.AddChild(detailBody);

        var hint = new Label
        {
            Text = "点任意处返回",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        hint.AddThemeFontSizeOverride("font_size", 17);
        hint.AddThemeColorOverride("font_color", Soft);
        hint.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        hint.OffsetTop = -40;
        detail.AddChild(hint);

        detail.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
                CloseDetail();
        };
    }

    private void CloseDetail()
    {
        if (detail != null)
            detail.Visible = false;
        openId = "";
        if (tabLedger != null)
            tabLedger.GetParent<Control>().Visible = true;
        if (energyLabel != null)
            energyLabel.Visible = true;
    }

    private Button MakeTab(string text, bool on)
    {
        var btn = new Button
        {
            Text = text,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 48),
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        StyleTab(btn, on);
        return btn;
    }

    private static void StyleTab(Button btn, bool on)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = on ? new Color(0.55f, 0.32f, 0.38f) : new Color(0.93f, 0.88f, 0.82f),
        };
        sb.SetCornerRadiusAll(16);
        btn.AddThemeStyleboxOverride("normal", sb);
        btn.AddThemeStyleboxOverride("hover", sb);
        btn.AddThemeStyleboxOverride("pressed", sb);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeColorOverride("font_color", on ? Colors.White : Ink);
        btn.AddThemeFontSizeOverride("font_size", 22);
    }

    private Button MakeCard(string title, string body, bool open)
    {
        var btn = new Button
        {
            CustomMinimumSize = new Vector2(0, 108),
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        var sb = new StyleBoxFlat { BgColor = open ? new Color(0.99f, 0.97f, 0.93f) : new Color(0.93f, 0.90f, 0.85f) };
        sb.SetCornerRadiusAll(14);
        sb.ContentMarginLeft = 18;
        sb.ContentMarginRight = 18;
        sb.ContentMarginTop = 12;
        sb.ContentMarginBottom = 12;
        btn.AddThemeStyleboxOverride("normal", sb);
        btn.AddThemeStyleboxOverride("hover", sb);
        btn.AddThemeStyleboxOverride("pressed", sb);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        col.OffsetLeft = 16;
        col.OffsetRight = -16;
        col.OffsetTop = 10;
        btn.AddChild(col);
        var t = new Label { Text = title, MouseFilter = MouseFilterEnum.Ignore };
        t.AddThemeFontSizeOverride("font_size", 24);
        t.AddThemeColorOverride("font_color", open ? Ink : Soft);
        col.AddChild(t);
        var b = new Label
        {
            Text = body,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        b.AddThemeFontSizeOverride("font_size", 18);
        b.AddThemeColorOverride("font_color", Soft);
        col.AddChild(b);
        return btn;
    }

    private static Label MakeHint(string text)
    {
        var l = new Label
        {
            Text = text ?? "",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        l.AddThemeFontSizeOverride("font_size", 18);
        l.AddThemeColorOverride("font_color", Soft);
        return l;
    }

    private static Label MakeBody(string text, Color? color = null)
    {
        var l = new Label
        {
            Text = text ?? "",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        l.AddThemeFontSizeOverride("font_size", 22);
        l.AddThemeColorOverride("font_color", color ?? Ink);
        return l;
    }

    private class RememberEntry
    {
        public string Title { get; set; } = "";
        public string Text { get; set; } = "";
        public string Choice { get; set; } = "";
        public int Value { get; set; } = -1;
        public string Where { get; set; } = "";
    }

    private class RemembersFile
    {
        public List<RememberEntry> Entries { get; set; } = new();
    }
}

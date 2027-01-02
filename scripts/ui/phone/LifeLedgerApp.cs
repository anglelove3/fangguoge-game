using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 生活账本 / 零钱明细。暖纸色手账，按章节翻开他记下的收入和悄悄花掉的钱。
/// </summary>
public partial class LifeLedgerAppPage : PhoneAppPage
{
    private static readonly Color PaperBg = new(0.925f, 0.886f, 0.784f);
    private static readonly Color PaperCard = new(0.975f, 0.952f, 0.886f);
    private static readonly Color InkDark = new(0.18f, 0.13f, 0.08f);
    private static readonly Color InkGrey = new(0.45f, 0.40f, 0.34f);
    private static readonly Color Rule = new(0.62f, 0.48f, 0.34f, 0.35f);
    private static readonly Color IncomeInk = new(0.28f, 0.46f, 0.32f);
    private static readonly Color ExpenseInk = new(0.62f, 0.28f, 0.22f);
    private static readonly Color Seal = new(0.62f, 0.24f, 0.20f);
    private static readonly Color HeaderBrown = new(0.42f, 0.30f, 0.20f);

    private static readonly string[] Filters = { "全部", "餐饮", "驻唱", "交通", "心意" };

    private Label incomeLabel;
    private Label expenseLabel;
    private Label balanceLabel;
    private Label emotionLabel;
    private ColorRect herBar;
    private ColorRect selfBar;
    private Control barTrack;
    private VBoxContainer listColumn;
    private readonly List<Button> filterButtons = new();
    private string activeFilter = "全部";

    private Control receiptLayer;
    private Label receiptMerchant;
    private Label receiptMeta;
    private Label receiptAmount;
    private Label receiptNote;
    private Label receiptStamp;
    private HBoxContainer tagRow;
    private readonly List<Button> tagButtons = new();
    private LifeLedgerData.Entry openEntry;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var paper = new ColorRect { Color = PaperBg, MouseFilter = MouseFilterEnum.Ignore };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(paper);

        var (_, box, _) = MakeHeader(HeaderBrown);
        AddBackAndTitle(box, PhoneData.App("ledger")?.Name ?? LifeLedgerData.Data.Title, Colors.White);

        BuildSummary();
        BuildFilters();
        BuildList();
        BuildReceipt();
        Rebuild();
    }

    public override void OnShown() => Rebuild();

    public override bool GoBack()
    {
        if (receiptLayer != null && receiptLayer.Visible)
        {
            CloseReceipt();
            return true;
        }
        return false;
    }

    protected override void OnHeaderBack()
    {
        if (receiptLayer != null && receiptLayer.Visible)
        {
            CloseReceipt();
            return;
        }
        RequestBack();
    }

    /// <summary>截图 / 验收用：直接翻开某一笔的收据。</summary>
    public void OpenReceiptById(string id)
    {
        foreach (var entry in LifeLedgerData.VisibleEntries())
        {
            if (entry.Id == id)
            {
                OpenReceipt(entry);
                return;
            }
        }
    }

    /// <summary>截图 / 验收用：给当前收据盖一枚记忆标签。</summary>
    public void StampOpenReceipt(string tag)
    {
        if (openEntry == null || string.IsNullOrEmpty(tag))
            return;
        LifeLedgerData.Stamp(openEntry.Id, tag);
        RefreshReceiptStamp();
        Rebuild();
        OpenReceipt(openEntry);
    }

    private void BuildSummary()
    {
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var style = new StyleBoxFlat
        {
            BgColor = PaperCard,
            BorderColor = Rule,
            ShadowColor = new Color(0.28f, 0.18f, 0.10f, 0.10f),
            ShadowSize = 6,
            ShadowOffset = new Vector2(0, 2),
        };
        style.SetCornerRadiusAll(16);
        style.SetBorderWidthAll(1);
        style.ContentMarginLeft = 22;
        style.ContentMarginRight = 22;
        style.ContentMarginTop = 16;
        style.ContentMarginBottom = 16;
        card.AddThemeStyleboxOverride("panel", style);
        card.AnchorRight = 1f;
        card.OffsetLeft = 24;
        card.OffsetRight = -24;
        card.OffsetTop = 112;
        card.OffsetBottom = 318;
        AddChild(card);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        card.AddChild(col);

        var subtitle = MakeLabel(LifeLedgerData.Data.Subtitle + " · 走到哪一章，就记到哪一页", 20, InkGrey);
        col.AddChild(subtitle);

        var nums = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        nums.AddThemeConstantOverride("separation", 12);
        col.AddChild(nums);
        incomeLabel = MakeStat(nums, "总收入", IncomeInk);
        expenseLabel = MakeStat(nums, "总支出", ExpenseInk);
        balanceLabel = MakeStat(nums, "结余", InkDark);

        emotionLabel = MakeLabel("花在她身上 / 省在自己身上", 20, InkGrey);
        col.AddChild(emotionLabel);

        barTrack = new Control
        {
            MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(0, 16),
        };
        col.AddChild(barTrack);
        var trackBg = new ColorRect { Color = new Color(0.86f, 0.80f, 0.70f), MouseFilter = MouseFilterEnum.Ignore };
        trackBg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        barTrack.AddChild(trackBg);
        herBar = new ColorRect { Color = new Color(0.72f, 0.42f, 0.36f), MouseFilter = MouseFilterEnum.Ignore };
        herBar.AnchorBottom = 1f;
        barTrack.AddChild(herBar);
        selfBar = new ColorRect { Color = new Color(0.48f, 0.56f, 0.42f), MouseFilter = MouseFilterEnum.Ignore };
        selfBar.AnchorBottom = 1f;
        barTrack.AddChild(selfBar);
    }

    private Label MakeStat(HBoxContainer row, string caption, Color valueColor)
    {
        var box = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        box.AddThemeConstantOverride("separation", 2);
        row.AddChild(box);
        box.AddChild(MakeLabel(caption, 18, InkGrey));
        var value = MakeLabel("¥ 0.00", 26, valueColor);
        box.AddChild(value);
        return value;
    }

    private void BuildFilters()
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        row.AnchorRight = 1f;
        row.OffsetLeft = 24;
        row.OffsetRight = -24;
        row.OffsetTop = 330;
        row.OffsetBottom = 382;
        AddChild(row);

        foreach (var name in Filters)
        {
            string filter = name;
            var btn = new Button
            {
                Text = filter,
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 48),
            };
            btn.AddThemeFontSizeOverride("font_size", 22);
            btn.Pressed += () =>
            {
                activeFilter = filter;
                Rebuild();
            };
            UiSounds.Wire(btn);
            row.AddChild(btn);
            filterButtons.Add(btn);
        }
    }

    private void BuildList()
    {
        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.AnchorRight = 1f;
        pad.AnchorBottom = 1f;
        pad.OffsetTop = 392;
        pad.OffsetBottom = -16;
        pad.GrowHorizontal = GrowDirection.Both;
        pad.GrowVertical = GrowDirection.Both;
        pad.AddThemeConstantOverride("margin_left", 24);
        pad.AddThemeConstantOverride("margin_right", 24);
        AddChild(pad);

        var scroll = new ScrollContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        pad.AddChild(scroll);

        listColumn = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        listColumn.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(listColumn);
    }

    private void BuildReceipt()
    {
        receiptLayer = new Control { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        receiptLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(receiptLayer);

        var dim = new ColorRect
        {
            Color = new Color(0.18f, 0.12f, 0.08f, 0.46f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                AcceptEvent();
                CloseReceipt();
            }
        };
        receiptLayer.AddChild(dim);

        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.98f, 0.95f, 0.88f),
            BorderColor = new Color(0.55f, 0.40f, 0.28f, 0.55f),
            ShadowColor = new Color(0.16f, 0.10f, 0.06f, 0.28f),
            ShadowSize = 14,
            ShadowOffset = new Vector2(0, 6),
        };
        style.SetCornerRadiusAll(8);
        style.SetBorderWidthAll(2);
        style.ContentMarginLeft = 28;
        style.ContentMarginRight = 28;
        style.ContentMarginTop = 24;
        style.ContentMarginBottom = 24;
        card.AddThemeStyleboxOverride("panel", style);
        card.AnchorLeft = 0.5f;
        card.AnchorRight = 0.5f;
        card.AnchorTop = 0.5f;
        card.AnchorBottom = 0.5f;
        card.OffsetLeft = -300;
        card.OffsetRight = 300;
        card.OffsetTop = -280;
        card.OffsetBottom = 300;
        receiptLayer.AddChild(card);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 10);
        card.AddChild(col);

        col.AddChild(MakeLabel("手写收据 · 零钱明细", 18, InkGrey));
        receiptMerchant = MakeLabel("", 32, InkDark);
        col.AddChild(receiptMerchant);
        receiptMeta = MakeLabel("", 20, InkGrey);
        col.AddChild(receiptMeta);
        receiptAmount = MakeLabel("", 34, ExpenseInk);
        col.AddChild(receiptAmount);

        var dash = new ColorRect { Color = Rule, MouseFilter = MouseFilterEnum.Ignore };
        dash.CustomMinimumSize = new Vector2(0, 2);
        col.AddChild(dash);

        col.AddChild(MakeLabel("他自己在边上写的一句", 18, InkGrey));
        receiptNote = MakeLabel("", 24, InkDark);
        receiptNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(receiptNote);

        receiptStamp = MakeLabel("", 22, Seal);
        col.AddChild(receiptStamp);

        col.AddChild(MakeLabel("记一笔", 20, InkGrey));
        tagRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        tagRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(tagRow);
        foreach (var tag in LifeLedgerData.MemoryTags)
        {
            string captured = tag;
            var btn = new Button
            {
                Text = captured,
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 48),
            };
            btn.AddThemeFontSizeOverride("font_size", 20);
            StylePaperButton(btn, false);
            btn.Pressed += () =>
            {
                if (openEntry == null)
                    return;
                LifeLedgerData.Stamp(openEntry.Id, captured);
                RefreshReceiptStamp();
                Rebuild();
                Toast("记下了 · " + captured);
            };
            UiSounds.Wire(btn);
            tagRow.AddChild(btn);
            tagButtons.Add(btn);
        }

        var close = new Button
        {
            Text = "合上这页",
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(0, 48),
        };
        close.AddThemeFontSizeOverride("font_size", 22);
        StylePaperButton(close, true);
        close.Pressed += CloseReceipt;
        UiSounds.Wire(close);
        col.AddChild(close);
    }

    private void Rebuild()
    {
        RefreshFilterStyles();
        var visible = LifeLedgerData.VisibleEntries();
        LifeLedgerData.Totals(visible, out double income, out double expense, out double balance,
            out double spentOnHer, out double savedOnSelf);

        incomeLabel.Text = FormatMoney(income);
        expenseLabel.Text = FormatMoney(expense);
        balanceLabel.Text = FormatMoney(balance);
        emotionLabel.Text = $"花在她身上 {FormatMoney(spentOnHer)}  ·  省在自己身上 {FormatMoney(savedOnSelf)}";
        UpdateEmotionBar(spentOnHer, savedOnSelf);

        foreach (var child in listColumn.GetChildren())
            child.QueueFree();

        int shown = 0;
        for (int i = visible.Count - 1; i >= 0; i--)
        {
            var entry = visible[i];
            if (!MatchesFilter(entry))
                continue;
            listColumn.AddChild(MakeRow(entry));
            shown++;
        }

        if (shown == 0)
        {
            var empty = MakeLabel(visible.Count == 0
                ? "这一页还是空的。走到该花钱、该挣钱的时候，这里会自己长出一行。"
                : "这一栏暂时没有记下的账。", 22, InkGrey);
            empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            listColumn.AddChild(empty);
        }
    }

    private void UpdateEmotionBar(double spentOnHer, double savedOnSelf)
    {
        double total = spentOnHer + savedOnSelf;
        float herRatio = total <= 0.001 ? 0.5f : (float)(spentOnHer / total);
        herBar.AnchorLeft = 0f;
        herBar.AnchorRight = herRatio;
        herBar.OffsetLeft = 0;
        herBar.OffsetRight = 0;
        herBar.OffsetTop = 0;
        herBar.OffsetBottom = 0;
        selfBar.AnchorLeft = herRatio;
        selfBar.AnchorRight = 1f;
        selfBar.OffsetLeft = 0;
        selfBar.OffsetRight = 0;
        selfBar.OffsetTop = 0;
        selfBar.OffsetBottom = 0;
    }

    private bool MatchesFilter(LifeLedgerData.Entry entry)
    {
        if (activeFilter == "全部")
            return true;
        if (activeFilter == "心意")
            return entry.Category == "礼物" || entry.SpentOnHer;
        return entry.Category == activeFilter;
    }

    private Button MakeRow(LifeLedgerData.Entry entry)
    {
        var btn = new Button
        {
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(0, 108),
        };
        StylePaperButton(btn, false);
        if (entry.IsHighlight)
        {
            var normal = (StyleBoxFlat)btn.GetThemeStylebox("normal").Duplicate();
            normal.BorderColor = new Color(0.62f, 0.36f, 0.24f, 0.55f);
            normal.SetBorderWidthAll(2);
            btn.AddThemeStyleboxOverride("normal", normal);
        }

        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 12);
        var wrap = UiKit.WrapMargin(line, 18, 12, 18, 12);
        wrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        btn.AddChild(wrap);

        var col = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        col.AddThemeConstantOverride("separation", 2);
        line.AddChild(col);

        string mark = entry.IsHighlight ? "※ " : "";
        col.AddChild(MakeLabel(mark + entry.Merchant, 26, InkDark));
        string tag = LifeLedgerData.TagOf(entry.Id);
        string foot = entry.DateLabel + " · " + entry.Category;
        if (!string.IsNullOrEmpty(tag))
            foot += " · " + tag;
        else if (!LifeLedgerData.IsViewed(entry.Id))
            foot += " · 未翻开";
        col.AddChild(MakeLabel(foot, 18, InkGrey));

        var amount = MakeLabel(FormatSigned(entry.Amount), 26, entry.Amount >= 0 ? IncomeInk : ExpenseInk);
        amount.VerticalAlignment = VerticalAlignment.Center;
        amount.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        line.AddChild(amount);

        btn.Pressed += () => OpenReceipt(entry);
        UiSounds.Wire(btn);
        return btn;
    }

    private void OpenReceipt(LifeLedgerData.Entry entry)
    {
        if (entry == null)
            return;
        openEntry = entry;
        LifeLedgerData.MarkViewed(entry.Id);
        receiptMerchant.Text = entry.Merchant;
        receiptMeta.Text = $"{entry.DateLabel}  ·  {entry.Category}";
        receiptAmount.Text = FormatSigned(entry.Amount);
        receiptAmount.AddThemeColorOverride("font_color", entry.Amount >= 0 ? IncomeInk : ExpenseInk);
        receiptNote.Text = entry.WryNote;
        RefreshReceiptStamp();
        receiptLayer.Visible = true;
        receiptLayer.Modulate = new Color(1, 1, 1, 0);
        CreateTween().TweenProperty(receiptLayer, "modulate:a", 1f, 0.14);
        Rebuild();
    }

    private void RefreshReceiptStamp()
    {
        string tag = openEntry == null ? "" : LifeLedgerData.TagOf(openEntry.Id);
        receiptStamp.Text = string.IsNullOrEmpty(tag) ? "还没盖章。选一句留给自己。" : "已记下 · " + tag;
        for (int i = 0; i < tagButtons.Count && i < LifeLedgerData.MemoryTags.Count; i++)
            StylePaperButton(tagButtons[i], LifeLedgerData.MemoryTags[i] == tag);
    }

    private void CloseReceipt()
    {
        if (receiptLayer != null)
            receiptLayer.Visible = false;
        openEntry = null;
    }

    private void RefreshFilterStyles()
    {
        for (int i = 0; i < filterButtons.Count; i++)
            StylePaperButton(filterButtons[i], Filters[i] == activeFilter);
    }

    private static void StylePaperButton(Button btn, bool selected)
    {
        var normal = new StyleBoxFlat
        {
            BgColor = selected ? new Color(0.55f, 0.38f, 0.24f) : PaperCard,
            BorderColor = Rule,
        };
        normal.SetCornerRadiusAll(14);
        normal.SetBorderWidthAll(1);
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = selected ? new Color(0.60f, 0.42f, 0.28f) : new Color(0.995f, 0.975f, 0.918f);
        var pressed = (StyleBoxFlat)normal.Duplicate();
        pressed.BgColor = selected ? new Color(0.48f, 0.32f, 0.20f) : new Color(0.935f, 0.905f, 0.83f);
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeColorOverride("font_color", selected ? Colors.White : InkDark);
        btn.AddThemeColorOverride("font_hover_color", selected ? Colors.White : InkDark);
        btn.AddThemeColorOverride("font_pressed_color", selected ? Colors.White : InkDark);
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static string FormatMoney(double value) => "¥ " + Math.Abs(value).ToString("0.00");

    private static string FormatSigned(double value) =>
        (value >= 0 ? "+" : "−") + Math.Abs(value).ToString("0.00");
}

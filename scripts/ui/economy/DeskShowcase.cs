using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 书桌陈列柜：剧情纪念物 + 小卖部购入物。点开已收集物件看专属回忆独白。
/// </summary>
public partial class DeskShowcase : PhoneAppPage
{
    private GridContainer grid;
    private Label counter;
    private Label collageCounter;
    private Label monologue;
    private Label detailName;
    private bool phoneChrome = true;
    private bool standalone;
    private bool collageMode;
    private string collageFirst = "";
    private Action requestRefresh;

    public static void Show(Control host)
    {
        var tree = host?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;
        var existing = tree.Root.GetNodeOrNull("DeskLayer");
        if (existing != null)
        {
            tree.Root.RemoveChild(existing);
            existing.Free();
        }
        var canvas = new CanvasLayer { Name = "DeskLayer", Layer = 80 };
        tree.Root.AddChild(canvas);
        var layer = JobsAppPage.MakeLayer(canvas, "DeskLayerBody");
        var page = new DeskShowcase { phoneChrome = false, standalone = true };
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        page.OffsetLeft = -540;
        page.OffsetRight = 540;
        page.OffsetTop = -340;
        page.OffsetBottom = 340;
        layer.AddChild(page);
        page.BuildStandalone(() => canvas.QueueFree());
    }

    public static void FillPhoneBody(Control bodyHost, Action refresh = null)
    {
        foreach (var c in bodyHost.GetChildren())
            (c as Node)?.QueueFree();
        var page = new DeskShowcase { phoneChrome = true, requestRefresh = refresh };
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        bodyHost.AddChild(page);
        page.BuildPhone();
    }

    private bool built;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        if (!standalone)
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        if (!built && !standalone)
            BuildPhone();
    }

    public override void OnShown() => Rebuild();

    private void BuildPhone()
    {
        if (built)
            return;
        built = true;
        var bg = new ColorRect { Color = new Color(0.95f, 0.91f, 0.84f), MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);
        var (_, box, _) = MakeHeader(new Color(0.42f, 0.30f, 0.20f));
        AddBackAndTitle(box, PhoneData.App("desk")?.Name ?? EconomyData.Desk.Title, Colors.White);
        var body = new Control { MouseFilter = MouseFilterEnum.Ignore };
        body.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        body.OffsetTop = 100;
        AddChild(body);
        BuildContent(body, null);
        Rebuild();
    }

    private void BuildStandalone(Action onClose)
    {
        if (built)
            return;
        built = true;
        MouseFilter = MouseFilterEnum.Stop;
        var shell = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        shell.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        shell.AddThemeStyleboxOverride("panel", PaperUi.Panel(PaperUi.Paper, 14, 1, 8));
        AddChild(shell);
        BuildContent(shell, onClose);
        Rebuild();
    }

    private void BuildContent(Control host, Action onClose)
    {
        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 8);
        if (host is PanelContainer)
            host.AddChild(UiKit.WrapMargin(outer, 16, 12, 16, 12));
        else
        {
            var wrap = UiKit.WrapMargin(outer, 16, 10, 16, 10);
            wrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            host.AddChild(wrap);
        }

        if (!phoneChrome)
            outer.AddChild(MakeLabel(EconomyData.Desk.Title, 24, PaperUi.Ink));
        counter = MakeLabel("", 16, PaperUi.InkSoft);
        outer.AddChild(counter);
        collageCounter = MakeLabel("", 15, PaperUi.InkSoft);
        outer.AddChild(collageCounter);
        outer.AddChild(MakeLabel("剧情里捡到的，和小卖部带回来的，都摆在这儿。没拿到的只留一道影子。", 13, PaperUi.Muted));
        var collageBtn = new Button { Text = "拼贴：选两件并排", CustomMinimumSize = new Vector2(0, 36) };
        PaperUi.StyleDrawerRow(collageBtn, 14);
        collageBtn.Pressed += () =>
        {
            collageMode = !collageMode;
            collageFirst = "";
            collageBtn.Text = collageMode ? "拼贴中：再点两件" : "拼贴：选两件并排";
            if (detailName != null)
                detailName.Text = collageMode ? NarrativeLedger.Collages.Hint : "点一件东西，听听它还记得什么。";
        };
        outer.AddChild(collageBtn);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, phoneChrome ? 320 : 280),
        };
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        outer.AddChild(scroll);
        grid = new GridContainer { Columns = phoneChrome ? 3 : 6, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        scroll.AddChild(grid);
        scroll.Resized += () =>
        {
            if (grid != null)
                grid.CustomMinimumSize = new Vector2(Mathf.Max(0, scroll.Size.X - 8), 0);
        };

        detailName = MakeLabel("点一件东西，听听它还记得什么。", 16, PaperUi.Ink);
        outer.AddChild(detailName);
        monologue = MakeLabel("", 15, PaperUi.InkSoft);
        monologue.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        monologue.CustomMinimumSize = new Vector2(0, 72);
        outer.AddChild(monologue);

        if (onClose != null)
        {
            var close = new Button { Text = "合上" };
            PaperUi.StylePrimaryButton(close, 18);
            close.Pressed += () => onClose();
            outer.AddChild(close);
        }
    }

    private void Rebuild()
    {
        var (owned, total) = Economy.DeskProgress();
        if (counter != null)
            counter.Text = string.Format(EconomyData.Desk.Counter ?? "已收集 {0} / {1}", owned, total);
        if (collageCounter != null)
            collageCounter.Text = string.Format(NarrativeLedger.Collages.Counter ?? "拼贴回忆 {0}/{1}",
                NarrativeLedger.CollageDiscoveredCount, NarrativeLedger.CollageTotal);
        if (grid == null)
            return;
        foreach (var c in grid.GetChildren())
            c.QueueFree();

        foreach (var item in EconomyData.Desk.Items ?? new List<EconomyData.DeskItem>())
            grid.AddChild(MakeSlot(item));
        requestRefresh?.Invoke();
    }

    private Control MakeSlot(EconomyData.DeskItem item)
    {
        bool open = Economy.DeskUnlocked(item);
        var btn = new Button
        {
            CustomMinimumSize = new Vector2(phoneChrome ? 150 : 156, 168),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
        };
        PaperUi.StyleDrawerRow(btn, 13, open);
        btn.Text = "";

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        col.AddThemeConstantOverride("separation", 4);
        btn.AddChild(col);

        if (!string.IsNullOrEmpty(item.Icon) && ResourceLoader.Exists(item.Icon))
        {
            var icon = new TextureRect
            {
                Texture = GD.Load<Texture2D>(item.Icon),
                CustomMinimumSize = new Vector2(0, 108),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore,
                Modulate = open ? Colors.White : new Color(0.42f, 0.38f, 0.34f, 0.92f),
            };
            col.AddChild(icon);
        }

        var name = new Label
        {
            Text = open ? item.Name : "？",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        name.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(13));
        name.AddThemeColorOverride("font_color", PaperUi.Ink);
        col.AddChild(name);

        var captured = item;
        btn.Pressed += () =>
        {
            if (collageMode)
                PickCollage(captured);
            else
                ShowItem(captured);
        };
        return btn;
    }

    private void PickCollage(EconomyData.DeskItem item)
    {
        if (!Economy.DeskUnlocked(item))
        {
            if (detailName != null)
                detailName.Text = EconomyData.Desk.LockedName;
            if (monologue != null)
                monologue.Text = string.IsNullOrEmpty(item.Hint) ? "还没拿到。影子先留在这儿。" : item.Hint;
            return;
        }
        if (string.IsNullOrEmpty(collageFirst))
        {
            collageFirst = item.Id;
            if (detailName != null)
                detailName.Text = item.Name;
            if (monologue != null)
                monologue.Text = NarrativeLedger.Collages.NeedTwo;
            return;
        }
        if (collageFirst == item.Id)
        {
            if (monologue != null)
                monologue.Text = "同一件东西摆两次，还是它自己。再选另一件。";
            return;
        }
        string firstId = collageFirst;
        collageFirst = "";
        var first = FindDeskItem(firstId);
        string vignette = NarrativeLedger.DiscoverCollage(firstId, item.Id);
        var pair = NarrativeLedger.FindPair(firstId, item.Id);
        if (detailName != null)
            detailName.Text = pair != null ? pair.Title : $"{first?.Name ?? firstId} · {item.Name}";
        if (monologue != null)
            monologue.Text = vignette;
        if (collageCounter != null)
            collageCounter.Text = string.Format(NarrativeLedger.Collages.Counter ?? "拼贴回忆 {0}/{1}",
                NarrativeLedger.CollageDiscoveredCount, NarrativeLedger.CollageTotal);
    }

    private static EconomyData.DeskItem FindDeskItem(string id)
    {
        foreach (var item in EconomyData.Desk.Items ?? new List<EconomyData.DeskItem>())
            if (item.Id == id)
                return item;
        return null;
    }

    private void ShowItem(EconomyData.DeskItem item)
    {
        bool open = Economy.DeskUnlocked(item);
        if (detailName != null)
            detailName.Text = open ? item.Name : EconomyData.Desk.LockedName;
        if (monologue != null)
        {
            if (!open)
                monologue.Text = string.IsNullOrEmpty(item.Hint) ? "还没拿到。影子先留在这儿。" : item.Hint;
            else if (item.Id == "rain_letter" && SidePlay.LatestLetter != null)
                monologue.Text = item.Monologue + "\n\n" + SidePlay.LatestLetter.Body;
            else
                monologue.Text = item.Monologue;
        }
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        l.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        l.AddThemeColorOverride("font_color", color);
        return l;
    }
}

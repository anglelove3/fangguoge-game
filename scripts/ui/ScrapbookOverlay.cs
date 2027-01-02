using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

/// <summary>
/// 「后来」拍立得手账：从纪念相册或结束页打开，挑最多四张已解锁照片，
/// 选纸、邮戳和一句题字，存进档，再导出一张明信片 PNG。
/// </summary>
public partial class ScrapbookOverlay : Control
{
    public const string DataPath = "res://data/phone/scrapbook.json";
    public const string PostcardDir = "user://postcards";

    public static string LastPostcardPath { get; private set; } = "";

    private static ScrapbookFile data;

    private ScrapbookState.ScrapbookSave draft = ScrapbookState.CurrentCopy();
    private int selectedSlot;
    private ColorRect dim;
    private PanelContainer paperPanel;
    private Control spreadHost;
    private Control pickerHost;
    private Label toastLabel;
    private LineEdit customEdit;
    private Label captionPreview;
    private readonly List<Button> slotButtons = new();
    private bool exporting;
    private bool built;

    public static ScrapbookFile Data =>
        data ??= DataStore.LoadJson<ScrapbookFile>(DataPath) ?? ScrapbookFile.Fallback();

    public static void Show(Control host)
    {
        if (host == null)
            return;
        if (host.GetNodeOrNull<Control>("ScrapbookOverlay") != null)
            return;

        MemoryAlbum.Backfill();
        ScrapbookState.EnsureDraftPhotos();

        var overlay = new ScrapbookOverlay { Name = "ScrapbookOverlay" };
        host.AddChild(overlay);
    }

    public override void _Ready()
    {
        Build();
    }

    /// <summary>给验收脚本用：打开后立刻按当前页导出明信片。</summary>
    public async void ExportPostcardNow()
    {
        string path = await ExportPostcardAsync();
        GD.Print(string.IsNullOrEmpty(path) ? "[手账] 明信片导出失败" : $"[手账] 明信片已导出 {path}");
    }

    private void Build()
    {
        if (built)
            return;
        built = true;
        if (string.IsNullOrEmpty(Name))
            Name = "ScrapbookOverlay";
        MemoryAlbum.Backfill();
        ScrapbookState.EnsureDraftPhotos();
        draft = ScrapbookState.CurrentCopy();
        ZIndex = 340;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(new EscDismiss());

        dim = new ColorRect { Color = PaperUi.Dim with { A = 0.78f }, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var root = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        root.OffsetLeft = 36;
        root.OffsetRight = -36;
        root.OffsetTop = 28;
        root.OffsetBottom = -28;
        root.AddThemeConstantOverride("separation", 22);
        AddChild(root);

        paperPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Stop,
        };
        root.AddChild(paperPanel);

        spreadHost = new Control { MouseFilter = MouseFilterEnum.Ignore };
        spreadHost.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        paperPanel.AddChild(spreadHost);

        pickerHost = new PanelContainer
        {
            CustomMinimumSize = new Vector2(460, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Stop,
        };
        pickerHost.AddThemeStyleboxOverride("panel", PaperUi.Drawer());
        root.AddChild(pickerHost);

        toastLabel = new Label
        {
            Visible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        toastLabel.AddThemeFontSizeOverride("font_size", 20);
        toastLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.94f, 0.84f));
        toastLabel.AnchorLeft = 0.18f;
        toastLabel.AnchorRight = 0.82f;
        toastLabel.AnchorTop = 1f;
        toastLabel.AnchorBottom = 1f;
        toastLabel.OffsetTop = -78;
        toastLabel.OffsetBottom = -28;
        AddChild(toastLabel);

        RefreshAll();
    }

    private void RefreshAll()
    {
        ApplyPaperChrome();
        RebuildSpread();
        RebuildPicker();
    }

    private ScrapbookFile.PaperTheme CurrentPaper() =>
        FindPaper(draft.paperId) ?? Data.Papers[0];

    private ScrapbookFile.StampDef CurrentStamp() =>
        FindStamp(draft.stampId) ?? Data.Stamps[0];

    private string CurrentCaption()
    {
        if (!string.IsNullOrWhiteSpace(draft.customCaption))
            return draft.customCaption.Trim();
        var preset = FindCaption(draft.captionId);
        return preset?.Text ?? Data.Captions[0].Text;
    }

    private void ApplyPaperChrome()
    {
        var paper = CurrentPaper();
        var sb = PaperUi.Panel(ParseHex(paper.Paper), 18, 1, 16);
        sb.BorderColor = ParseHex(paper.Ink) with { A = 0.35f };
        sb.ContentMarginLeft = 18;
        sb.ContentMarginRight = 18;
        sb.ContentMarginTop = 16;
        sb.ContentMarginBottom = 16;
        paperPanel.AddThemeStyleboxOverride("panel", sb);
    }

    private void RebuildSpread()
    {
        foreach (var child in spreadHost.GetChildren())
            child.QueueFree();
        slotButtons.Clear();

        var paper = CurrentPaper();
        var ink = ParseHex(paper.Ink);
        var inkSoft = ParseHex(paper.InkSoft);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        col.AddThemeConstantOverride("separation", 8);
        spreadHost.AddChild(col);

        var head = new HBoxContainer();
        col.AddChild(head);
        var title = MakeLabel(Data.Title, 36, ink);
        head.AddChild(title);
        var sub = MakeLabel(Data.Subtitle, 18, inkSoft);
        sub.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        sub.VerticalAlignment = VerticalAlignment.Center;
        head.AddChild(sub);
        var close = new Button { Text = "✕", FocusMode = FocusModeEnum.All };
        close.AddThemeFontSizeOverride("font_size", 26);
        close.AddThemeColorOverride("font_color", ink);
        close.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        close.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        close.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        close.Pressed += QueueFree;
        head.AddChild(close);

        var board = new Control
        {
            CustomMinimumSize = new Vector2(0, 640),
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        col.AddChild(board);

        float[] tilts = { -4.2f, 3.1f, -2.6f, 3.8f };
        Vector2[] origins =
        {
            new(36, 18),
            new(430, 8),
            new(52, 318),
            new(446, 308),
        };
        for (int i = 0; i < 4; i++)
        {
            int slot = i;
            var polaroid = MakePolaroid(slot, tilts[i], interactive: true);
            polaroid.Position = origins[i];
            board.AddChild(polaroid);
        }

        var stamp = MakeStampBadge(CurrentStamp(), paper, 118);
        stamp.Position = new Vector2(860, 28);
        board.AddChild(stamp);

        captionPreview = MakeLabel(CurrentCaption(), 24, ink);
        captionPreview.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        captionPreview.HorizontalAlignment = HorizontalAlignment.Center;
        captionPreview.CustomMinimumSize = new Vector2(0, 40);
        col.AddChild(captionPreview);
    }

    private Control MakePolaroid(int slot, float tilt, bool interactive)
    {
        var paper = CurrentPaper();
        string photoId = slot < draft.photoIds.Count ? draft.photoIds[slot] : "";
        var entry = FindAlbumPhoto(photoId);

        var wrap = new Control
        {
            CustomMinimumSize = new Vector2(340, 292),
            Size = new Vector2(340, 292),
            RotationDegrees = tilt,
            PivotOffset = new Vector2(170, 146),
            MouseFilter = interactive ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore,
        };

        var frame = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        frame.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var frameSb = new StyleBoxFlat
        {
            BgColor = ParseHex(paper.Polaroid),
            BorderColor = ParseHex(paper.Ink) with { A = 0.18f },
            ShadowColor = new Color(0.12f, 0.08f, 0.04f, 0.28f),
            ShadowSize = 10,
            ShadowOffset = new Vector2(0, 6),
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 14,
            ContentMarginBottom = 12,
        };
        frameSb.SetBorderWidthAll(1);
        frame.AddThemeStyleboxOverride("panel", frameSb);
        wrap.AddChild(frame);

        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 8);
        frame.AddChild(box);

        var photo = new TextureRect
        {
            CustomMinimumSize = new Vector2(312, 214),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        if (entry != null && !string.IsNullOrEmpty(entry.Photo) && ResourceLoader.Exists(entry.Photo))
            photo.Texture = GD.Load<Texture2D>(entry.Photo);
        else
            photo.Modulate = ParseHex(paper.PaperDeep);
        box.AddChild(photo);

        string line = entry == null
            ? Data.EmptySlot
            : (string.IsNullOrEmpty(entry.Date) ? entry.Caption : entry.Date);
        var cap = MakeLabel(line, 16, ParseHex(paper.InkSoft));
        cap.HorizontalAlignment = HorizontalAlignment.Center;
        cap.ClipText = true;
        box.AddChild(cap);

        wrap.AddChild(MakeTape(new Vector2(18, -8), -18f, ParseHex(paper.Tape)));
        wrap.AddChild(MakeTape(new Vector2(268, -6), 16f, ParseHex(paper.Tape)));

        if (interactive)
        {
            var hit = new Button
            {
                Flat = true,
                FocusMode = FocusModeEnum.All,
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            hit.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            var empty = new StyleBoxEmpty();
            hit.AddThemeStyleboxOverride("normal", empty);
            hit.AddThemeStyleboxOverride("hover", empty);
            hit.AddThemeStyleboxOverride("pressed", empty);
            hit.AddThemeStyleboxOverride("focus", empty);
            int pick = slot;
            hit.Pressed += () =>
            {
                selectedSlot = pick;
                RebuildPicker();
            };
            wrap.AddChild(hit);
            slotButtons.Add(hit);
            if (slot == selectedSlot)
            {
                var ring = new Panel { MouseFilter = MouseFilterEnum.Ignore };
                ring.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                var ringSb = new StyleBoxFlat
                {
                    BgColor = new Color(0, 0, 0, 0),
                    BorderColor = ParseHex(paper.Stamp) with { A = 0.85f },
                };
                ringSb.SetBorderWidthAll(3);
                ring.AddThemeStyleboxOverride("panel", ringSb);
                wrap.AddChild(ring);
            }
        }

        return wrap;
    }

    private static ColorRect MakeTape(Vector2 pos, float rot, Color color)
    {
        var tape = new ColorRect
        {
            Color = color with { A = 0.72f },
            Size = new Vector2(78, 22),
            Position = pos,
            RotationDegrees = rot,
            PivotOffset = new Vector2(39, 11),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        return tape;
    }

    private static Control MakeStampBadge(ScrapbookFile.StampDef stamp, ScrapbookFile.PaperTheme paper, float size)
    {
        var badge = new PanelContainer
        {
            CustomMinimumSize = new Vector2(size, size),
            Size = new Vector2(size, size),
            MouseFilter = MouseFilterEnum.Ignore,
            RotationDegrees = -12f,
            PivotOffset = new Vector2(size * 0.5f, size * 0.5f),
        };
        var ink = ParseHex(paper.Stamp);
        var sb = new StyleBoxFlat
        {
            BgColor = ParseHex(paper.Paper) with { A = 0.18f },
            BorderColor = ink with { A = 0.82f },
        };
        sb.SetBorderWidthAll(3);
        sb.SetCornerRadiusAll((int)(size * 0.5f));
        sb.ContentMarginLeft = sb.ContentMarginRight = 8;
        sb.ContentMarginTop = sb.ContentMarginBottom = 10;
        badge.AddThemeStyleboxOverride("panel", sb);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 0);
        badge.AddChild(col);
        var glyph = MakeLabel(stamp.Glyph, 32, ink);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(glyph);
        var name = MakeLabel(stamp.Name, 13, ink);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(name);
        return badge;
    }

    private void RebuildPicker()
    {
        foreach (var child in pickerHost.GetChildren())
            child.QueueFree();

        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        pickerHost.AddChild(scroll);

        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(col);

        col.AddChild(MakeLabel("做一页手账", 26, PaperUi.Ink));
        col.AddChild(MakeLabel($"先点左边第 {selectedSlot + 1} 格，再点下面的照片。", 16, PaperUi.Muted));

        var photos = UnlockedPhotos();
        if (photos.Count == 0)
        {
            var empty = MakeLabel(Data.EmptyAlbum, 18, PaperUi.InkSoft);
            empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(empty);
        }
        else
        {
            var grid = new GridContainer { Columns = 3 };
            grid.AddThemeConstantOverride("h_separation", 8);
            grid.AddThemeConstantOverride("v_separation", 8);
            col.AddChild(grid);
            foreach (var photo in photos)
            {
                var tile = MakePhotoTile(photo);
                grid.AddChild(tile);
            }
        }

        col.AddChild(MakeLabel("纸", 18, PaperUi.Ink));
        col.AddChild(MakeChoiceRow(Data.Papers.ConvertAll(p => (p.Id, p.Name)), draft.paperId, id =>
        {
            draft.paperId = id;
            RefreshAll();
        }));

        col.AddChild(MakeLabel("邮戳", 18, PaperUi.Ink));
        col.AddChild(MakeChoiceRow(Data.Stamps.ConvertAll(s => (s.Id, s.Name)), draft.stampId, id =>
        {
            draft.stampId = id;
            RefreshAll();
        }));

        col.AddChild(MakeLabel("题字", 18, PaperUi.Ink));
        foreach (var cap in Data.Captions)
        {
            string id = cap.Id;
            var btn = new Button
            {
                Text = cap.Text,
                Alignment = HorizontalAlignment.Left,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            bool active = string.IsNullOrWhiteSpace(draft.customCaption) && draft.captionId == id;
            PaperUi.StyleDrawerRow(btn, 16, active);
            btn.Pressed += () =>
            {
                draft.captionId = id;
                draft.customCaption = "";
                if (customEdit != null)
                    customEdit.Text = "";
                RefreshAll();
            };
            col.AddChild(btn);
        }

        customEdit = new LineEdit
        {
            PlaceholderText = Data.CustomPlaceholder,
            MaxLength = Data.CustomMaxLength > 0 ? Data.CustomMaxLength : 28,
            Text = draft.customCaption ?? "",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        customEdit.AddThemeFontSizeOverride("font_size", 18);
        customEdit.TextChanged += text =>
        {
            draft.customCaption = text ?? "";
            if (captionPreview != null)
                captionPreview.Text = CurrentCaption();
        };
        col.AddChild(customEdit);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 10);
        col.AddChild(actions);

        var save = new Button { Text = "保存这一页", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        PaperUi.StylePrimaryButton(save, 18);
        save.Pressed += SaveDraft;
        actions.AddChild(save);

        var export = new Button { Text = "导出明信片", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        PaperUi.StylePrimaryButton(export, 18);
        export.Pressed += () => ExportPostcardNow();
        actions.AddChild(export);
    }

    private Control MakePhotoTile(PhoneData.PhotoEntry photo)
    {
        string id = MemoryAlbum.PhotoId(photo);
        bool used = draft.photoIds.Contains(id);
        var tile = new Button
        {
            CustomMinimumSize = new Vector2(148, 112),
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = photo.Caption,
        };
        PaperUi.StyleCardButton(tile, new Color(0.96f, 0.92f, 0.84f), used);
        if (!string.IsNullOrEmpty(photo.Photo) && ResourceLoader.Exists(photo.Photo))
        {
            var tex = new TextureRect
            {
                Texture = GD.Load<Texture2D>(photo.Photo),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            tex.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            tex.OffsetLeft = 6;
            tex.OffsetTop = 6;
            tex.OffsetRight = -6;
            tex.OffsetBottom = -6;
            tile.AddChild(tex);
        }
        tile.Pressed += () => AssignPhoto(id);
        return tile;
    }

    private Control MakeChoiceRow(List<(string Id, string Name)> items, string current, Action<string> pick)
    {
        var row = new HFlowContainer();
        row.AddThemeConstantOverride("h_separation", 8);
        row.AddThemeConstantOverride("v_separation", 8);
        foreach (var item in items)
        {
            string id = item.Id;
            var btn = new Button { Text = item.Name };
            PaperUi.StyleDrawerRow(btn, 16, id == current);
            btn.Pressed += () => pick(id);
            row.AddChild(btn);
        }
        return row;
    }

    private void AssignPhoto(string photoId)
    {
        while (draft.photoIds.Count < 4)
            draft.photoIds.Add("");
        int existing = draft.photoIds.IndexOf(photoId);
        if (existing >= 0 && existing != selectedSlot)
        {
            string swap = draft.photoIds[selectedSlot];
            draft.photoIds[existing] = swap;
        }
        draft.photoIds[selectedSlot] = photoId;
        RefreshAll();
    }

    private void SaveDraft()
    {
        ScrapbookState.Import(draft);
        GameManager.Instance?.SaveGame();
        ShowToast("这一页已经收进手账。");
    }

    public async Task<string> ExportPostcardAsync()
    {
        if (exporting)
            return LastPostcardPath;
        exporting = true;
        ScrapbookState.Import(draft);
        GameManager.Instance?.SaveGame();

        var viewport = new SubViewport
        {
            Name = "PostcardViewport",
            Size = new Vector2I(1600, 1200),
            TransparentBg = false,
            Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
        };
        AddChild(viewport);

        var card = BuildPostcardCard();
        viewport.AddChild(card);

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        string saved = "";
        var img = viewport.GetTexture()?.GetImage();
        if (img != null && !img.IsEmpty())
        {
            DirAccess.MakeDirRecursiveAbsolute(PostcardDir);
            string stamp = Time.GetDatetimeStringFromSystem().Replace(":", "-").Replace("T", "_");
            string path = $"{PostcardDir}/kaishidongle_postcard_{stamp}.png";
            if (img.SavePng(path) == Error.Ok)
                saved = ProjectSettings.GlobalizePath(path);
        }

        viewport.QueueFree();
        exporting = false;
        LastPostcardPath = saved ?? "";

        if (string.IsNullOrEmpty(LastPostcardPath))
        {
            ShowToast("明信片没有写成，再试一次。");
            DialogueManager.Instance?.ShowMetaToast("导出明信片", "没有写成，再试一次。");
        }
        else
        {
            ShowToast($"明信片已经收好。\n{LastPostcardPath}");
            DialogueManager.Instance?.ShowMetaToast("明信片已保存", LastPostcardPath);
        }
        return LastPostcardPath;
    }

    private Control BuildPostcardCard()
    {
        var paper = CurrentPaper();
        var root = new Control
        {
            CustomMinimumSize = new Vector2(1600, 1200),
            Size = new Vector2(1600, 1200),
            MouseFilter = MouseFilterEnum.Ignore,
        };

        var bg = new ColorRect
        {
            Color = ParseHex(paper.PaperDeep),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        root.AddChild(bg);

        var sheet = new Panel
        {
            Position = new Vector2(70, 56),
            Size = new Vector2(1460, 1088),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var sheetSb = new StyleBoxFlat
        {
            BgColor = ParseHex(paper.Paper),
            BorderColor = ParseHex(paper.Ink) with { A = 0.28f },
            ShadowColor = new Color(0.10f, 0.06f, 0.03f, 0.22f),
            ShadowSize = 18,
            ShadowOffset = new Vector2(0, 8),
        };
        sheetSb.SetBorderWidthAll(1);
        sheet.AddThemeStyleboxOverride("panel", sheetSb);
        root.AddChild(sheet);

        var title = MakeLabel(Data.Title, 54, ParseHex(paper.Ink));
        title.Position = new Vector2(120, 84);
        title.Size = new Vector2(400, 70);
        root.AddChild(title);

        var sub = MakeLabel(Data.Subtitle, 22, ParseHex(paper.InkSoft));
        sub.Position = new Vector2(122, 150);
        sub.Size = new Vector2(900, 36);
        root.AddChild(sub);

        float[] tilts = { -4.2f, 3.1f, -2.6f, 3.8f };
        Vector2[] origins =
        {
            new(150, 210),
            new(620, 198),
            new(168, 620),
            new(638, 608),
        };
        for (int i = 0; i < 4; i++)
        {
            var polaroid = MakePolaroid(i, tilts[i], interactive: false);
            polaroid.Scale = new Vector2(1.18f, 1.18f);
            polaroid.Position = origins[i];
            root.AddChild(polaroid);
        }

        var stamp = MakeStampBadge(CurrentStamp(), paper, 150);
        stamp.Position = new Vector2(1180, 120);
        root.AddChild(stamp);

        var caption = MakeLabel(CurrentCaption(), 32, ParseHex(paper.Ink));
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        caption.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        caption.Position = new Vector2(180, 1088);
        caption.Size = new Vector2(1240, 56);
        root.AddChild(caption);
        return root;
    }

    private async void ShowToast(string text)
    {
        if (toastLabel == null)
            return;
        toastLabel.Text = text;
        toastLabel.Visible = true;
        toastLabel.Modulate = new Color(1, 1, 1, 0);
        var tween = CreateTween();
        tween.TweenProperty(toastLabel, "modulate:a", 1f, 0.16);
        await ToSignal(GetTree().CreateTimer(2.8), SceneTreeTimer.SignalName.Timeout);
        if (!IsInstanceValid(toastLabel))
            return;
        var fade = CreateTween();
        fade.TweenProperty(toastLabel, "modulate:a", 0f, 0.28);
        await ToSignal(fade, Tween.SignalName.Finished);
        if (IsInstanceValid(toastLabel))
            toastLabel.Visible = false;
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var lab = new Label { Text = text ?? "", MouseFilter = MouseFilterEnum.Ignore };
        lab.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        lab.AddThemeColorOverride("font_color", color);
        return lab;
    }

    public static List<PhoneData.PhotoEntry> UnlockedPhotos()
    {
        var list = new List<PhoneData.PhotoEntry>();
        MemoryAlbum.Backfill();
        foreach (var photo in PhoneData.Data.Album)
        {
            if (!MemoryAlbum.IsVisible(photo))
                continue;
            if (!MemoryAlbum.IsUnlocked(MemoryAlbum.PhotoId(photo)))
                continue;
            list.Add(photo);
        }
        return list;
    }

    public static PhoneData.PhotoEntry FindAlbumPhoto(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;
        foreach (var photo in PhoneData.Data.Album)
            if (MemoryAlbum.PhotoId(photo) == id)
                return photo;
        return null;
    }

    private static ScrapbookFile.PaperTheme FindPaper(string id)
    {
        foreach (var paper in Data.Papers)
            if (paper.Id == id)
                return paper;
        return null;
    }

    private static ScrapbookFile.StampDef FindStamp(string id)
    {
        foreach (var stamp in Data.Stamps)
            if (stamp.Id == id)
                return stamp;
        return null;
    }

    private static ScrapbookFile.CaptionDef FindCaption(string id)
    {
        foreach (var cap in Data.Captions)
            if (cap.Id == id)
                return cap;
        return null;
    }

    public static Color ParseHex(string hex)
    {
        if (string.IsNullOrEmpty(hex))
            return PaperUi.Paper;
        return new Color(hex);
    }

    public class ScrapbookFile
    {
        public string Title { get; set; } = "后来";
        public string Subtitle { get; set; } = "";
        public string EmptySlot { get; set; } = "还空着";
        public string EmptyAlbum { get; set; } = "";
        public string CustomPlaceholder { get; set; } = "写一句自己的话";
        public int CustomMaxLength { get; set; } = 28;
        public List<PaperTheme> Papers { get; set; } = new();
        public List<StampDef> Stamps { get; set; } = new();
        public List<CaptionDef> Captions { get; set; } = new();
        public DefaultsDef Defaults { get; set; } = new();

        public class PaperTheme
        {
            public string Id { get; set; } = "";
            public string Name { get; set; } = "";
            public string Paper { get; set; } = "#F6EBD4";
            public string PaperDeep { get; set; } = "#EBD9B8";
            public string Ink { get; set; } = "#3D2918";
            public string InkSoft { get; set; } = "#6A4E34";
            public string Tape { get; set; } = "#F3E2B8";
            public string Polaroid { get; set; } = "#FFFAF2";
            public string Stamp { get; set; } = "#B85A3A";
        }

        public class StampDef
        {
            public string Id { get; set; } = "";
            public string Name { get; set; } = "";
            public string Glyph { get; set; } = "";
            public string Hint { get; set; } = "";
        }

        public class CaptionDef
        {
            public string Id { get; set; } = "";
            public string Text { get; set; } = "";
        }

        public class DefaultsDef
        {
            public string PaperId { get; set; } = "cream";
            public string StampId { get; set; } = "sunny";
            public string CaptionId { get; set; } = "later_sunny";
        }

        public static ScrapbookFile Fallback()
        {
            var file = new ScrapbookFile();
            file.Papers.Add(new PaperTheme { Id = "cream", Name = "暖奶油手账纸" });
            file.Stamps.Add(new StampDef { Id = "sunny", Name = "晴天邮戳", Glyph = "晴" });
            file.Captions.Add(new CaptionDef { Id = "later_sunny", Text = "后来，天气真的晴了。" });
            return file;
        }
    }
}

/// <summary>手账页存档。老档缺字段时回到默认纸、邮戳和题字。</summary>
public static class ScrapbookState
{
    private static ScrapbookSave current = Fresh();

    public class ScrapbookSave
    {
        public List<string> photoIds { get; set; } = new();
        public string paperId { get; set; } = "";
        public string stampId { get; set; } = "";
        public string captionId { get; set; } = "";
        public string customCaption { get; set; } = "";
    }

    public static void Reset() => current = Fresh();

    public static ScrapbookSave Export() => Clone(current);

    public static ScrapbookSave CurrentCopy() => Clone(current);

    public static void Import(ScrapbookSave data)
    {
        current = Fresh();
        if (data == null)
            return;
        current.paperId = string.IsNullOrEmpty(data.paperId) ? current.paperId : data.paperId;
        current.stampId = string.IsNullOrEmpty(data.stampId) ? current.stampId : data.stampId;
        current.captionId = string.IsNullOrEmpty(data.captionId) ? current.captionId : data.captionId;
        current.customCaption = data.customCaption ?? "";
        current.photoIds.Clear();
        foreach (var id in data.photoIds ?? new List<string>())
        {
            if (current.photoIds.Count >= 4)
                break;
            current.photoIds.Add(id ?? "");
        }
        while (current.photoIds.Count < 4)
            current.photoIds.Add("");
    }

    /// <summary>打开手账时，空槽按已解锁相册顺序补上，旧档也能直接看到一页。</summary>
    public static void EnsureDraftPhotos()
    {
        while (current.photoIds.Count < 4)
            current.photoIds.Add("");
        bool any = false;
        foreach (var id in current.photoIds)
            if (!string.IsNullOrEmpty(id))
                any = true;
        if (any)
            return;
        var photos = ScrapbookOverlay.UnlockedPhotos();
        for (int i = 0; i < 4 && i < photos.Count; i++)
            current.photoIds[i] = MemoryAlbum.PhotoId(photos[i]);
    }

    private static ScrapbookSave Fresh()
    {
        var d = ScrapbookOverlay.Data.Defaults ?? new ScrapbookOverlay.ScrapbookFile.DefaultsDef();
        return new ScrapbookSave
        {
            photoIds = new List<string> { "", "", "", "" },
            paperId = string.IsNullOrEmpty(d.PaperId) ? "cream" : d.PaperId,
            stampId = string.IsNullOrEmpty(d.StampId) ? "sunny" : d.StampId,
            captionId = string.IsNullOrEmpty(d.CaptionId) ? "later_sunny" : d.CaptionId,
            customCaption = "",
        };
    }

    private static ScrapbookSave Clone(ScrapbookSave src)
    {
        var copy = Fresh();
        if (src == null)
            return copy;
        copy.paperId = src.paperId ?? copy.paperId;
        copy.stampId = src.stampId ?? copy.stampId;
        copy.captionId = src.captionId ?? copy.captionId;
        copy.customCaption = src.customCaption ?? "";
        copy.photoIds = new List<string>();
        foreach (var id in src.photoIds ?? new List<string>())
            copy.photoIds.Add(id ?? "");
        while (copy.photoIds.Count < 4)
            copy.photoIds.Add("");
        if (copy.photoIds.Count > 4)
            copy.photoIds.RemoveRange(4, copy.photoIds.Count - 4);
        return copy;
    }
}

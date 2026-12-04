using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// CG 回顾画廊「回廊」：主菜单入口。
/// 玩到哪一章，哪一章的原画就点亮；没走到的只留一个名字和一句"还没走到"。
/// 数据在 data/text/gallery.json（tools/gallery_gen.py 从各章场景生成封面与文案）。
/// </summary>
public partial class GalleryPanel : Control
{
    public class GalleryEntry
    {
        public int Chapter { get; set; }
        public string Bg { get; set; } = "";
        public string Thumb { get; set; } = ""; // 卡片用小图；点开大图才加载 Bg 原图
        public string Caption { get; set; } = "";
        /// <summary>隐藏格的名字（填了就不用章名，如「罗曼蒂克的绿台面」）</summary>
        public string Name { get; set; } = "";
        /// <summary>隐藏格的解锁账：GameManager 里有这个选择记录才点亮（空 = 按章节进度）</summary>
        public string UnlockChoice { get; set; } = "";
        /// <summary>隐藏格没点亮时给的一句念想</summary>
        public string LockedText { get; set; } = "";
        /// <summary>题词：成长走到《开始听》之后，大图底下多这一行</summary>
        public string Epigraph { get; set; } = "";
    }

    public class GalleryFile
    {
        public List<GalleryEntry> Entries { get; set; } = new();
    }

    private static readonly Color Ink = new(0.25f, 0.17f, 0.10f);
    private static readonly Color InkFaint = new(0.45f, 0.34f, 0.22f, 0.9f);

    /// <summary>在 host 上打开画廊（全屏浮层，点右上角关闭）</summary>
    public static void Show(Control host)
    {
        var panel = new GalleryPanel { Name = "GalleryPanel" };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        host.AddChild(panel);
        panel.Build();
    }

    private void Build()
    {
        MouseFilter = MouseFilterEnum.Stop;

        var dim = new ColorRect { Color = new Color(0.08f, 0.06f, 0.05f, 0.97f) };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var top = new HBoxContainer();
        top.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        top.OffsetLeft = 48; top.OffsetRight = -48; top.OffsetTop = 28; top.OffsetBottom = 92;
        top.AddThemeConstantOverride("separation", 24);
        AddChild(top);

        var title = new Label { Text = DataStore.Text("gallery.title") };
        title.AddThemeFontSizeOverride("font_size", 36);
        title.AddThemeColorOverride("font_color", new Color(0.96f, 0.90f, 0.74f));
        top.AddChild(title);

        var hint = new Label
        {
            Text = DataStore.Text("gallery.hint"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        hint.AddThemeFontSizeOverride("font_size", 20);
        hint.AddThemeColorOverride("font_color", new Color(0.80f, 0.74f, 0.62f, 0.8f));
        top.AddChild(hint);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        top.AddChild(spacer);

        var close = new Button { Text = "✕", FocusMode = FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.PointingHand };
        close.AddThemeFontSizeOverride("font_size", 30);
        close.AddThemeColorOverride("font_color", new Color(0.96f, 0.90f, 0.74f));
        close.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        close.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        close.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        close.Pressed += QueueFree;
        top.AddChild(close);

        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        scroll.OffsetLeft = 48; scroll.OffsetRight = -48; scroll.OffsetTop = 108; scroll.OffsetBottom = -32;
        AddChild(scroll);

        var grid = new GridContainer { Columns = 3 };
        grid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        grid.AddThemeConstantOverride("h_separation", 22);
        grid.AddThemeConstantOverride("v_separation", 22);
        scroll.AddChild(grid);

        var file = DataStore.LoadJson<GalleryFile>("res://data/text/gallery.json") ?? new GalleryFile();
        int reached = GameManager.Instance?.FurthestChapter ?? 0;
        foreach (var entry in file.Entries)
        {
            // 隐藏格不看章节进度，看它自己的账（比如台球系列赛赢过没有）
            bool unlocked = !string.IsNullOrEmpty(entry.UnlockChoice)
                ? GameManager.Instance?.HasChoice(entry.UnlockChoice) == true
                : ChapterJump.IsUnlocked(entry.Chapter, reached);
            grid.AddChild(BuildCard(entry, unlocked));
        }
    }

    private static string EntryName(GalleryEntry entry) =>
        !string.IsNullOrEmpty(entry.Name) ? entry.Name : ChapterJump.DisplayName(entry.Chapter);

    private Control BuildCard(GalleryEntry entry, bool unlocked)
    {
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var sb = new StyleBoxFlat { BgColor = new Color(0.96f, 0.92f, 0.83f, 0.98f) };
        sb.SetCornerRadiusAll(10);
        card.AddThemeStyleboxOverride("panel", sb);

        var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 8);
        card.AddChild(vbox);

        // 封面：没走到就不加载原图，只给一块暗纸——眼睛也不能剧透
        var tex = new TextureRect
        {
            CustomMinimumSize = new Vector2(520, 292),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        string cardImg = !string.IsNullOrEmpty(entry.Thumb) ? entry.Thumb : entry.Bg;
        if (unlocked && !string.IsNullOrEmpty(cardImg) && ResourceLoader.Exists(cardImg))
            tex.Texture = GD.Load<Texture2D>(cardImg);
        else
            tex.Modulate = new Color(0.23f, 0.20f, 0.18f);
        vbox.AddChild(tex);

        var name = new Label
        {
            Text = EntryName(entry),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        name.AddThemeFontSizeOverride("font_size", 24);
        name.AddThemeColorOverride("font_color", Ink);
        vbox.AddChild(name);

        var caption = new Label
        {
            Text = unlocked ? entry.Caption
                : !string.IsNullOrEmpty(entry.LockedText) ? entry.LockedText
                : DataStore.Text("gallery.locked"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        caption.AddThemeFontSizeOverride("font_size", 19);
        caption.AddThemeColorOverride("font_color", InkFaint);
        vbox.AddChild(caption);

        if (unlocked && tex.Texture != null)
        {
            // 整卡可点：盖一层透明按钮，点开看大图
            var hit = new Button
            {
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            hit.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            hit.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
            hit.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            card.AddChild(hit);
            hit.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            var captured = entry;
            hit.Pressed += () => ShowBig(captured);
        }
        return card;
    }

    /// <summary>大图查看：原画铺满，文案压在底部，点任意处关</summary>
    private void ShowBig(GalleryEntry entry)
    {
        var layer = new Control { Name = "GalleryBig", MouseFilter = MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(layer);

        var bg = new ColorRect { Color = new Color(0, 0, 0, 0.92f), MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        layer.AddChild(bg);

        var tex = new TextureRect
        {
            Texture = GD.Load<Texture2D>(entry.Bg),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        tex.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        tex.OffsetLeft = 60; tex.OffsetRight = -60; tex.OffsetTop = 50; tex.OffsetBottom = -130;
        layer.AddChild(tex);

        // 题词是成长的回礼：走到《开始听》之后，每幅画底下多一行当时没说出口的话
        string captionText = $"{EntryName(entry)} —— {entry.Caption}";
        if (!string.IsNullOrEmpty(entry.Epigraph) && (GameManager.Instance?.GrowthStage ?? 0) >= 1)
            captionText += $"\n题词 · {entry.Epigraph}";
        var caption = new Label
        {
            Text = captionText,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        caption.AddThemeFontSizeOverride("font_size", 26);
        caption.AddThemeColorOverride("font_color", new Color(0.96f, 0.90f, 0.74f));
        caption.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        caption.OffsetTop = -104; caption.OffsetBottom = -48;
        layer.AddChild(caption);

        var hit = new Button { FocusMode = FocusModeEnum.None };
        hit.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        hit.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        hit.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        hit.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        layer.AddChild(hit);
        hit.Pressed += layer.QueueFree;
    }
}

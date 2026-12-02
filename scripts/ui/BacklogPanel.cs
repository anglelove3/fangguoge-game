using Godot;
using System.Collections.Generic;

/// <summary>
/// 对白回想（Backlog）：H 键打开，看这一路说过的话。
///
/// 数据由 DialogueManager 喂进来（说话人 + 正文，选择也会记一行），
/// 这里只负责摆：暗幕 + 纸卡 + 可滚列表。点任意处关闭（滚轮留给列表滚动）。
/// </summary>
public partial class BacklogPanel : Control
{
    private VBoxContainer list;
    private ScrollContainer scroll;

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

        scroll = new ScrollContainer { MouseFilter = MouseFilterEnum.Stop };
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        col.AddChild(scroll);

        list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(list);
    }

    /// <summary>用最新历史重建并打开（滚到底，从最近一句看起）</summary>
    public void Open(IReadOnlyList<(string Speaker, string Text)> history)
    {
        foreach (var child in list.GetChildren())
            child.QueueFree();

        if (history.Count == 0)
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

        foreach (var (speaker, text) in history)
        {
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

        Visible = true;
        Callable.From(() =>
        {
            if (IsInstanceValid(scroll))
                scroll.ScrollVertical = (int)scroll.GetVScrollBar().MaxValue;
        }).CallDeferred();
    }

    public void ClosePanel() => Visible = false;
}

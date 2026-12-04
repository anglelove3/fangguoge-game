using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 主菜单抽屉：把「玩法 / 回忆 / 档案」收进一层浮层，外面只留开始/继续/三抽屉/设置/退出。
/// </summary>
public static class MenuDrawer
{
    public class Entry
    {
        public string Text = "";
        public Action Action;
        public bool Enabled = true;
    }

    public static void Show(Control host, string title, string subtitle, List<Entry> entries)
    {
        if (host.GetNodeOrNull<Control>("MenuDrawerLayer") != null)
            return;

        var layer = new Control { Name = "MenuDrawerLayer", MouseFilter = Control.MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(layer);

        var dim = new ColorRect { Color = new Color(0.03f, 0.03f, 0.05f, 0.66f), MouseFilter = Control.MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
                layer.QueueFree();
        };

        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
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
        panel.OffsetLeft = -360; panel.OffsetRight = 360;
        panel.OffsetTop = -280; panel.OffsetBottom = 280;
        layer.AddChild(panel);

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        panel.AddChild(col);

        var titleL = new Label
        {
            Text = title,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        titleL.AddThemeFontSizeOverride("font_size", 28);
        titleL.AddThemeColorOverride("font_color", new Color(0.95f, 0.88f, 0.68f));
        col.AddChild(titleL);

        if (!string.IsNullOrEmpty(subtitle))
        {
            var sub = new Label
            {
                Text = subtitle,
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            sub.AddThemeFontSizeOverride("font_size", 18);
            sub.AddThemeColorOverride("font_color", new Color(0.60f, 0.62f, 0.68f, 0.9f));
            col.AddChild(sub);
        }

        var scroll = new ScrollContainer { MouseFilter = Control.MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(0, 360) };
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        col.AddChild(scroll);
        var list = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(list);

        foreach (var entry in entries)
        {
            var btn = new Button
            {
                Text = entry.Text,
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                Alignment = HorizontalAlignment.Left,
                Disabled = !entry.Enabled || entry.Action == null,
                CustomMinimumSize = new Vector2(0, 54),
            };
            btn.AddThemeFontSizeOverride("font_size", 22);
            btn.AddThemeColorOverride("font_color", new Color(0.88f, 0.86f, 0.80f));
            btn.AddThemeColorOverride("font_disabled_color", new Color(0.55f, 0.55f, 0.58f, 0.7f));
            var sb = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.05f) };
            sb.SetCornerRadiusAll(8);
            btn.AddThemeStyleboxOverride("normal", sb);
            btn.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = new Color(0.90f, 0.80f, 0.55f, 0.18f) });
            btn.AddThemeStyleboxOverride("pressed", sb);
            btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            if (entry.Enabled && entry.Action != null)
            {
                var act = entry.Action;
                btn.Pressed += () =>
                {
                    layer.QueueFree();
                    act();
                };
            }
            list.AddChild(btn);
        }

        var close = new Button
        {
            Text = "合上",
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        close.AddThemeFontSizeOverride("font_size", 20);
        close.AddThemeColorOverride("font_color", new Color(0.45f, 0.34f, 0.22f));
        var closeSb = new StyleBoxFlat { BgColor = new Color(0.93f, 0.88f, 0.74f) };
        closeSb.SetCornerRadiusAll(10);
        close.AddThemeStyleboxOverride("normal", closeSb);
        close.AddThemeStyleboxOverride("hover", closeSb);
        close.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        close.Pressed += () => layer.QueueFree();
        col.AddChild(close);
    }
}

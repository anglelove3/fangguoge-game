using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 主菜单抽屉：玩法 / 养成 / 生活 / 回忆 / 档案从左页底栏文字入口打开。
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
        // 立刻摘掉旧层（不要 QueueFree 守卫），否则「切 AI / 开残局簿」deferred 重开会被挡掉
        var existing = host.GetNodeOrNull<Control>("MenuDrawerLayer");
        if (existing != null)
        {
            host.RemoveChild(existing);
            existing.Free();
        }

        var layer = new Control { Name = "MenuDrawerLayer", MouseFilter = Control.MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(new EscDismiss());
        host.AddChild(layer);
        AudioManager.Instance?.PlayPaperTurn(-17f);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.66f }, MouseFilter = Control.MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
            {
                AudioManager.Instance?.PlayPaperTurn(-19f);
                layer.QueueFree();
            }
        };

        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", PaperUi.Drawer());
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
        titleL.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(28));
        titleL.AddThemeColorOverride("font_color", PaperUi.Ink);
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
            sub.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(18));
            sub.AddThemeColorOverride("font_color", PaperUi.Muted);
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
                Alignment = HorizontalAlignment.Left,
                Disabled = !entry.Enabled || entry.Action == null,
                CustomMinimumSize = new Vector2(0, 54),
            };
            PaperUi.StyleDrawerRow(btn, 22);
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

        var close = new Button { Text = "合上" };
        PaperUi.StylePrimaryButton(close, 20);
        close.Pressed += () =>
        {
            AudioManager.Instance?.PlayPaperTurn(-19f);
            layer.QueueFree();
        };
        col.AddChild(close);
    }
}

/// <summary>浮层按 Esc 关掉自己所在的那一层。</summary>
public partial class EscDismiss : Node
{
    public override void _UnhandledInput(InputEvent @event)
    {
        bool esc = @event.IsActionPressed("ui_cancel")
            || (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape);
        if (!esc)
            return;
        GetViewport().SetInputAsHandled();
        GetParent()?.QueueFree();
    }
}

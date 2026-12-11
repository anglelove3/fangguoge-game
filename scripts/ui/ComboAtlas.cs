using Godot;
using System.Collections.Generic;

/// <summary>
/// 连携图鉴：六对配方可翻。已解锁写名+效果，未解锁只留「桌上凑过才亮」。
/// Journey / 背包卡册详情共用入口。
/// </summary>
public static class ComboAtlas
{
    public static void Show(Control host, Control openColdHost = null)
    {
        if (host == null || host.GetNodeOrNull<Control>("ComboAtlasLayer") != null)
            return;

        var layer = new Control { Name = "ComboAtlasLayer", MouseFilter = Control.MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(new EscDismiss());
        host.AddChild(layer);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.66f }, MouseFilter = Control.MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
                layer.QueueFree();
        };

        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", PaperUi.Drawer());
        panel.AnchorLeft = 0.5f; panel.AnchorRight = 0.5f;
        panel.AnchorTop = 0.5f; panel.AnchorBottom = 0.5f;
        panel.OffsetLeft = -420; panel.OffsetRight = 420;
        panel.OffsetTop = -360; panel.OffsetBottom = 360;
        layer.AddChild(panel);

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        panel.AddChild(col);

        Label Make(string text, int size, Color color, bool center = false)
        {
            var l = new Label
            {
                Text = text,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            };
            l.AddThemeFontSizeOverride("font_size", size);
            l.AddThemeColorOverride("font_color", color);
            return l;
        }

        var gold = PaperUi.Accent;
        var ink = PaperUi.Ink;
        var locked = PaperUi.Muted;
        var gm = GameManager.Instance;
        var combos = ColdTable.ComboCatalog();
        var names = ColdTable.CardCatalog();
        string NameOf(string id)
        {
            foreach (var c in names)
                if (c.Id == id)
                    return c.Name;
            return id;
        }

        int lit = 0;
        foreach (var combo in combos)
        {
            string key = "ch18_combo_" + combo.A + "+" + combo.B;
            if (gm != null && gm.HasChoice(key))
                lit++;
        }

        col.AddChild(Make($"连携图鉴 · {lit} / {combos.Count}", 26, gold, true));
        col.AddChild(Make("两张对的牌同桌一波，味道才算入册。", 18, locked, true));

        var scroll = new ScrollContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(0, 420),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        col.AddChild(scroll);
        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(box);

        foreach (var combo in combos)
        {
            string key = "ch18_combo_" + combo.A + "+" + combo.B;
            bool open = gm != null && gm.HasChoice(key);
            var card = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var cardStyle = PaperUi.DrawerRow(open);
            cardStyle.ContentMarginLeft = 16;
            cardStyle.ContentMarginRight = 16;
            cardStyle.ContentMarginTop = 12;
            cardStyle.ContentMarginBottom = 12;
            card.AddThemeStyleboxOverride("panel", cardStyle);
            var inner = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            inner.AddThemeConstantOverride("separation", 4);
            card.AddChild(inner);
            if (open)
            {
                inner.AddChild(Make($"✓ 《{combo.Name}》", 20, gold));
                inner.AddChild(Make($"{NameOf(combo.A)} × {NameOf(combo.B)}", 17, ink));
                inner.AddChild(Make(combo.Text, 17, ink));
            }
            else
            {
                inner.AddChild(Make("· 还没亮的味道", 20, locked));
                inner.AddChild(Make("桌上凑过，才会写进这一格。", 17, locked));
            }
            box.AddChild(card);
        }

        var links = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        links.AddThemeConstantOverride("separation", 10);
        col.AddChild(links);
        Button Link(string text, System.Action act, bool primary)
        {
            var b = new Button { Text = text };
            if (primary)
                PaperUi.StylePrimaryButton(b, 20);
            else
                PaperUi.StyleGhostButton(b, 20);
            b.Pressed += () => { layer.QueueFree(); act(); };
            links.AddChild(b);
            return b;
        }

        Control coldHost = openColdHost ?? host;
        if (gm != null && gm.HasChoice("ch18_cold"))
            Link("再坐一桌", () => ColdPlay.LaunchFree(coldHost), true);
        Link("合上", () => { }, false);
    }
}

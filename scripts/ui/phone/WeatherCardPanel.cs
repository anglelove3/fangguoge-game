using Godot;
using System.Collections.Generic;

/// <summary>
/// 手机「天气」：当前章的日期季节、气温、一句天气短笺，以及今日关心。
/// 关心条可以回一句，回复写进存档；氛围开关也在这张卡上。
/// </summary>
public partial class WeatherCardPanel : PhoneAppPage
{
    private static readonly Color HeaderBg = new(0.36f, 0.50f, 0.60f);
    private static readonly Color PageBg = new(0.93f, 0.90f, 0.84f);
    private static readonly Color Ink = new(0.22f, 0.16f, 0.10f);
    private static readonly Color InkSoft = new(0.42f, 0.32f, 0.22f);
    private static readonly Color CardBg = new(0.97f, 0.94f, 0.88f, 0.96f);

    private VBoxContainer body;
    private WeatherGlyph glyph;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var bg = new ColorRect
        {
            Color = PageBg,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var ui = SeasonalWeatherData.Ui;
        var (_, box, _) = MakeHeader(HeaderBg);
        AddBackAndTitle(box, PhoneData.App("weather")?.Name ?? ui.AppName, Colors.White);

        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pad.OffsetTop = 112;
        pad.OffsetBottom = -16;
        pad.AddThemeConstantOverride("margin_left", 28);
        pad.AddThemeConstantOverride("margin_right", 28);
        AddChild(pad);

        var scroll = new ScrollContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        pad.AddChild(scroll);

        body = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        body.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(body);
    }

    public override void OnShown()
    {
        Rebuild();
    }

    private void Rebuild()
    {
        if (body == null)
            return;
        foreach (var child in body.GetChildren())
            child.QueueFree();

        var weather = SeasonalWeatherData.Current();
        var ui = SeasonalWeatherData.Ui;

        var hero = MakeCard();
        body.AddChild(hero);
        var heroCol = CardColumn(hero);

        var date = MakeLabel($"{weather.Date}  ·  {weather.Season}  ·  {weather.Place}", 22, InkSoft);
        heroCol.AddChild(date);

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 18);
        heroCol.AddChild(row);

        glyph = new WeatherGlyph { Preset = weather.Preset, MouseFilter = MouseFilterEnum.Ignore };
        glyph.CustomMinimumSize = new Vector2(78, 78);
        row.AddChild(glyph);

        var tempCol = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        tempCol.AddThemeConstantOverride("separation", 4);
        row.AddChild(tempCol);
        tempCol.AddChild(MakeLabel($"{weather.TempMin}{ui.TempUnit}  ~  {weather.TempMax}{ui.TempUnit}", 32, Ink));
        tempCol.AddChild(MakeLabel(weather.Weather, 24, InkSoft));

        var note = MakeLabel(weather.Note, 22, InkSoft);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        heroCol.AddChild(note);

        body.AddChild(MakeLabel(ui.CareTitle, 24, Ink));

        var cares = weather.Care ?? new List<SeasonalWeatherData.CareNote>();
        if (cares.Count == 0)
        {
            body.AddChild(MakeLabel(ui.EmptyCare, 20, InkSoft));
        }
        else
        {
            foreach (var care in cares)
                body.AddChild(BuildCareCard(care, ui));
        }

        body.AddChild(BuildAtmosphereToggle(ui));
    }

    private Control BuildCareCard(SeasonalWeatherData.CareNote care, SeasonalWeatherData.UiCopy ui)
    {
        var card = MakeCard();
        var col = CardColumn(card);
        col.AddChild(MakeLabel(care.From, 22, Ink));

        var text = MakeLabel(care.Text, 22, InkSoft);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(text);

        if (SeasonalWeatherData.HasReplied(care.Id))
        {
            string replied = SeasonalWeatherData.ReplyText(care.Id);
            var done = MakeLabel($"{ui.Replied}  ·  {replied}", 20, new Color(0.38f, 0.46f, 0.32f));
            done.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(done);
            return card;
        }

        col.AddChild(MakeLabel(ui.ReplyHint, 18, InkSoft));
        foreach (var reply in care.Replies ?? new List<string>())
        {
            if (string.IsNullOrEmpty(reply))
                continue;
            var btn = new Button
            {
                Text = reply,
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            btn.AddThemeFontSizeOverride("font_size", 20);
            btn.AddThemeColorOverride("font_color", Ink);
            var normal = PaperUi.Panel(new Color(0.94f, 0.88f, 0.76f), 12, 1, 0);
            var hover = PaperUi.Panel(new Color(0.97f, 0.91f, 0.78f), 12, 1, 0);
            btn.AddThemeStyleboxOverride("normal", normal);
            btn.AddThemeStyleboxOverride("hover", hover);
            btn.AddThemeStyleboxOverride("pressed", hover);
            string careId = care.Id;
            string replyText = reply;
            btn.Pressed += () =>
            {
                SeasonalWeatherData.RecordReply(careId, replyText);
                Rebuild();
            };
            col.AddChild(btn);
        }
        return card;
    }

    private Control BuildAtmosphereToggle(SeasonalWeatherData.UiCopy ui)
    {
        var card = MakeCard();
        var col = CardColumn(card);
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 12);
        col.AddChild(row);

        var label = MakeLabel(ui.Atmosphere, 22, Ink);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(label);

        var toggle = new CheckButton
        {
            Text = SeasonalWeatherData.AtmosphereOn ? ui.AtmosphereOn : ui.AtmosphereOff,
            ButtonPressed = SeasonalWeatherData.AtmosphereOn,
            MouseFilter = MouseFilterEnum.Stop,
        };
        toggle.AddThemeFontSizeOverride("font_size", 20);
        toggle.AddThemeColorOverride("font_color", InkSoft);
        toggle.Toggled += pressed =>
        {
            SeasonalWeatherData.SetAtmosphereOn(pressed);
            toggle.Text = pressed ? ui.AtmosphereOn : ui.AtmosphereOff;
        };
        row.AddChild(toggle);
        return card;
    }

    private static PanelContainer MakeCard()
    {
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        card.AddThemeStyleboxOverride("panel", PaperUi.Panel(CardBg, 16, 1, 6));
        card.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return card;
    }

    private static VBoxContainer CardColumn(PanelContainer card)
    {
        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.AddThemeConstantOverride("margin_left", 18);
        pad.AddThemeConstantOverride("margin_right", 18);
        pad.AddThemeConstantOverride("margin_top", 14);
        pad.AddThemeConstantOverride("margin_bottom", 14);
        card.AddChild(pad);
        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        pad.AddChild(col);
        return col;
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var label = new Label
        {
            Text = text ?? "",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}

/// <summary>天气卡上的小插画：按氛围预设程序绘制，不读外部贴图。</summary>
public partial class WeatherGlyph : Control
{
    public string Preset { get; set; } = "ClearDusk";

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 c = Size * 0.5f;
        switch (Preset)
        {
            case "LightRain":
                DrawCircle(c + new Vector2(0, -8), 22f, new Color(0.62f, 0.68f, 0.74f, 0.95f));
                DrawCircle(c + new Vector2(-16, -2), 14f, new Color(0.70f, 0.74f, 0.78f, 0.95f));
                DrawLine(c + new Vector2(-10, 18), c + new Vector2(-14, 30), new Color(0.42f, 0.52f, 0.62f), 2f);
                DrawLine(c + new Vector2(2, 18), c + new Vector2(-2, 30), new Color(0.42f, 0.52f, 0.62f), 2f);
                DrawLine(c + new Vector2(14, 18), c + new Vector2(10, 30), new Color(0.42f, 0.52f, 0.62f), 2f);
                break;
            case "SummerNight":
                DrawCircle(c, 20f, new Color(0.96f, 0.78f, 0.38f, 0.95f));
                DrawCircle(c + new Vector2(16, -10), 2.4f, new Color(0.98f, 0.88f, 0.52f));
                DrawCircle(c + new Vector2(-18, 12), 2.0f, new Color(0.98f, 0.88f, 0.52f));
                break;
            case "AutumnLeaves":
                DrawCircle(c, 18f, new Color(0.86f, 0.62f, 0.32f, 0.9f));
                DrawLeaf(c + new Vector2(16, 14), new Color(0.70f, 0.42f, 0.22f));
                break;
            case "WinterMist":
                DrawCircle(c + new Vector2(-8, 0), 16f, new Color(0.78f, 0.80f, 0.84f, 0.9f));
                DrawCircle(c + new Vector2(10, 4), 18f, new Color(0.70f, 0.74f, 0.78f, 0.9f));
                DrawCircle(c + new Vector2(0, -10), 12f, new Color(0.86f, 0.84f, 0.78f, 0.85f));
                break;
            default:
                DrawCircle(c, 20f, new Color(0.94f, 0.72f, 0.34f, 0.95f));
                DrawCircle(c + new Vector2(18, -14), 3f, new Color(0.96f, 0.84f, 0.52f, 0.7f));
                break;
        }
    }

    private void DrawLeaf(Vector2 center, Color color)
    {
        Vector2[] pts =
        {
            center + new Vector2(0, -10),
            center + new Vector2(8, 0),
            center + new Vector2(0, 10),
            center + new Vector2(-8, 0),
        };
        DrawColoredPolygon(pts, color);
    }
}

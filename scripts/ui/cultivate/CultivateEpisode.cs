using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

/// <summary>
/// 养成专场（现女压力 / 前女假满）：多页选择，数据在 episodes.json。
/// </summary>
public static class CultivateEpisodes
{
    public class ChoiceDef
    {
        [JsonPropertyName("text")] public string Text { get; set; } = "";
        [JsonPropertyName("jie")] public int Jie { get; set; }
        [JsonPropertyName("courage")] public int Courage { get; set; }
        [JsonPropertyName("social")] public int Social { get; set; }
        [JsonPropertyName("growth")] public int Growth { get; set; }
        [JsonPropertyName("exShort")] public int ExShort { get; set; }
        [JsonPropertyName("exLong")] public int ExLong { get; set; }
    }

    public class PageDef
    {
        [JsonPropertyName("body")] public string Body { get; set; } = "";
        [JsonPropertyName("choices")] public List<ChoiceDef> Choices { get; set; } = new();
    }

    public class EpisodeDef
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
        [JsonPropertyName("energy")] public int Energy { get; set; } = 2;
        [JsonPropertyName("line")] public string Line { get; set; } = "";
        [JsonPropertyName("requireFakeFull")] public bool RequireFakeFull { get; set; }
        [JsonPropertyName("pages")] public List<PageDef> Pages { get; set; } = new();
    }

    public class FileRoot
    {
        [JsonPropertyName("episodes")] public List<EpisodeDef> Episodes { get; set; } = new();
    }

    private static FileRoot cache;
    public static FileRoot Data =>
        cache ??= DataStore.LoadJson<FileRoot>("res://data/cultivate/episodes.json") ?? new FileRoot();

    public static EpisodeDef Get(string id) =>
        Data.Episodes?.Find(e => e.Id == id);

    public static void Play(Control host, string episodeId, Action onDone = null)
    {
        var ep = Get(episodeId);
        if (ep == null || host == null)
            return;
        var gm = GameManager.Instance;
        if (ep.RequireFakeFull && !Cultivate.CanFakeFull(gm))
        {
            DialogueManager.Instance?.ShowMetaToast(ep.Title,
                "假满条件未满（短账需高、长账需裂、故事过第 4 章）。仍可预览规则，正式收束建议条件够再进。");
        }
        if (!string.IsNullOrEmpty(ep.Line))
            Cultivate.NoteFocus(gm, ep.Line);
        if (!Cultivate.TrySpend(gm, ep.Energy, out string fail))
        {
            DialogueManager.Instance?.ShowMetaToast("精力不够", fail);
            return;
        }

        var layer = new Control { Name = "CultivateEpisodeLayer", MouseFilter = Control.MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(layer);
        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.75f } };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(dim);

        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", PaperUi.Panel(PaperUi.Paper, 14, 1, 8));
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        panel.OffsetLeft = -380;
        panel.OffsetRight = 380;
        panel.OffsetTop = -260;
        panel.OffsetBottom = 260;
        layer.AddChild(panel);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        panel.AddChild(UiKit.WrapMargin(col, 22, 18, 22, 18));

        int page = 0;
        int pageTotal = ep.Pages?.Count ?? 0;
        // B3：眉题 + 进度点，专场不像菜单点选
        var eyebrow = new Label
        {
            Text = string.IsNullOrEmpty(ep.Blurb) ? "专场 · 一页一拍" : ep.Blurb,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        eyebrow.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(15));
        eyebrow.AddThemeColorOverride("font_color", PaperUi.Muted);
        col.AddChild(eyebrow);
        var title = new Label { Text = ep.Title, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        title.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(22));
        title.AddThemeColorOverride("font_color", PaperUi.Ink);
        col.AddChild(title);
        var progress = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        progress.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(16));
        progress.AddThemeColorOverride("font_color", PaperUi.Accent);
        col.AddChild(progress);
        var body = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 100) };
        body.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(17));
        body.AddThemeColorOverride("font_color", PaperUi.InkSoft);
        col.AddChild(body);
        var choiceBox = new VBoxContainer();
        choiceBox.AddThemeConstantOverride("separation", 6);
        col.AddChild(choiceBox);

        void ApplyChoice(ChoiceDef ch)
        {
            if (ch.Jie != 0)
            {
                Cultivate.EnsureJieStage(gm);
                if (ch.Jie > 0 && gm.JieCultivateStage < 4)
                    gm.JieCultivateStage = Math.Min(4, gm.JieCultivateStage + 1);
            }
            if (ch.Courage != 0)
                gm.AddGrowth(Math.Max(0, ch.Courage));
            if (ch.Growth != 0)
                gm.AddGrowth(ch.Growth);
            if (ch.ExShort != 0 || ch.ExLong != 0)
                Cultivate.AddEx(gm, ch.ExShort, ch.ExLong);
            if (ch.Social != 0 && Cultivate.Data.SocialContacts is { Count: > 0 })
            {
                var c = Cultivate.Data.SocialContacts[0];
                gm.SetSocialAff(c.Id, Mathf.Clamp(gm.GetSocialAff(c.Id) + ch.Social, 0, 100));
            }
            Cultivate.EnsureJieStage(gm);
        }

        void ShowPage()
        {
            foreach (var c in choiceBox.GetChildren())
                (c as Node)?.QueueFree();
            if (ep.Pages == null || page >= ep.Pages.Count)
            {
                gm.MarkCultivateDone($"episode_{ep.Id}");
                if (ep.Id == "ep_ex_fakefull")
                    gm.RecordChoice("cultivate_fakefull_seen", 1);
                if (ep.Id == "ep_jie_pressure")
                    gm.RecordChoice("cultivate_jie_pressure_seen", 1);
                gm.SaveGame();
                layer.QueueFree();
                DialogueManager.Instance?.ShowMetaToast(ep.Title, "专场走完了。");
                onDone?.Invoke();
                return;
            }
            var p = ep.Pages[page];
            // ●●○ 式进度
            string dots = "";
            for (int d = 0; d < pageTotal; d++)
                dots += d == page ? "●" : (d < page ? "◉" : "○");
            progress.Text = pageTotal > 0 ? $"{dots}  ·  第 {page + 1} / {pageTotal} 拍" : "";
            body.Text = p.Body;
            if (p.Choices == null)
                return;
            for (int i = 0; i < p.Choices.Count; i++)
            {
                var ch = p.Choices[i];
                var btn = new Button { Text = ch.Text, CustomMinimumSize = new Vector2(0, 40) };
                PaperUi.StyleDrawerRow(btn, 16);
                btn.Pressed += () =>
                {
                    ApplyChoice(ch);
                    page++;
                    ShowPage();
                };
                choiceBox.AddChild(btn);
            }
        }

        var skip = new Button { Text = "先这样（中途离开也扣了精力）" };
        PaperUi.StyleGhostButton(skip, 15);
        skip.Pressed += () =>
        {
            layer.QueueFree();
            onDone?.Invoke();
        };
        col.AddChild(skip);
        ShowPage();
    }
}

using Godot;
using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// 合订手账：把旅行节奏 / 对牌 / 手账页 / 同框停顿收成一本可翻的关系记忆。
/// </summary>
public partial class TravelScrapbook : Control
{
    public event Action Finished;

    private int page;
    private Label title;
    private Label body;
    private Label pageLabel;
    private PanelContainer paper;
    private readonly List<(string Title, string Body)> pages = new();

    public static bool HasAnyPage(GameManager gm)
    {
        if (gm == null)
            return false;
        if (TravelGesturePanel.GetPaceMode(gm) >= 0 || gm.HasChoice("travel_pace_mode"))
            return true;
        for (int ch = 19; ch <= 21; ch++)
        {
            if (gm.HasChoice($"travel_pace_{ch}")
                || gm.HasChoice($"travel_cards_{ch}")
                || gm.HasChoice($"travel_journal_{ch}")
                || gm.GetChoice($"shared_pause_{ch}") == 1)
                return true;
        }
        return gm.HasItem("train_tickets") || gm.HasItem("ganjiang_photo") || gm.HasItem("shell_pair");
    }

    public static void Open(Control host, Action onFinished = null, bool markRead = true)
    {
        var panel = new TravelScrapbook { Name = "TravelScrapbook" };
        if (onFinished != null)
            panel.Finished += onFinished;
        host.AddChild(panel);
        panel.Build(markRead);
    }

    private void Build(bool markRead)
    {
        ZIndex = 315;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        DialogueManager.Instance?.SetUiSuppressed(true);
        DialogueManager.Instance?.SetCornerHudHidden(true);

        CollectPages();
        if (pages.Count == 0)
        {
            pages.Add(("合订手账", "路上的页还空着。走完一程，再回来翻。"));
        }

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.70f }, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        paper = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        paper.OffsetLeft = -480;
        paper.OffsetRight = 480;
        paper.OffsetTop = -300;
        paper.OffsetBottom = 300;
        ApplyPagePaper(cover: true);
        AddChild(paper);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        paper.AddChild(col);

        col.AddChild(PaperUi.MakePlayEyebrow("纸笺局 · 合订"));
        title = MakeLabel("", 28, PaperUi.Ink);
        body = MakeLabel("", 21, PaperUi.InkSoft);
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.CustomMinimumSize = new Vector2(0, 220);
        pageLabel = MakeLabel("", 17, PaperUi.Muted);
        col.AddChild(title);
        col.AddChild(body);
        col.AddChild(pageLabel);

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 16);
        col.AddChild(row);

        var prev = new Button { Text = "上一页" };
        var next = new Button { Text = "下一页" };
        var close = new Button { Text = "收好" };
        PaperUi.StyleGhostButton(prev, 18);
        PaperUi.StyleGhostButton(next, 18);
        PaperUi.StylePrimaryButton(close, 18);
        prev.Pressed += () => TurnPage(-1);
        next.Pressed += () => TurnPage(1);
        close.Pressed += Close;
        row.AddChild(prev);
        row.AddChild(next);
        row.AddChild(close);

        ShowPage(animate: false);

        if (markRead)
        {
            var gm = GameManager.Instance;
            gm?.RecordChoice("travel_scrapbook_opened", 1);
            gm?.RecordChoice("he_note_scrapbook", 1);
        }
    }

    private void CollectPages()
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return;

        pages.Add(("合订手账 · 封面", "南昌、赣江、潮水。三程路收成一本。\n翻完，才算真的到过。"));

        int pace = TravelGesturePanel.GetPaceMode(gm);
        if (pace < 0 && gm.HasChoice("travel_pace_mode"))
            pace = gm.GetChoice("travel_pace_mode");
        if (pace >= 0)
            pages.Add(("这一路的节奏", TravelGesturePanel.PaceSummary(pace)));

        // 三程节奏账：合订里一眼能对上「慢 / 顾着她 / 玩」
        var paceLedger = new StringBuilder();
        for (int ch = 19; ch <= 21; ch++)
        {
            string leg = ch switch { 19 => "南昌", 20 => "赣江", _ => "潮水" };
            string line = TravelGesturePanel.PaceSummary(gm.GetChoice($"travel_pace_{ch}"));
            if (!string.IsNullOrEmpty(line))
                paceLedger.AppendLine($"· {leg}：{line}");
        }
        if (paceLedger.Length > 0)
            pages.Add(("三程节奏账", "纸笺局记下的拍子，不刷好感，只记你们怎么走。\n" + paceLedger.ToString().Trim()));

        for (int ch = 19; ch <= 21; ch++)
        {
            string name = ch switch { 19 => "去南昌", 20 => "赣江的夜", _ => "潮水" };
            var sb = new StringBuilder();
            int p = gm.GetChoice($"travel_pace_{ch}");
            if (p >= 0)
                sb.AppendLine(TravelGesturePanel.PaceSummary(p));
            if (gm.HasChoice($"travel_cards_{ch}"))
            {
                int matched = gm.GetChoice($"travel_cards_{ch}");
                sb.AppendLine(matched >= 2
                    ? "行程牌：她点了头。那一晚不用再证明什么。"
                    : matched > 0
                        ? "行程牌：有几轮接住了，有几轮只是慢慢走。"
                        : "行程牌：先收着。路还是要走的。");
            }
            if (gm.HasChoice($"travel_journal_{ch}"))
                sb.AppendLine("手账页：那一晚，纸角被风压过。");
            if (gm.GetChoice($"shared_pause_{ch}") == 1)
                sb.AppendLine("同框：有一拍，谁也没说话。");
            if (sb.Length > 0)
                pages.Add(($"第 {ch - 18} 程 · {name}", sb.ToString().Trim()));
        }

        var keeps = new List<string>();
        if (gm.HasItem("train_tickets"))
            keeps.Add("车票还带着折痕。");
        if (gm.HasItem("ganjiang_photo"))
            keeps.Add("赣江那张夜照片，灯有一点晃。");
        if (gm.HasItem("shell_pair"))
            keeps.Add("一对贝壳，还带一点潮声。");
        if (keeps.Count > 0)
            pages.Add(("带回来的东西", string.Join("\n", keeps)));

        pages.Add(("封底", "路走完了。手账合上，桌上还是两个人。"));
    }

    private void TurnPage(int delta)
    {
        int next = Mathf.Clamp(page + delta, 0, pages.Count - 1);
        if (next == page)
            return;
        page = next;
        ShowPage(animate: true);
    }

    private void ApplyPagePaper(bool cover)
    {
        if (paper == null)
            return;
        // C4：封面更乳白厚重，内页略暖、阴影轻一点
        var style = PaperUi.TravelNote(cover ? 18 : 14);
        style.BgColor = cover
            ? new Color(0.978f, 0.948f, 0.88f, 0.995f)
            : new Color(0.965f, 0.935f, 0.86f, 0.99f);
        style.ContentMarginLeft = 32;
        style.ContentMarginRight = 32;
        style.ContentMarginTop = 24;
        style.ContentMarginBottom = 24;
        style.ShadowSize = cover ? 18 : 12;
        style.ShadowOffset = cover ? new Vector2(0, 7) : new Vector2(0, 4);
        paper.AddThemeStyleboxOverride("panel", style);
    }

    private void ShowPage(bool animate = true)
    {
        page = Mathf.Clamp(page, 0, pages.Count - 1);
        bool cover = page == 0 || page == pages.Count - 1;
        ApplyPagePaper(cover);
        title.Text = pages[page].Title;
        body.Text = pages[page].Body;
        pageLabel.Text = $"{page + 1} / {pages.Count}";

        if (!animate || GameSettings.Instance?.ReduceMotion == true || paper == null)
            return;
        paper.PivotOffset = paper.Size * 0.5f;
        paper.RotationDegrees = cover ? -1.2f : 1.6f;
        paper.Modulate = new Color(1, 1, 1, 0.82f);
        var tw = CreateTween().SetParallel(true);
        tw.TweenProperty(paper, "rotation_degrees", 0f, 0.28f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(paper, "modulate:a", 1f, 0.22f);
    }

    private bool closing;

    private void Close()
    {
        if (closing)
            return;
        closing = true;
        var tw = CreateTween();
        tw.TweenProperty(this, "modulate:a", 0f, 0.34f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tw.TweenCallback(Callable.From(() =>
        {
            DialogueManager.Instance?.SetCornerHudHidden(false);
            DialogueManager.Instance?.SetUiSuppressed(false);
            Finished?.Invoke();
            QueueFree();
        }));
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }
}

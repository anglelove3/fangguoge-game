using Godot;
using System.Collections.Generic;

/// <summary>
/// 元系统提示浮层（成就解锁 / 抉择重写共用）
///
/// 挂在 DialogueManager（常驻 CanvasLayer）下面：右上角滑入一张小纸卡，
/// 停 2.8 秒再滑走；多条排队播，不抢对白、不吃点击。
/// </summary>
public partial class AchievementToast : Control
{
    private readonly Queue<(string Title, string Body)> queue = new();
    private bool showing;
    private ulong holdUntilMsec;
    private PanelContainer card;
    private Label titleLabel, bodyLabel;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        card = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.12f, 0.10f, 0.08f, 0.92f),
            BorderColor = new Color(0.90f, 0.80f, 0.55f, 0.65f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            ContentMarginLeft = 20, ContentMarginRight = 20,
            ContentMarginTop = 12, ContentMarginBottom = 12,
        };
        style.SetCornerRadiusAll(12);
        card.AddThemeStyleboxOverride("panel", style);
        card.AnchorLeft = 1f; card.AnchorRight = 1f;
        card.AnchorTop = 0f; card.AnchorBottom = 0f;
        card.OffsetLeft = -400; card.OffsetRight = -24;
        card.OffsetTop = 24; card.OffsetBottom = 108;
        AddChild(card);

        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 2);
        card.AddChild(box);

        titleLabel = new Label { MouseFilter = MouseFilterEnum.Ignore };
        titleLabel.AddThemeFontSizeOverride("font_size", 22);
        titleLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.85f, 0.60f));
        box.AddChild(titleLabel);

        bodyLabel = new Label { MouseFilter = MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        bodyLabel.AddThemeFontSizeOverride("font_size", 19);
        bodyLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.90f, 0.84f));
        box.AddChild(bodyLabel);
    }

    /// <summary>章切 / 重锤对白期间：新入队的纸卡等到 hold 结束再滑入。</summary>
    public void HoldFor(float seconds)
    {
        if (seconds <= 0f)
            return;
        ulong until = Time.GetTicksMsec() + (ulong)(seconds * 1000f);
        if (until > holdUntilMsec)
            holdUntilMsec = until;
    }

    /// <summary>排队显示一条提示</summary>
    public void Show(string title, string body)
    {
        queue.Enqueue((title, body));
        if (!showing)
            ShowNext();
    }

    private async void ShowNext()
    {
        if (queue.Count == 0)
        {
            showing = false;
            return;
        }
        showing = true;
        while (IsInsideTree() && Time.GetTicksMsec() < holdUntilMsec)
            await ToSignal(GetTree().CreateTimer(0.12), SceneTreeTimer.SignalName.Timeout);
        if (!IsInsideTree())
            return;
        if (queue.Count == 0)
        {
            showing = false;
            return;
        }
        var (title, body) = queue.Dequeue();
        titleLabel.Text = title;
        bodyLabel.Text = body;
        card.Visible = true;
        card.Modulate = new Color(1, 1, 1, 0);
        card.OffsetLeft = -360; card.OffsetRight = 16;

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(card, "modulate:a", 1f, 0.3);
        tween.TweenProperty(card, "offset_left", -400f, 0.35).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(card, "offset_right", -24f, 0.35).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.Chain().TweenInterval(2.8);
        tween.TweenProperty(card, "modulate:a", 0f, 0.4);
        tween.TweenCallback(Callable.From(() =>
        {
            card.Visible = false;
            ShowNext();
        }));
        await ToSignal(tween, Tween.SignalName.Finished);
    }
}

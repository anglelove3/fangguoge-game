using Godot;

/// <summary>
/// 选择后的软反馈：不飘「好感+3」，只让画面轻轻跳一下心跳/灯色。
/// 受 GameSettings.SoftFeedback 与 ReduceMotion 共同约束。
/// </summary>
public static class SoftFeedbackFx
{
    public static void Play(Node host, int affectionDelta, int courageDelta)
    {
        if (host == null || !GodotObject.IsInstanceValid(host))
            return;
        if (GameSettings.Instance?.SoftFeedback != true)
            return;
        if (GameSettings.Instance?.ReduceMotion == true)
            return;
        if (affectionDelta == 0 && courageDelta == 0)
            return;

        // 勇气偏金暖，好感偏柔粉；两边都有就偏琥珀
        Color tint = affectionDelta != 0 && courageDelta != 0
            ? new Color(0.98f, 0.82f, 0.55f, 0.22f)
            : courageDelta > 0 ? new Color(0.95f, 0.78f, 0.35f, 0.20f)
            : courageDelta < 0 ? new Color(0.45f, 0.50f, 0.62f, 0.18f)
            : affectionDelta > 0 ? new Color(0.92f, 0.55f, 0.62f, 0.18f)
            : new Color(0.55f, 0.58f, 0.65f, 0.16f);

        var flash = new ColorRect
        {
            Color = tint,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Name = "SoftFeedbackFlash",
        };
        flash.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        // 尽量挂到当前场景顶层
        var root = host.GetTree()?.CurrentScene;
        if (root is Control c)
            c.AddChild(flash);
        else
            host.AddChild(flash);

        var tween = flash.CreateTween();
        tween.TweenProperty(flash, "modulate:a", 0f, 0.55)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenCallback(Callable.From(flash.QueueFree));

        // 很轻的一声：像心跳，不抢对白
        AudioManager.Instance?.PlaySfx(AudioManager.SfxConfirmSoft, -22f, 0.04f, 0.85f);
    }
}

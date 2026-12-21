using Godot;
using System.Collections.Generic;

/// <summary>
/// 选择后的软反馈：不飘「好感+3」，用灯色 + 心口低语让选择有重量。
/// 受 GameSettings.SoftFeedback 约束；减弱动效时仍保留低语。
/// </summary>
public static class SoftFeedbackFx
{
    /// <summary>
    /// 选择回声摘要：从 demo_review 清单里挑已做过的，带「后来提起」与 PathTrail。
    /// 供「这一路」/ 养成面板展示——选择不沉底。
    /// </summary>
    public static List<(string Where, string Line)> RecentEchoLines(int max = 6)
    {
        var list = new List<(string, string)>();
        var gm = GameManager.Instance;
        var dm = DialogueManager.Instance;
        if (gm == null || max <= 0)
            return list;

        foreach (var item in DataStore.ReviewItems)
        {
            if (!gm.ChoiceHistory.TryGetValue(item.Choice, out int index) || index < 0)
                continue;
            string answer = dm != null
                ? dm.GetChoiceOptionText(item.Chapter, item.GroupId, index)
                : "";
            if (string.IsNullOrEmpty(answer))
                answer = "（已选）";
            if (LiveEvents.WouldEcho(item.Choice, index))
                answer += "（后来，她提起过）";
            if (dm != null)
            {
                var (aff, cou) = dm.GetChoiceOptionDeltas(item.Chapter, item.GroupId, index);
                string trail = PathTrail(aff, cou);
                if (!string.IsNullOrEmpty(trail))
                    answer += $"  {trail}";
            }
            list.Add((item.Where, answer));
            if (list.Count >= max)
                break;
        }
        return list;
    }

    public static void Play(Node host, int affectionDelta, int courageDelta)
    {
        if (host == null || !GodotObject.IsInstanceValid(host))
            return;
        if (GameSettings.Instance?.SoftFeedback != true)
            return;
        if (affectionDelta == 0 && courageDelta == 0)
            return;

        int weight = Mathf.Clamp(Mathf.Abs(affectionDelta) + Mathf.Abs(courageDelta), 1, 14);
        bool heavy = weight >= 6;
        float alpha = Mathf.Clamp(0.16f + weight * 0.02f, 0.16f, 0.38f);
        float duration = Mathf.Clamp(0.55f + weight * 0.04f, 0.55f, 1.15f);

        Color tint = affectionDelta != 0 && courageDelta != 0
            ? new Color(0.98f, 0.82f, 0.55f, alpha)
            : courageDelta > 0 ? new Color(0.95f, 0.78f, 0.35f, alpha)
            : courageDelta < 0 ? new Color(0.42f, 0.48f, 0.62f, alpha * 0.9f)
            : affectionDelta > 0 ? new Color(0.92f, 0.55f, 0.62f, alpha)
            : new Color(0.52f, 0.55f, 0.62f, alpha * 0.85f);

        bool calm = GameSettings.Instance?.ReduceMotion == true;
        if (!calm)
        {
            var flash = new ColorRect
            {
                Color = tint,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Name = "SoftFeedbackFlash",
            };
            flash.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            var root = host.GetTree()?.CurrentScene;
            if (root is Control c)
                c.AddChild(flash);
            else
                host.AddChild(flash);

            var tween = flash.CreateTween();
            tween.TweenProperty(flash, "modulate:a", 0f, duration)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
            tween.TweenCallback(Callable.From(flash.QueueFree));
        }

        string whisper = PickWhisper(affectionDelta, courageDelta, heavy);
        if (!string.IsNullOrEmpty(whisper))
            SpawnWhisper(host, whisper, calm ? 1.15f : duration + (heavy ? 0.7f : 0.45f), heavy);

        float sfxDb = Mathf.Lerp(-20f, -13f, (weight - 1) / 13f);
        float pitch = affectionDelta < 0 || courageDelta < 0 ? 0.76f : heavy ? 0.92f : 0.86f;
        AudioManager.Instance?.PlaySfx(AudioManager.SfxConfirmSoft, sfxDb, 0.04f, pitch);
    }

    /// <summary>无数值心声（骑行节点等）：只出一句低语。</summary>
    public static void PlayThought(Node host, string text)
    {
        if (host == null || !GodotObject.IsInstanceValid(host))
            return;
        if (string.IsNullOrEmpty(text))
            return;
        if (GameSettings.Instance?.SoftFeedback == false)
            return;
        SpawnWhisper(host, text, 1.4f, false);
        AudioManager.Instance?.PlaySfx(AudioManager.SfxConfirmSoft, -20f, 0.03f, 0.82f);
    }

    private static string PickWhisper(int aff, int cou, bool heavy)
    {
        if (aff > 0 && cou > 0)
            return heavy ? "那一刻，整个人都记在身上了。" : "那一刻，你记在身上了。";
        if (aff < 0 && cou < 0)
            return heavy ? "话和脚步，一起收回壳里。" : "有些话，先收进壳里。";
        if (aff > 0)
            return heavy || aff >= 5 ? "心口热了一下，好久才散。" : "心口轻轻一热。";
        if (aff < 0)
            return heavy ? "话到嘴边，又整段咽了回去。" : "话到嘴边，又咽回一点。";
        if (cou > 0)
            return heavy || cou >= 5 ? "肩背松开来，像终于敢往前迈。" : "肩背松了一寸。";
        if (cou < 0)
            return heavy ? "脚步沉了两拍，风都大了一点。" : "脚步沉了一拍。";
        return "";
    }

    private static void SpawnWhisper(Node host, string text, float life, bool heavy)
    {
        var tree = host.GetTree();
        if (tree?.CurrentScene == null)
            return;

        // 同屏只留一句，避免连选叠字
        if (tree.CurrentScene.GetNodeOrNull("SoftFeedbackWhisperHold") is Node old)
            old.QueueFree();

        var label = new Label
        {
            Text = text,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Name = "SoftFeedbackWhisper",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        label.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(heavy ? 24 : 22));
        label.AddThemeColorOverride("font_color", new Color(0.96f, 0.90f, 0.78f, 0.95f));
        label.AddThemeColorOverride("font_outline_color", new Color(0.18f, 0.14f, 0.10f, 0.6f));
        label.AddThemeConstantOverride("outline_size", heavy ? 5 : 4);
        label.CustomMinimumSize = new Vector2(560, 0);

        var holder = new CenterContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Name = "SoftFeedbackWhisperHold",
        };
        holder.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        holder.AnchorTop = 0.60f;
        holder.AnchorBottom = 0.78f;
        holder.AddChild(label);

        if (tree.CurrentScene is Node scene)
            scene.AddChild(holder);
        else
            host.AddChild(holder);

        label.Modulate = new Color(1, 1, 1, 0);
        var tw = holder.CreateTween();
        tw.TweenProperty(label, "modulate:a", 1f, 0.2f);
        tw.TweenInterval(Mathf.Max(0.55f, life * 0.62f));
        tw.TweenProperty(label, "modulate:a", 0f, 0.5f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tw.TweenCallback(Callable.From(holder.QueueFree));
    }

    /// <summary>无数字的「通向哪条后来」短标。微幅加减不标；异号不标，避免回顾指错方向。</summary>
    public static string PathTrail(int aff, int cou)
    {
        if (Mathf.Abs(aff) + Mathf.Abs(cou) < 3)
            return "";
        // 好感与勇气异号时，这一拍本身在拉扯，不替玩家宣称后来
        if (aff * cou < 0)
            return "";
        if (aff >= 3 && cou >= 2)
            return "→ 往《晴天》靠近";
        if (aff <= -3 || cou <= -3)
            return "→ 往《寄居蟹》靠近";
        if (aff >= 2 || cou >= 2)
            return "→ 往《南风》靠近";
        if (aff < 0 || cou < 0)
            return "→ 往《寄居蟹》靠近";
        return "";
    }
}

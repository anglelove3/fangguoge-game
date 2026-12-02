using Godot;

/// <summary>
/// 后日谈·旅行篇（二）：赣江的夜
///
/// 旅行的第二天才见真章：行程要不要赶、她脚磨破了先做什么。
/// 结构：清晨拌粉 → 行程三选 → 小摩擦 → 先做什么三选 → 赣江夜（合影）
///      → 回程把车票夹进书里 → 下一趟去哪三选 → 收尾接结算页。
/// </summary>
public partial class Ch20 : ChapterBase
{
    private const string ChapterId = "ch20";

    private TextureRect bgDay, bgNight, bgRoad;
    private bool finished;

    protected override void OnChapterReady()
    {
        GD.Print("旅行篇（二）：赣江的夜。");

        bgDay = GetNode<TextureRect>("Day");
        bgNight = GetNode<TextureRect>("Night");
        bgRoad = GetNode<TextureRect>("Road");

        UiSounds.WireAll(this);

        var tw = CreateTween();
        tw.SetParallel(true);
        if (titleLabel != null)
            tw.TweenProperty(titleLabel, "modulate:a", 0.0f, 1.8f);
        if (subtitleLabel != null)
            tw.TweenProperty(subtitleLabel, "modulate:a", 0.0f, 1.8f);
        tw.Chain().TweenCallback(Callable.From(StartDay));
    }

    private void SwapTo(TextureRect layer)
    {
        layer.Visible = true;
        layer.Modulate = new Color(1, 1, 1, 0);
        var tw = CreateTween();
        tw.TweenProperty(layer, "modulate:a", 1.0f, 1.2f);
    }

    private void StartDay()
    {
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, "morning", () =>
            dm.ShowChoice(ChapterId, "plan", OnPlanChosen));
    }

    private void OnPlanChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch20_plan_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"plan_{index}", () =>
        {
            SwapTo(bgDay);
            dm.PlaySequence(ChapterId, "friction", () =>
                dm.ShowChoice(ChapterId, "sorry", OnSorryChosen));
        });
    }

    private void OnSorryChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch20_sorry_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"sorry_{index}", () =>
        {
            SwapTo(bgNight);
            dm.PlaySequence(ChapterId, "night_river", () =>
            {
                var gm = GameManager.Instance;
                gm.RecordChoice("ch20_photo", 0);
                gm.AddItem("ganjiang_photo");
                SwapTo(bgRoad);
                dm.PlaySequence(ChapterId, "return", () =>
                    dm.ShowChoice(ChapterId, "next", OnNextChosen));
            });
        });
    }

    private void OnNextChosen(int index)
    {
        GameManager.Instance.RecordChoice($"ch20_next_{index}", index);
        var dm = DialogueManager.Instance;
        dm.PlaySequence(ChapterId, $"next_{index}", () =>
            dm.PlaySequence(ChapterId, "outro", FinishChapter));
    }

    private void FinishChapter()
    {
        if (finished)
            return;
        finished = true;
        GameManager.Instance.RecordRelationshipEvent("jie", "ch20_ganjiang");
        GoToNextChapter("res://scenes/chapters/ch21/ch21.tscn", 21);
    }
}

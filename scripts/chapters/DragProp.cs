using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 可拖拽的场景物品（第三轮：天平章的「往上压」交互）
///
/// 左右两幅画里的东西可以拿出来：他的泡面桶、书堆；她的咖啡杯、便利贴墙。
/// 按住拖起来（跟手、微放大、带影子），拖到天平附近松手——物品飞上托盘，
/// 天平往它那一侧沉下去，然后弹一段只属于这件东西的回忆。
///
/// 拖空了（离天平太远）：物品自己滑回原位，什么都没发生。
/// </summary>
public partial class DragProp : TextureRect
{
    /// <summary>落盘时回调（参数=自己，由章节处理倾斜/对白/移除）</summary>
    public Action<DragProp> Dropped;

    /// <summary>物品归属：true=他的（左半屏，压左盘）；false=她的（右半屏，压右盘）</summary>
    public bool BelongsToHim = true;

    /// <summary>落盘对白（每件物品专属）</summary>
    public List<DialogueLine> Lines = new();

    /// <summary>点一下、没拖走时说的话。拖上天平仍走落盘对白。</summary>
    public List<DialogueLine> TapLines = new();

    private bool dragging;
    private bool done;
    private bool lifted;
    private bool tapUsed;
    private Vector2 pressPos;
    private Vector2 dragOffset;
    private float homeLeft;
    private float homeTop;
    private Func<Vector2> panTarget; // 返回托盘屏幕坐标

    public void Setup(Func<Vector2> panTargetProvider)
    {
        panTarget = panTargetProvider;
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        ExpandMode = ExpandModeEnum.IgnoreSize;
        StretchMode = StretchModeEnum.Scale;
        homeLeft = Position.X;
        homeTop = Position.Y;
        // 第三轮反馈 4：默认几乎完全融进画面（alpha 0.0），鼠标扫过才浮现——
        // 玩家自己「摸」到这些能拿的东西，而不是被框提示
        Modulate = new Color(1f, 1f, 1f, 0f);
        MouseEntered += () => { if (!dragging && !done) Modulate = Colors.White; };
        MouseExited += () => { if (!dragging && !done) Modulate = new Color(1f, 1f, 1f, 0f); };
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (done)
            return;

        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.Pressed)
            {
                dragging = true;
                lifted = false;
                pressPos = GetGlobalMousePosition();
                dragOffset = pressPos - GlobalPosition;
            }
            else if (dragging)
            {
                dragging = false;
                if (!lifted)
                    PlayTap();
                else
                    TryDrop();
            }
        }
        else if (@event is InputEventMouseMotion mm && dragging)
        {
            if (!lifted && pressPos.DistanceTo(mm.GlobalPosition) < 8f)
                return;
            if (!lifted)
                Lift();
            var target = GetGlobalMousePosition() - dragOffset;
            Position = GetParent<Control>().GetGlobalTransform().AffineInverse() * target;
        }
    }

    private void Lift()
    {
        lifted = true;
        ZIndex = 30;
        var tw = CreateTween();
        tw.SetParallel(true);
        tw.TweenProperty(this, "scale", new Vector2(1.12f, 1.12f), 0.12);
        tw.TweenProperty(this, "modulate", new Color(1.05f, 1.02f, 0.96f), 0.12);
        AudioManager.Instance?.PlaySfx(AudioManager.SfxTick, -16f, 0.03f, 0.9f);
    }

    private void PlayTap()
    {
        var dm = DialogueManager.Instance;
        if (tapUsed || TapLines == null || TapLines.Count == 0 || dm == null || dm.IsBusy || dm.IsUiSuppressed)
            return;
        tapUsed = true;
        dm.PlayLines(TapLines);
    }

    private void TryDrop()
    {
        var target = panTarget?.Invoke() ?? Vector2.Zero;
        float dist = GlobalPosition.DistanceTo(target);
        if (dist < 220f)
        {
            // 落盘：飞向托盘、缩小、消失
            done = true;
            var tw = CreateTween();
            tw.SetParallel(true);
            tw.TweenProperty(this, "global_position", target, 0.32)
              .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
            tw.TweenProperty(this, "scale", new Vector2(0.25f, 0.25f), 0.32);
            tw.TweenProperty(this, "modulate:a", 0f, 0.32);
            tw.Chain().TweenCallback(Callable.From(() =>
            {
                Dropped?.Invoke(this);
                QueueFree();
            }));
        }
        else
        {
            // 拖空了：滑回原位
            var tw = CreateTween();
            tw.SetParallel(true);
            tw.TweenProperty(this, "position", new Vector2(homeLeft, homeTop), 0.35)
              .SetTrans(Tween.TransitionType.Sine);
            tw.TweenProperty(this, "scale", Vector2.One, 0.2);
            tw.TweenProperty(this, "modulate", Colors.White, 0.2);
            ZIndex = 0;
        }
    }
}

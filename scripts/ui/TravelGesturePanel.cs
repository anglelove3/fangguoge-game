using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 旅行篇共用的手势小页：十九章删攻略、二十章补包、二十一章在沙上留字。
/// 没有失败，也不改任何关系数值；「先这样」只记跳过，不会冒充动作已经做完。
/// </summary>
public partial class TravelGesturePanel : Control
{
    public event Action Finished;

    private int chapter;
    private bool closing;
    private bool holdingInput;
    private bool gestureSettled;
    private int pickedPace = -1;
    private HBoxContainer paceRow;
    private VBoxContainer column;
    private Label titleLabel;
    private Label bodyLabel;
    private Label statusLabel;
    private GestureCanvas canvas;
    private Button skipButton;

    private static readonly Color Ink = PaperUi.Ink;
    private static readonly Color Muted = PaperUi.Muted;

    public static TravelGesturePanel Open(Control host, int chapter, Action onFinished)
    {
        var panel = new TravelGesturePanel { chapter = chapter, Name = $"TravelGesture{chapter}" };
        if (onFinished != null)
            panel.Finished += onFinished;
        host.AddChild(panel);
        return panel;
    }

    public override void _Ready()
    {
        ZIndex = 300;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // 挡掉章内背包/热点：HUD 在 CanvasLayer 85，高于本面板，只能靠输入锁
        holdingInput = true;
        DialogueManager.Instance?.SetUiSuppressed(true);
        DialogueManager.Instance?.SetCornerHudHidden(true);
        BuildPaper();

        var gm = GameManager.Instance;
        bool gestureDone = gm?.GetChoice($"travel_gesture_{chapter}") == 1;
        bool gestureSkipped = gm?.HasChoice($"travel_gesture_skip_{chapter}") == true
            || gm?.GetChoice($"travel_gesture_{chapter}") == 0;
        bool paceDone = gm?.HasChoice($"travel_pace_{chapter}") == true;
        if ((gestureDone || gestureSkipped) && !paceDone)
            ShowPaceChoice();
        else
            ShowGesture();
    }

    private void BuildPaper()
    {
        var dim = new ColorRect
        {
            Color = PaperUi.Dim with { A = 0.72f },
            MouseFilter = MouseFilterEnum.Stop,
        };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var paper = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        paper.OffsetLeft = 54;
        paper.OffsetTop = 34;
        paper.OffsetRight = -54;
        paper.OffsetBottom = -34;
        // 手势页：铺满纸笺，圆角略小，边距更宽（与合订/对牌略有差异）
        var paperStyle = PaperUi.TravelNote(14);
        paperStyle.ContentMarginLeft = 46;
        paperStyle.ContentMarginRight = 46;
        paperStyle.ContentMarginTop = 28;
        paperStyle.ContentMarginBottom = 24;
        paperStyle.ShadowSize = 18;
        paper.AddThemeStyleboxOverride("panel", paperStyle);
        AddChild(paper);

        column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 10);
        paper.AddChild(column);

        column.AddChild(PaperUi.MakePlayEyebrow("纸笺局 · 路上"));
        titleLabel = MakeLabel("", 31, Ink, HorizontalAlignment.Center);
        titleLabel.AddThemeFontOverride("font", ChoicePanel.GetChoiceFont());
        column.AddChild(titleLabel);

        bodyLabel = MakeLabel("", 20, Muted, HorizontalAlignment.Center);
        column.AddChild(bodyLabel);

        statusLabel = MakeLabel("", 18, new Color(0.53f, 0.38f, 0.24f), HorizontalAlignment.Center);
        statusLabel.CustomMinimumSize = new Vector2(0, 30);
        column.AddChild(statusLabel);

        canvas = new GestureCanvas
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 460),
            MouseFilter = MouseFilterEnum.Stop,
        };
        canvas.Completed += CompleteGesture;
        canvas.ProgressText += text => statusLabel.Text = text;
        column.AddChild(canvas);

        paceRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        paceRow.AddThemeConstantOverride("separation", 16);
        string[] paceNames = { "慢慢走", "先照顾", "一起胡闹" };
        for (int i = 0; i < paceNames.Length; i++)
        {
            int pace = i;
            var paceButton = MakeSoftButton(paceNames[i]);
            paceButton.CustomMinimumSize = new Vector2(220, 52);
            paceButton.Pressed += () => PickPace(pace);
            paceRow.AddChild(paceButton);
        }
        column.AddChild(paceRow);

        skipButton = new Button { Text = "先这样", CustomMinimumSize = new Vector2(180, 46) };
        PaperUi.StyleGhostButton(skipButton, 18);
        skipButton.AddThemeFontOverride("font", ChoicePanel.GetChoiceFont());
        skipButton.Pressed += SkipGesture;
        var skipHold = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        skipHold.AddChild(skipButton);
        column.AddChild(skipHold);
    }

    private void ShowGesture()
    {
        titleLabel.Text = chapter switch
        {
            19 => "把攻略放轻一点",
            20 => "先照顾这个小口子",
            _ => "在潮水来前，留几个字",
        };
        bodyLabel.Text = chapter switch
        {
            19 => "点一下，或用手指划过那些挤得太满的安排。最后一行，可以留给到了以后。",
            20 => "把小布片拖到裂口上，轻轻按住一会儿。针脚不用很漂亮。",
            _ => "点过「慢慢走」，也可以一笔划过去。潮水会替你收尾。",
        };
        statusLabel.Text = chapter switch
        {
            19 => "一条一条来，不赶。",
            20 => "裂口不大，够补好。",
            _ => "沙很软，写歪了也算。",
        };
        canvas.Begin(chapter);
        canvas.Visible = true;
        skipButton.Visible = true;
        if (paceRow != null)
            paceRow.Visible = true;
        bodyLabel.Text += "\n下面三个注脚，选一个再收笔。手账可以不写。";
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (closing || gestureSettled)
            return;
        if (@event.IsActionPressed("ui_cancel")
            || (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape))
        {
            GetViewport().SetInputAsHandled();
            SkipGesture();
        }
    }

    private void PickPace(int pace)
    {
        if (closing)
            return;
        pickedPace = pace;
        if (paceRow != null)
        {
            for (int i = 0; i < paceRow.GetChildCount(); i++)
            {
                if (paceRow.GetChild(i) is Button button)
                    button.Modulate = i == pace ? new Color(1.08f, 0.96f, 0.78f) : Colors.White;
            }
        }
        TryCloseTravel();
    }

    private void CompleteGesture()
    {
        if (closing || gestureSettled || canvas == null || !canvas.Visible)
            return;
        gestureSettled = true;
        GameManager.Instance?.RecordChoice($"travel_gesture_{chapter}", 1);
        AudioManager.Instance?.PlaySfx(AudioManager.SfxConfirmSoft, -15f, 0.04f, 0.95f);
        string aside = chapter switch
        {
            19 => "攻略薄了一点。路上的风，比字更准。",
            20 => "针脚歪一点也没关系。她看见了。",
            _ => "潮水会带走字，带不走这一下。",
        };
        statusLabel.Text = aside;
        DialogueManager.Instance?.ShowMetaToast("手势 · 收好", aside);
        if (GameManager.Instance?.HasChoice($"travel_pace_{chapter}") == true)
        {
            CloseAfter(0.55f);
            return;
        }
        TryCloseTravel();
    }

    private void SkipGesture()
    {
        if (closing || gestureSettled || canvas == null || !canvas.Visible)
            return;
        gestureSettled = true;
        GameManager.Instance?.RecordChoice($"travel_gesture_skip_{chapter}", 1);
        AudioManager.Instance?.PlaySfx(AudioManager.SfxConfirmSoft, -17f, 0.04f, 0.92f);
        DialogueManager.Instance?.ShowMetaToast("先这样", "这一下先放这儿。不算做过。");
        if (GameManager.Instance?.HasChoice($"travel_pace_{chapter}") == true)
        {
            statusLabel.Text = "先放在这里。想做的时候，还能再回来。";
            CloseAfter(0.42f);
            return;
        }
        TryCloseTravel();
    }

    private void TryCloseTravel()
    {
        if (closing || !gestureSettled)
            return;
        if (pickedPace < 0)
        {
            canvas.Visible = false;
            skipButton.Visible = false;
            statusLabel.Text = "再点一个注脚：慢慢走、先照顾，或一起胡闹。";
            return;
        }
        var gm = GameManager.Instance;
        gm?.RecordChoice($"travel_pace_{chapter}", pickedPace);
        UpdateAggregate(gm);
        statusLabel.Text = pickedPace switch
        {
            0 => "那就慢一点。风景不会催。",
            1 => "先把人照顾好，路还在。",
            _ => "偶尔走歪一点，也算路。",
        };
        CloseAfter(0.42f);
    }

    private void ShowPaceChoice()
    {
        canvas.Visible = false;
        skipButton.Visible = false;
        titleLabel.Text = "这一程，想怎么走？";
        bodyLabel.Text = "不是约定，只是给这段路留一个小小的注脚。";
        statusLabel.Text = "";

        var paceBox = new VBoxContainer
        {
            Name = "PaceChoices",
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        paceBox.AddThemeConstantOverride("separation", 18);
        column.AddChild(paceBox);
        column.MoveChild(paceBox, column.GetChildCount() - 2);

        string[] names = { "慢慢走", "先照顾", "一起胡闹" };
        string[] notes =
        {
            "路不用一次走完",
            "先看看彼此累不累",
            "走岔了，也可以笑一会儿",
        };
        for (int i = 0; i < names.Length; i++)
        {
            int pace = i;
            var button = MakeSoftButton($"{names[i]}\n{notes[i]}");
            button.CustomMinimumSize = new Vector2(720, 92);
            button.AddThemeFontSizeOverride("font_size", 23);
            button.Pressed += () => ChoosePace(pace);
            paceBox.AddChild(button);
        }
    }

    private void ChoosePace(int pace)
    {
        if (closing)
            return;
        var gm = GameManager.Instance;
        gm?.RecordChoice($"travel_pace_{chapter}", pace);
        UpdateAggregate(gm);
        AudioManager.Instance?.PlaySfx(AudioManager.SfxConfirmSoft, -12f);

        var paceBox = column.GetNodeOrNull<Control>("PaceChoices");
        if (paceBox != null)
            paceBox.MouseFilter = MouseFilterEnum.Ignore;
        statusLabel.Text = pace switch
        {
            0 => "那就慢一点。风景不会催。",
            1 => "先把人照顾好，路还在。",
            _ => "偶尔走歪一点，也算路。",
        };

        CloseAfter(0.45f);
    }

    private void CloseAfter(float pause)
    {
        if (closing)
            return;
        closing = true;
        bool calm = GameSettings.Instance?.ReduceMotion == true;
        if (calm)
        {
            var snap = CreateTween();
            snap.TweenInterval(pause * 0.45f);
            snap.TweenCallback(Callable.From(() =>
            {
                ReleaseInputLock();
                Finished?.Invoke();
                QueueFree();
            }));
            return;
        }
        var tween = CreateTween();
        tween.TweenInterval(pause);
        tween.TweenProperty(this, "modulate:a", 0f, 0.36f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tween.TweenCallback(Callable.From(() =>
        {
            ReleaseInputLock();
            Finished?.Invoke();
            QueueFree();
        }));
    }

    private void ReleaseInputLock()
    {
        if (!holdingInput)
            return;
        holdingInput = false;
        DialogueManager.Instance?.SetCornerHudHidden(false);
        DialogueManager.Instance?.SetUiSuppressed(false);
    }

    public override void _ExitTree() => ReleaseInputLock();

    private static void UpdateAggregate(GameManager gm)
    {
        if (gm == null)
            return;
        int mode = GetPaceMode(gm);
        if (mode >= 0)
            gm.RecordChoice("travel_pace_mode", mode);
    }

    /// <summary>已走章节的多数节奏；平票时，听最后一程的。</summary>
    public static int GetPaceMode(GameManager gm, int throughChapter = 21)
    {
        if (gm == null)
            return -1;
        int[] counts = new int[3];
        int last = -1;
        for (int ch = 19; ch <= Mathf.Min(21, throughChapter); ch++)
        {
            int pace = gm.GetChoice($"travel_pace_{ch}");
            if (pace < 0 || pace > 2)
                continue;
            counts[pace]++;
            last = pace;
        }
        if (last < 0)
            return -1;
        int best = 0;
        for (int i = 1; i < counts.Length; i++)
            if (counts[i] > counts[best])
                best = i;
        int tied = 0;
        for (int i = 0; i < counts.Length; i++)
            if (counts[i] == counts[best])
                tied++;
        return tied > 1 ? last : best;
    }

    public static string PaceSummary(int pace) => pace switch
    {
        0 => "这一路，你们更像慢慢走的人。",
        1 => "这一路，你们总会先照顾彼此。",
        2 => "这一路，你们很会一起胡闹。",
        _ => "",
    };

    private static Label MakeLabel(string text, int size, Color color, HorizontalAlignment alignment)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = alignment,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static Button MakeSoftButton(string text)
    {
        var button = new Button { Text = text };
        PaperUi.StylePrimaryButton(button, 20);
        button.AddThemeFontOverride("font", ChoicePanel.GetChoiceFont());
        return button;
    }

    /// <summary>三个动作共用一张可绘制的纸；坐标都跟控件尺寸走，鼠标和触屏同路。</summary>
    private partial class GestureCanvas : Control
    {
        public event Action Completed;
        public event Action<string> ProgressText;

        private readonly List<Vector2> sandTrail = new();
        private readonly bool[] planGone = new bool[9];
        private readonly bool[] lettersTouched = new bool[3];
        private Font font;
        private int chapter;
        private int goneCount;
        private bool pointerDown;
        private bool done;
        private bool washing;
        private float washTime;
        private float mendProgress;
        private Vector2 pointer;
        private Vector2 clothPos;

        public void Begin(int value)
        {
            chapter = value;
            font = ChoicePanel.GetChoiceFont();
            MouseDefaultCursorShape = CursorShape.PointingHand;
            SetProcess(true);
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (done)
                return;
            if (chapter == 20 && pointerDown && pointer.DistanceTo(TearCenter()) < Mathf.Max(92f, Size.Y * 0.12f))
            {
                mendProgress = Mathf.Min(1f, mendProgress + (float)delta / 1.35f);
                clothPos = clothPos.Lerp(TearCenter(), Mathf.Min(1f, (float)delta * 7f));
                ProgressText?.Invoke(mendProgress < 0.45f ? "按住了。慢一点。" :
                    mendProgress < 0.9f ? "针脚正在合起来。" : "就差最后一点。");
                QueueRedraw();
                if (mendProgress >= 1f)
                    Finish("小口子补好了。看不太出，也不必看不出。");
            }
            if (chapter == 21 && washing)
            {
                washTime += (float)delta;
                QueueRedraw();
                if (washTime >= 1.85f)
                    Finish("潮水带走了大半，留下一点点心意。");
            }
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (done || washing)
                return;
            if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
            {
                pointerDown = mb.Pressed;
                pointer = mb.Position;
                if (mb.Pressed)
                    TouchAt(pointer);
                AcceptEvent();
            }
            else if (@event is InputEventMouseMotion mm && pointerDown)
            {
                pointer = mm.Position;
                TouchAt(pointer);
                AcceptEvent();
            }
            else if (@event is InputEventScreenTouch touch)
            {
                pointerDown = touch.Pressed;
                pointer = touch.Position;
                if (touch.Pressed)
                    TouchAt(pointer);
                AcceptEvent();
            }
            else if (@event is InputEventScreenDrag drag)
            {
                pointerDown = true;
                pointer = drag.Position;
                TouchAt(pointer);
                AcceptEvent();
            }
        }

        private void TouchAt(Vector2 pos)
        {
            if (chapter == 19)
            {
                for (int i = 0; i < planGone.Length; i++)
                {
                    // 最后一行「到了以后再决定」本来就是要留下的空白，不让它被误划掉。
                    if (i == planGone.Length - 1 || planGone[i] || !PlanRect(i).Grow(10).HasPoint(pos))
                        continue;
                    planGone[i] = true;
                    goneCount++;
                    ProgressText?.Invoke(goneCount < planGone.Length - 1
                        ? $"放下了 {goneCount} 条。纸上松了一点。"
                        : "最后一行，留给到了以后。");
                    AudioManager.Instance?.PlaySfx(AudioManager.SfxTick, -21f, 0.03f, 0.92f + goneCount * 0.025f);
                    QueueRedraw();
                    if (goneCount >= planGone.Length - 1)
                        Finish("攻略薄下来了。剩下的，到了再说。");
                }
            }
            else if (chapter == 20)
            {
                clothPos = pos;
                QueueRedraw();
            }
            else
            {
                if (sandTrail.Count == 0 || sandTrail[^1].DistanceTo(pos) > 5f)
                    sandTrail.Add(pos);
                while (sandTrail.Count > 150)
                    sandTrail.RemoveAt(0);
                for (int i = 0; i < lettersTouched.Length; i++)
                    if (!lettersTouched[i] && pos.DistanceTo(LetterCenter(i)) < Mathf.Max(70f, Size.Y * 0.09f))
                        lettersTouched[i] = true;
                int count = 0;
                foreach (bool touched in lettersTouched)
                    if (touched) count++;
                ProgressText?.Invoke(count < 3 ? $"沙上有了 {count} 个字印。" : "写好了。潮水正往这边来。");
                QueueRedraw();
                if (count == 3)
                {
                    washing = true;
                    pointerDown = false;
                }
            }
        }

        private void Finish(string text)
        {
            if (done)
                return;
            done = true;
            pointerDown = false;
            ProgressText?.Invoke(text);
            QueueRedraw();
            var tween = CreateTween();
            tween.TweenInterval(0.65f);
            tween.TweenCallback(Callable.From(() => Completed?.Invoke()));
        }

        public override void _Draw()
        {
            if (Size.X < 10 || Size.Y < 10)
                return;
            DrawStyleBox(MakeCanvasStyle(), new Rect2(6, 6, Size.X - 12, Size.Y - 12));
            if (chapter == 19)
                DrawPlan();
            else if (chapter == 20)
                DrawMending();
            else
                DrawSand();
        }

        private static StyleBoxFlat MakeCanvasStyle()
        {
            // 画布内纸与外框 TravelNote 同家族，略更亮一点
            var style = PaperUi.TravelNote(12);
            style.BgColor = new Color(0.985f, 0.96f, 0.89f);
            style.ShadowSize = 0;
            style.ContentMarginLeft = style.ContentMarginRight = 0;
            style.ContentMarginTop = style.ContentMarginBottom = 0;
            return style;
        }

        private Rect2 PlanRect(int i)
        {
            float w = Mathf.Min(820f, Size.X * 0.70f);
            float x = (Size.X - w) * 0.5f;
            float h = Mathf.Clamp(Size.Y * 0.075f, 38f, 56f);
            float gap = Mathf.Clamp(Size.Y * 0.012f, 5f, 10f);
            float total = planGone.Length * h + (planGone.Length - 1) * gap;
            float y = Mathf.Max(28f, (Size.Y - total) * 0.5f) + i * (h + gap);
            return new Rect2(x, y, w, h);
        }

        private void DrawPlan()
        {
            string[] lines =
            {
                "07:10　出站，十分钟内打到车",
                "07:35　拌粉店，排队不得超过十五分钟",
                "08:20　第一处打卡点",
                "09:05　第二处打卡点",
                "10:00　沿江步行，精确到三十分钟",
                "11:10　午饭，备选店三家",
                "13:00　拍照机位一到四",
                "16:40　必须赶到落日以前",
                "到了以后　再一起决定",
            };
            for (int i = 0; i < lines.Length; i++)
            {
                Rect2 r = PlanRect(i);
                bool last = i == lines.Length - 1;
                Color fill = last ? new Color(0.92f, 0.86f, 0.72f, 0.55f) : PaperUi.TravelPaper with { A = 0.88f };
                if (planGone[i])
                    fill.A = 0.12f;
                DrawStyleBox(CardStyle(fill), r);
                Color text = planGone[i] ? PaperUi.Muted with { A = 0.20f } : PaperUi.Ink with { A = last ? 0.82f : 0.95f };
                DrawString(font, new Vector2(r.Position.X + 24, r.Position.Y + r.Size.Y * 0.66f),
                    planGone[i] ? "　　　　　　" : lines[i], HorizontalAlignment.Left, r.Size.X - 48, 19, text);
                if (planGone[i])
                {
                    // C1：划掉痕迹更醒目
                    DrawLine(new Vector2(r.Position.X + 16, r.GetCenter().Y - 1),
                        new Vector2(r.End.X - 16, r.GetCenter().Y + 2),
                        new Color(0.58f, 0.34f, 0.20f, 0.72f), 5.5f, true);
                    DrawLine(new Vector2(r.Position.X + 20, r.GetCenter().Y + 4),
                        new Vector2(r.End.X - 22, r.GetCenter().Y + 7),
                        new Color(0.72f, 0.48f, 0.28f, 0.35f), 2.5f, true);
                }
            }
        }

        private Vector2 TearCenter() => new(Size.X * 0.58f, Size.Y * 0.48f);

        private void DrawMending()
        {
            Vector2 c = new(Size.X * 0.52f, Size.Y * 0.50f);
            float bw = Mathf.Min(Size.X * 0.48f, 600f);
            float bh = Mathf.Min(Size.Y * 0.58f, 410f);
            Rect2 bag = new(c.X - bw * 0.5f, c.Y - bh * 0.42f, bw, bh);
            DrawStyleBox(CardStyle(new Color(0.68f, 0.55f, 0.38f)), bag);
            DrawArc(new Vector2(c.X, bag.Position.Y + 10), bw * 0.25f, Mathf.Pi, Mathf.Tau, 40,
                new Color(0.36f, 0.26f, 0.18f), 11f, true);
            DrawLine(new Vector2(bag.Position.X + bw * 0.15f, bag.Position.Y + bh * 0.30f),
                new Vector2(bag.End.X - bw * 0.15f, bag.Position.Y + bh * 0.30f),
                new Color(0.42f, 0.31f, 0.21f, 0.7f), 4f, true);

            Vector2 tear = TearCenter();
            float open = 1f - mendProgress;
            DrawLine(tear + new Vector2(-25f * open, -44), tear + new Vector2(10f * open, -18),
                new Color(0.19f, 0.12f, 0.09f), 5f, true);
            DrawLine(tear + new Vector2(10f * open, -18), tear + new Vector2(-18f * open, 12),
                new Color(0.19f, 0.12f, 0.09f), 5f, true);
            DrawLine(tear + new Vector2(-18f * open, 12), tear + new Vector2(16f * open, 42),
                new Color(0.19f, 0.12f, 0.09f), 5f, true);
            int stitches = Mathf.FloorToInt(mendProgress * 7f);
            for (int i = 0; i < stitches; i++)
            {
                float y = tear.Y - 38 + i * 12f;
                DrawLine(new Vector2(tear.X - 16, y), new Vector2(tear.X + 16, y + 5),
                    new Color(0.96f, 0.82f, 0.52f, 0.95f), 4.5f, true);
            }

            if (clothPos == Vector2.Zero)
                clothPos = new Vector2(Size.X * 0.25f, Size.Y * 0.75f);
            Rect2 cloth = new(clothPos - new Vector2(58, 38), new Vector2(116, 76));
            DrawStyleBox(CardStyle(new Color(0.90f, 0.82f, 0.67f, 0.96f)), cloth);
            DrawLine(cloth.Position + new Vector2(12, 16), cloth.End - new Vector2(12, 16),
                new Color(0.58f, 0.39f, 0.25f, 0.4f), 2f, true);
            DrawString(font, cloth.Position + new Vector2(18, 49), "小布片",
                HorizontalAlignment.Center, cloth.Size.X - 36, 17, new Color(0.39f, 0.27f, 0.18f));
        }

        private Vector2 LetterCenter(int i)
        {
            float gap = Mathf.Min(230f, Size.X * 0.18f);
            return new Vector2(Size.X * 0.5f + (i - 1) * gap, Size.Y * 0.54f);
        }

        private void DrawSand()
        {
            float wash = washing ? Mathf.Clamp(washTime / 1.65f, 0f, 1f) : 0f;
            Color sand = new(0.87f, 0.76f, 0.57f);
            DrawRect(new Rect2(8, 8, Size.X - 16, Size.Y - 16), sand, true);
            for (int i = 0; i < 28; i++)
            {
                float x = 20 + (i * 83 % Mathf.Max(40f, Size.X - 40));
                float y = 24 + (i * 137 % Mathf.Max(40f, Size.Y - 48));
                DrawCircle(new Vector2(x, y), 1.3f + i % 3, new Color(0.49f, 0.36f, 0.22f, 0.12f));
            }
            string[] chars = { "慢", "慢", "走" };
            for (int i = 0; i < chars.Length; i++)
            {
                Vector2 c = LetterCenter(i);
                float alpha = washing ? Mathf.Max(0f, 1f - wash * (1.25f + i * 0.12f)) : 1f;
                Color ring = lettersTouched[i] ? new Color(0.42f, 0.29f, 0.17f, 0.68f * alpha)
                    : new Color(0.55f, 0.42f, 0.27f, 0.26f * alpha);
                DrawCircle(c, 66, new Color(0.96f, 0.88f, 0.68f, 0.22f * alpha));
                DrawArc(c, 66, 0, Mathf.Tau, 48, ring, lettersTouched[i] ? 4f : 2f, true);
                DrawString(font, c + new Vector2(-62, 22), chars[i], HorizontalAlignment.Center, 124, 54, ring);
            }
            for (int i = 1; i < sandTrail.Count; i++)
                DrawLine(sandTrail[i - 1], sandTrail[i],
                    new Color(0.36f, 0.24f, 0.14f, 0.78f * (1f - wash)), 7.5f, true);

            if (washing)
            {
                float tideY = Mathf.Lerp(Size.Y + 40, Size.Y * 0.24f, wash);
                DrawRect(new Rect2(8, tideY, Size.X - 16, Size.Y - tideY - 8),
                    new Color(0.66f, 0.80f, 0.82f, 0.72f), true);
                DrawLine(new Vector2(8, tideY), new Vector2(Size.X - 8, tideY),
                    new Color(0.94f, 0.96f, 0.90f, 0.82f), 8f, true);
                float heartA = Mathf.Clamp((wash - 0.62f) / 0.25f, 0f, 1f);
                if (heartA > 0)
                    DrawString(font, new Vector2(Size.X * 0.5f - 55, Size.Y * 0.52f + 24), "♡",
                        HorizontalAlignment.Center, 110, 64, new Color(0.43f, 0.28f, 0.18f, heartA));
            }
        }

        private static StyleBoxFlat CardStyle(Color color)
        {
            var style = new StyleBoxFlat
            {
                BgColor = color,
                BorderColor = new Color(0.50f, 0.36f, 0.22f, 0.35f),
            };
            style.SetCornerRadiusAll(10);
            style.SetBorderWidthAll(1);
            return style;
        }
    }
}

using Godot;
using System;
using System.Collections.Generic;

public enum BilliardMode { Story, Free, Goal, Puzzle, Series }
public enum BilliardAiTier { Casual, Skilled, Expert }

/// <summary>
/// 第九章：罗曼蒂克台球桌 —— 中式黑八一局（F30）
///
/// 拖杆瞄准（方向 + 力度 + 杆法）；花色分组；连杆续击；犯规自由球；
/// 清完己方花色再收黑八定胜负（抢打 / 同袋犯规判负）。无杆数上限。
/// 台词在 data/billiard/billiard.json；结果记 ch09_billiard。
/// </summary>
public partial class BilliardGame : Control
{
    // ==================== 球桌几何（1920x1080 设计坐标） ====================

    private static readonly Rect2 FrameRect = new(240, 96, 1440, 800);  // 木框外沿
    private const float Rail = 46f;                                      // 木边宽
    private static readonly Rect2 FeltRect = new(286, 142, 1348, 716);   // 台呢（球心活动区）

    private const float BallR = 15f;        // 球半径
    private const float PocketVisR = 34f;   // 袋口画出来的半径
    private const float PocketCapR = 26f;   // 球心进到这个圈里就算落袋

    // ==================== 物理参数 ====================

    private const float PhysStep = 1f / 240f;   // 定步长
    private const float Friction = 1.05f;       // 摩擦（指数衰减系数，每秒）
    private const float StopV = 7f;             // 低于这个速度就当停稳
    private const float CushionE = 0.72f;       // 库边弹性
    private const float BallE = 0.97f;          // 球球碰撞弹性
    private const float SpeedMin = 340f;        // 最小出杆速度
    private const float SpeedMax = 2000f;       // 满力出杆速度
    private const float MaxDrag = 300f;         // 拉满力度需要的像素
    private const float DeadDrag = 18f;         // 小于这个距离 = 取消，不出杆

    // ==================== 配色 ====================

    private static readonly Color ScrimCol = new(0.03f, 0.05f, 0.04f, 0.68f);
    private static readonly Color WoodCol = new(0.44f, 0.29f, 0.19f);
    private static readonly Color WoodEdge = new(0.24f, 0.15f, 0.09f);
    private static readonly Color FeltCol = new(0.34f, 0.53f, 0.31f);
    private static readonly Color FeltDark = new(0.10f, 0.09f, 0.08f);
    private static readonly Color WhiteBallCol = new(0.93f, 0.91f, 0.84f);
    private static readonly Color InkCol = new(0.14f, 0.12f, 0.10f);
    private static readonly Color AimCol = new(0.98f, 0.96f, 0.82f);
    private static readonly Color AimGhostCol = new(0.98f, 0.96f, 0.82f, 0.75f);
    private static readonly Color HerAimCol = new(0.96f, 0.70f, 0.34f);
    private static readonly Color UIDim = new(0.90f, 0.87f, 0.78f);

    private static readonly Color[] BallCols =
    {
        new(0.90f, 0.72f, 0.20f), // 1/9  黄
        new(0.25f, 0.45f, 0.82f), // 2/10 蓝
        new(0.82f, 0.24f, 0.22f), // 3/11 红
        new(0.55f, 0.30f, 0.75f), // 4/12 紫
        new(0.90f, 0.52f, 0.18f), // 5/13 橙
        new(0.16f, 0.62f, 0.58f), // 6/14 青
        new(0.72f, 0.38f, 0.16f), // 7/15 栗
        new(0.13f, 0.11f, 0.12f), // 8    黑八
    };

    /// <summary>花色分组（第二十二轮 F13）：0 = 实色（1-7），1 = 花条（9-15），-1 = 未定，8 = 黑八不走花色</summary>
    private static int SuitOf(int n)
    {
        if (n is >= 1 and <= 7) return 0;
        if (n is >= 9 and <= 15) return 1;
        return -1;
    }

    // ==================== 球 ====================

    private class Ball
    {
        public Vector2 Pos;
        public Vector2 Vel;
        public Color Col;
        public int Number;      // 0 = 白球
        public bool Pocketed;
    }

    private class PocketFx
    {
        public Vector2 Pos;
        public Color Col;
        public int Number;
        public float T;         // 0 → 1
    }

    private readonly List<Ball> balls = new();
    private readonly List<PocketFx> pocketFx = new();
    private Vector2[] pockets;

    // ==================== 流程状态 ====================

    private enum GState { Intro, Aim, Sim, Comment, HerThink, Outro, Placing }

    private GState gs = GState.Intro;
    private int myShots, herShots, myScore, herScore;
    private bool lastShooterMe;
    private bool turnIsMine = true;   // HUD 显示当前该谁打
    private bool shotScratch;
    private int shotPocketCount;
    private readonly List<int> shotPotted = new(); // 本杆进袋的彩球号（第二十二轮 F13 规则结算用）

    // ---- 花色分组（第二十二轮 F13：迷你八球）----
    private int mySuit = -1, herSuit = -1;   // -1 未定 / 0 实色 1-7 / 1 花条 9-15
    private bool freeBallMe, freeBallHer;    // 下一杆自由球（白球落袋 = 犯规的代价）
    private Vector2 lastMouse;               // 自由球摆放时白球跟着鼠标走
    private bool lastKeepTurn;               // 本杆是否连杆（进了自己花色且没犯规）
    private int stalemate;                   // 连续无进球杆数（防死循环保险）

    // 【第三轮反馈 11】杆法/力度 → 江洁不同的反应：
    // 记下玩家这一杆用了多大力、结果是什么，下一回合她的台词据此挑。
    private float lastPower;                 // 0~1
    private string lastPlayerResult = "";    // pot / miss / softMiss / hardMiss / scratch / wrong

    private readonly List<BilliardData.CommentLine> commentQueue = new();
    private Action afterComments;
    private bool commentActive;
    private float commentT;

    private readonly Dictionary<string, int> lastPick = new();
    private readonly RandomNumberGenerator rng = new();

    private float herThinkT;
    private Vector2 herAimDir = Vector2.Right;
    private bool herAimShow;

    private float flowT;
    private Action flowAction;

    // ==================== 瞄准/杆法 ====================

    private bool dragging;
    private bool spinDragging;
    private Vector2 dragFrom, dragNow;
    private Vector2 spinOff = Vector2.Zero;     // 单位圆内；x=右塞，y 负=高杆
    private float curFollow, curSide;           // 出杆时结算的杆法（高杆+ / 低杆−）
    private Vector2 curShotDir = Vector2.Right;

    // ==================== 物理积累 ====================

    private float physAcc;

    // 【第三轮 F-台球看门狗】Sim 态已经跑了多久。超过 SimTimeout 就强制停球结算，
    // 无论物理出什么幺蛾子都不会再把玩家锁在台面上。
    private float simElapsed;
    // 满力 2000px/s 的球按 1.05/s 衰减到 7px/s 约 5.4 秒，留足余量取 10 秒
    private const float SimTimeout = 10f;

    // ==================== 节点 ====================

    private BoardView board;
    private Label scoreLabel;
    private Label turnLabel;
    private Label suitLabel;
    private Label hintLabel;
    private Label spinLabel;
    private Control commentBar;
    private Label commentSpeaker;
    private Label commentText;
    private Tween barTween;

    private Button resignBtn;   // 认输（第三轮反馈：不想打完时能直接结算）
    private Button retryBtn;    // 残局失败后原题立即重开

    private bool opened;
    private bool closing;
    private bool suppressing;
    private bool aimHintShown;
    private BilliardData.Puzzle activePuzzle;

    public event Action Closed;

    /// <summary>明确区分剧情、自由、目标、残局与系列赛，避免菜单玩法写进剧情账。</summary>
    public BilliardMode Mode { get; set; } = BilliardMode.Story;
    public BilliardAiTier AiTier { get; set; } = BilliardAiTier.Casual;
    public string PuzzleId { get; set; } = "";
    public bool RetryRequested { get; private set; }

    /// <summary>旧调用兼容层；新代码应设置 Mode。</summary>
    public bool FreePlay
    {
        get => Mode == BilliardMode.Free;
        set
        {
            if (value) Mode = BilliardMode.Free;
            else if (Mode == BilliardMode.Free) Mode = BilliardMode.Story;
        }
    }

    /// <summary>本局结果（系列赛记分用）：-1 未结算 / 0 我赢 / 1 她赢 / 2 平局</summary>
    public int LastResult { get; private set; } = -1;

    // ==================== 生命周期 ====================

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        board = new BoardView { G = this, MouseFilter = MouseFilterEnum.Ignore };
        board.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(board);

        scoreLabel = MakeHudLabel(18, 60, 34, new Color(0.99f, 0.97f, 0.90f));
        scoreLabel.Name = "ScoreLabel";
        turnLabel = MakeHudLabel(62, 94, 22, UIDim);
        turnLabel.Name = "TurnLabel";
        suitLabel = MakeHudLabel(94, 124, 19, new Color(0.93f, 0.88f, 0.70f));
        suitLabel.Name = "SuitLabel";
        hintLabel = MakeHudLabel(892, 924, 20, new Color(0.93f, 0.88f, 0.70f));
        hintLabel.Name = "HintLabel";
        hintLabel.Visible = false;
        spinLabel = MakeHudLabel(0, 0, 20, UIDim);
        spinLabel.Name = "SpinLabel";
        spinLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        spinLabel.Position = new Vector2(1652 - 150, 918);
        spinLabel.Size = new Vector2(300, 28);
        spinLabel.HorizontalAlignment = HorizontalAlignment.Center;

        BuildCommentBar();
        BuildResignButton();
        BuildRetryButton();
        SetupTable();
    }

    /// <summary>
    /// 认输按钮：放在右下角"返回菜单"左边。
    /// 点一下直接按输结算，说完就离开台面，剧情照常往下走。
    /// </summary>
    private void BuildResignButton()
    {
        resignBtn = new Button
        {
            Name = "ResignButton",
            Text = "这局先这样",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        resignBtn.SetAnchorsPreset(LayoutPreset.BottomRight);
        resignBtn.OffsetLeft = -360; resignBtn.OffsetRight = -206;
        resignBtn.OffsetTop = -78; resignBtn.OffsetBottom = -38;
        resignBtn.AddThemeFontSizeOverride("font_size", 19);
        resignBtn.AddThemeColorOverride("font_color", new Color(0.99f, 0.96f, 0.88f, 0.92f));
        resignBtn.AddThemeColorOverride("font_hover_color", Colors.White);
        var normal = new StyleBoxFlat
        {
            BgColor = new Color(0.16f, 0.13f, 0.10f, 0.55f),
            BorderColor = new Color(0.85f, 0.72f, 0.45f, 0.35f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
        };
        normal.SetCornerRadiusAll(12);
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(0.24f, 0.19f, 0.13f, 0.75f);
        resignBtn.AddThemeStyleboxOverride("normal", normal);
        resignBtn.AddThemeStyleboxOverride("hover", hover);
        resignBtn.AddThemeStyleboxOverride("pressed", normal);
        resignBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        resignBtn.Pressed += OnResignPressed;
        AddChild(resignBtn);
    }

    private bool resigned;

    private void BuildRetryButton()
    {
        retryBtn = new Button
        {
            Name = "RetryButton",
            Text = "再试一次",
            Visible = false,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        retryBtn.SetAnchorsPreset(LayoutPreset.BottomRight);
        retryBtn.OffsetLeft = -194; retryBtn.OffsetRight = -38;
        retryBtn.OffsetTop = -78; retryBtn.OffsetBottom = -38;
        retryBtn.AddThemeFontSizeOverride("font_size", 19);
        retryBtn.AddThemeColorOverride("font_color", new Color(0.20f, 0.15f, 0.08f));
        var normal = new StyleBoxFlat { BgColor = new Color(0.93f, 0.82f, 0.55f) };
        normal.SetCornerRadiusAll(12);
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(1.0f, 0.90f, 0.66f);
        retryBtn.AddThemeStyleboxOverride("normal", normal);
        retryBtn.AddThemeStyleboxOverride("hover", hover);
        retryBtn.AddThemeStyleboxOverride("pressed", normal);
        retryBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        retryBtn.Pressed += OnRetryPressed;
        AddChild(retryBtn);
    }

    private void OnRetryPressed()
    {
        if (closing || Mode != BilliardMode.Puzzle || LastResult != 1)
            return;
        RetryRequested = true;
        Close();
    }

    private void OnResignPressed()
    {
        if (closing || resigned || gs == GState.Outro)
            return;
        ConfirmHost.Ask("confirm.resign_title", "confirm.resign_body", DoResign,
            okKey: "confirm.resign_yes", cancelKey: "confirm.resign_no");
    }

    /// <summary>认输（ConfirmHost 确认后）：记成这一局输掉，说完就关台面。</summary>
    private void DoResign()
    {
        if (closing || resigned || !GodotObject.IsInstanceValid(this))
            return;
        resigned = true;
        dragging = false;
        spinDragging = false;
        herAimShow = false;
        flowAction = null;
        if (resignBtn != null && GodotObject.IsInstanceValid(resignBtn))
            resignBtn.Visible = false;

        LastResult = Mode == BilliardMode.Puzzle ? -2 : 1;
        if (Mode == BilliardMode.Story)
            GameManager.Instance?.RecordChoice("ch09_billiard", 1);
        gs = GState.Comment;
        var resignLines = Mode == BilliardMode.Story
            ? BilliardData.Comments("story_resign")
            : BilliardData.Comments("resign");
        if (resignLines.Count == 0)
            resignLines = BilliardData.Comments("resign");
        ShowComments(resignLines, Close);
    }

    private Label MakeHudLabel(float top, float bottom, int fontSize, Color col)
    {
        var l = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        l.SetAnchorsPreset(LayoutPreset.TopWide);
        l.OffsetLeft = 0; l.OffsetRight = 0;
        l.OffsetTop = top; l.OffsetBottom = bottom;
        l.AddThemeFontSizeOverride("font_size", fontSize);
        l.AddThemeColorOverride("font_color", col);
        AddChild(l);
        return l;
    }

    private void BuildCommentBar()
    {
        commentBar = new Control { Name = "CommentBar", MouseFilter = MouseFilterEnum.Ignore };
        commentBar.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        commentBar.Position = new Vector2(520, 946);
        commentBar.Size = new Vector2(880, 96);
        AddChild(commentBar);

        var bg = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.08f, 0.82f),
            BorderColor = new Color(0.90f, 0.80f, 0.55f, 0.35f),
            BorderWidthTop = 1, BorderWidthBottom = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
        };
        style.SetCornerRadiusAll(16);
        style.ContentMarginLeft = 22;
        style.ContentMarginRight = 22;
        bg.AddThemeStyleboxOverride("panel", style);
        commentBar.AddChild(bg);

        commentSpeaker = new Label { MouseFilter = MouseFilterEnum.Ignore };
        commentSpeaker.Position = new Vector2(24, 10);
        commentSpeaker.AddThemeFontSizeOverride("font_size", 21);
        commentBar.AddChild(commentSpeaker);

        commentText = new Label
        {
            MouseFilter = MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        commentText.Position = new Vector2(24, 40);
        commentText.Size = new Vector2(832, 50);
        commentText.AddThemeFontSizeOverride("font_size", 25);
        commentText.AddThemeColorOverride("font_color", new Color(0.97f, 0.95f, 0.90f));
        commentBar.AddChild(commentText);

        commentBar.Visible = false;
    }

    /// <summary>开局（由章节调用）：摆球、抑制对话输入、淡入、放"开场点评"</summary>
    public void Open()
    {
        if (opened)
            return;
        opened = true;
        if (Mode == BilliardMode.Story)
            AiTier = BilliardAiTier.Casual;

        // 台面遮罩会盖住角落按钮，把背包/返回菜单抬到遮罩之上，免得发灰看不清
        SetCornerButtonsRaised(true);

        suppressing = true;
        DialogueManager.Instance?.SetUiSuppressed(true);
        DialogueManager.Instance?.ShowMetaToast(
            "组件 · 台球",
            "关卡组件：瞄准线 + 旋转档位 + 她的回合 AI。认输走确认，不改关系主线。");

        Modulate = new Color(1, 1, 1, 0);
        var tw = CreateTween();
        tw.TweenProperty(this, "modulate:a", 1f, 0.3).SetEase(Tween.EaseType.Out);

        UpdateHud(true);
        spinLabel.Text = HudText("spin") + "：" + SpinName();

        gs = GState.Comment;
        if (Mode == BilliardMode.Puzzle && activePuzzle != null)
        {
            var intro = new BilliardData.CommentLine
            {
                Speaker = "残局簿",
                Text = $"《{activePuzzle.Title}》\n{activePuzzle.Intro}",
                Hold = 3.2f,
            };
            ShowComments(new List<BilliardData.CommentLine> { intro }, BeginPlayerTurn);
        }
        else
        {
            ShowComments(BilliardData.Comments("start"), BeginPlayerTurn);
        }
    }

    public void Close()
    {
        if (closing)
            return;
        closing = true;

        var tw = CreateTween();
        tw.TweenProperty(this, "modulate:a", 0f, 0.22).SetEase(Tween.EaseType.In);
        tw.TweenCallback(Callable.From(() =>
        {
            if (suppressing)
            {
                suppressing = false;
                DialogueManager.Instance?.SetUiSuppressed(false);
            }
            SetCornerButtonsRaised(false);
            Closed?.Invoke();
            QueueFree();
        }));
    }

    public override void _ExitTree()
    {
        // 兜底：没走 Close 就被销毁（切场景）时别把背景输入锁死
        if (suppressing && !closing)
        {
            suppressing = false;
            DialogueManager.Instance?.SetUiSuppressed(false);
        }
        SetCornerButtonsRaised(false);
    }

    /// <summary>台球保留角落钮可见：在 HudLayer(85) 上找背包/返回并抬高。</summary>
    private void SetCornerButtonsRaised(bool raised)
    {
        var tree = GetTree();
        if (tree == null)
            return;
        foreach (var n in new[] { "BagButton", "BackButton" })
        {
            var node = tree.Root.FindChild(n, recursive: true, owned: false);
            if (node is Control b)
            {
                b.Visible = true;
                b.ZIndex = raised ? 100 : 0;
            }
        }
    }

    // ==================== 摆球 ====================

    private void SetupTable()
    {
        float cx = FeltRect.Position.X + FeltRect.Size.X * 0.5f;
        float cy = FeltRect.Position.Y + FeltRect.Size.Y * 0.5f;

        pockets = new[]
        {
            new Vector2(FeltRect.Position.X, FeltRect.Position.Y),
            new Vector2(cx, FeltRect.Position.Y),
            new Vector2(FeltRect.End.X, FeltRect.Position.Y),
            new Vector2(FeltRect.Position.X, FeltRect.End.Y),
            new Vector2(cx, FeltRect.End.Y),
            new Vector2(FeltRect.End.X, FeltRect.End.Y),
        };

        balls.Clear();
        if (Mode == BilliardMode.Puzzle)
        {
            activePuzzle = BilliardData.PuzzleById(PuzzleId);
            if (activePuzzle == null && BilliardData.Data.Puzzles.Count > 0)
                activePuzzle = BilliardData.Data.Puzzles[0];
            if (activePuzzle != null)
            {
                PuzzleId = activePuzzle.Id;
                mySuit = activePuzzle.PlayerSuit;
                herSuit = 1 - mySuit;
                foreach (var item in activePuzzle.Balls)
                {
                    int n = item.Number;
                    Color col = n == 0 ? WhiteBallCol : n == 8 ? BallCols[7] : BallCols[(n - 1) % 7];
                    balls.Add(new Ball { Pos = ClampToFelt(new Vector2(item.X, item.Y)), Col = col, Number = n });
                }
                balls.Sort((a, b) => a.Number == 0 ? -1 : b.Number == 0 ? 1 : a.Number.CompareTo(b.Number));
                if (balls.Count > 0 && balls[0].Number == 0)
                {
                    GD.Print($"[台球残局] {activePuzzle.Id}：{balls.Count} 颗，限 {activePuzzle.ShotLimit} 杆");
                    return;
                }
                GD.PrintErr($"[台球残局] {activePuzzle.Id} 缺少白球，回退标准开局");
                balls.Clear();
                activePuzzle = null;
                Mode = BilliardMode.Goal;
            }
        }

        balls.Add(new Ball { Pos = new Vector2(FeltRect.Position.X + FeltRect.Size.X * 0.24f, cy), Col = WhiteBallCol, Number = 0 });

        // ---- 15 球标准三角（第二十二轮 F13）：8 号黑八钉在第三排正中央，两底角一实一花 ----
        var order = new List<int>();
        for (int n = 1; n <= 15; n++)
            if (n != 8)
                order.Add(n);
        // 洗牌（8 号最后再插回中心位）
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = rng.RandiRange(0, i);
            (order[i], order[j]) = (order[j], order[i]);
        }
        // 两底角强制一实一花（摆球的规矩）
        int cornerA = order.FindIndex(n => SuitOf(n) == 0);
        int cornerB = order.FindIndex(n => SuitOf(n) == 1);
        if (cornerA < 0 || cornerB < 0)
        {
            cornerA = 0;
            cornerB = order.Count - 1;
        }
        // 第三排中央 index（0-based 累积）：row0:0 / row1:1-2 / row2:3-5 → 中央 = 4
        int centerIdx = 4;
        // 三角里的两个底角：Insert 8 之前只有 14 颗（索引 0..13），
        // row4 首尾 = 累积 10 与 13（原来写 14 会越界 → 整个摆球流程抛异常只剩白球）
        (order[cornerA], order[10]) = (order[10], order[cornerA]);
        (order[cornerB], order[13]) = (order[13], order[cornerB]);
        order.Insert(centerIdx, 8); // 现在是 15 颗，index 4 = 8 号

        float apexX = FeltRect.Position.X + FeltRect.Size.X * 0.70f;
        float rowDx = 2f * BallR * 0.866f;
        int number = 0;
        for (int row = 0; row < 5; row++)
        {
            for (int i = 0; i <= row; i++)
            {
                int n = order[number];
                Color baseCol = n == 8 ? BallCols[7] : BallCols[(n - 1) % 7];
                balls.Add(new Ball
                {
                    Pos = new Vector2(apexX + row * (rowDx + 0.5f), cy + (i * 2f - row) * BallR),
                    Col = baseCol,
                    Number = n,
                });
                number++;
            }
        }
        GD.Print($"[台球] 摆球完成：{balls.Count} 颗（含白球），BallR={BallR}");
    }

    // ==================== 每帧 ====================

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        // 物理推进（定步长 + 防死循环上限）
        if (gs == GState.Sim)
        {
            simElapsed += dt;
            physAcc += dt;
            int guard = 0;
            while (physAcc >= PhysStep && guard < 16)
            {
                StepOnce(PhysStep);
                physAcc -= PhysStep;
                guard++;
            }
            if (guard >= 16)
                physAcc = 0;

            if (AllStopped())
            {
                ResolveShot();
            }
            else if (simElapsed > SimTimeout)
            {
                // 兜底：物理没收敛（球在互相卡着抖、或某个速度永远降不下来）
                // 直接把台面按住、照常结算这一杆——宁可少一点真实感，也不能让玩家卡死。
                GD.Print("[台球] 看门狗触发：10 秒仍未停稳，强制结算本杆");
                foreach (var b in balls)
                {
                    if (!b.Pocketed)
                        GD.Print($"   球{b.Number} 速度={(b.Vel.Length()):F2} 位置={b.Pos}");
                }
                foreach (var b in balls)
                    b.Vel = Vector2.Zero;
                ResolveShot();
            }
        }

        // 落袋小特效
        for (int i = pocketFx.Count - 1; i >= 0; i--)
        {
            pocketFx[i].T += dt * 3.0f;
            if (pocketFx[i].T >= 1f)
                pocketFx.RemoveAt(i);
        }

        // 点评条计时
        if (commentActive)
        {
            commentT -= dt;
            if (commentT <= 0f)
                ShowNextComment();
        }

        // 一次性流程计时（她看线 / 提示自动收起）
        if (flowAction != null)
        {
            flowT -= dt;
            if (flowT <= 0f)
            {
                var a = flowAction;
                flowAction = null;
                a();
            }
        }

        // 【第四轮反馈 5】以前这里每帧无条件重画整张台面（16 球 + 阴影 + 瞄准线）。
        // 现在只在"确实有东西在动"时重画：物理模拟、拖杆、摆自由球、她的瞄准线、
        // 落袋特效、点评条出现。静止时台球界面几乎不耗绘制。
        if (gs == GState.Sim || dragging || spinDragging || gs == GState.Placing
            || herAimShow || pocketFx.Count > 0 || commentActive)
            board.QueueRedraw();
    }

    // ==================== 物理 ====================

    private void StepOnce(float dt)
    {
        float minX = FeltRect.Position.X + BallR;
        float maxX = FeltRect.End.X - BallR;
        float minY = FeltRect.Position.Y + BallR;
        float maxY = FeltRect.End.Y - BallR;

        foreach (var b in balls)
        {
            if (b.Pocketed)
                continue;

            b.Pos += b.Vel * dt;

            // 【第三轮 F-台球死锁】摩擦必须每帧都加，不能只在速度 > 1 时才加——
            // 旧写法把整段包在 if (LengthSquared() > 1f) 里，速度落进 (0,1] px/s 的球
            // 既不再减速、也不会被清零，于是永远以 1px/s 以内漂移，
            // AllStopped() 永远为 false → 卡在 Sim 态、点什么都没反应（轻推/贴库必中）。
            if (b.Vel != Vector2.Zero)
            {
                b.Vel *= Mathf.Exp(-Friction * dt);
                if (b.Vel.LengthSquared() < StopV * StopV)
                    b.Vel = Vector2.Zero;
            }

            // 落袋（先判袋口：贴库滑到袋口也算进）
            foreach (var p in pockets)
            {
                if ((b.Pos - p).Length() < PocketCapR)
                {
                    OnBallPocketed(b, p);
                    break;
                }
            }
            if (b.Pocketed)
                continue;

            // 库边反弹
            if (b.Pos.X < minX) { b.Pos.X = minX; b.Vel.X = Mathf.Abs(b.Vel.X) * CushionE; }
            if (b.Pos.X > maxX) { b.Pos.X = maxX; b.Vel.X = -Mathf.Abs(b.Vel.X) * CushionE; }
            if (b.Pos.Y < minY) { b.Pos.Y = minY; b.Vel.Y = Mathf.Abs(b.Vel.Y) * CushionE; }
            if (b.Pos.Y > maxY) { b.Pos.Y = maxY; b.Vel.Y = -Mathf.Abs(b.Vel.Y) * CushionE; }
        }

        // 球球碰撞（7 颗球，两两一遍足够）
        for (int i = 0; i < balls.Count; i++)
        {
            var a = balls[i];
            if (a.Pocketed)
                continue;
            for (int j = i + 1; j < balls.Count; j++)
            {
                var b = balls[j];
                if (b.Pocketed)
                    continue;

                Vector2 d = b.Pos - a.Pos;
                float dist = d.Length();
                if (dist >= 2f * BallR || dist < 0.0001f)
                    continue;

                Vector2 n = d / dist;
                float overlap = 2f * BallR - dist;
                a.Pos -= n * (overlap * 0.5f);
                b.Pos += n * (overlap * 0.5f);

                float velN = (a.Vel - b.Vel).Dot(n);
                if (velN <= 0f)
                    continue; // 已经在分开，别硬塞能量

                float imp = velN * (1f + BallE) * 0.5f;
                a.Vel -= n * imp;
                b.Vel += n * imp;

                // 杆法：白球碰到别的球的那一下，把高/低杆、左右塞"卸"出来
                if (a.Number == 0 || b.Number == 0)
                {
                    var white = a.Number == 0 ? a : b;
                    if (Mathf.Abs(curFollow) > 0.01f || Mathf.Abs(curSide) > 0.01f)
                    {
                        white.Vel += curShotDir * (curFollow * 150f);
                        white.Vel += new Vector2(-n.Y, n.X) * (curSide * 110f);
                        curFollow *= 0.55f;
                        curSide *= 0.55f;
                    }
                }

                if (velN > 90f)
                {
                    float db = Mathf.Clamp(-9f - velN / 320f, -24f, -9f);
                    AudioManager.Instance?.PlaySfx(AudioManager.SfxBallClack, db, 0.04f);
                }
            }
        }
    }

    private void OnBallPocketed(Ball b, Vector2 pocket)
    {
        b.Pocketed = true;
        b.Vel = Vector2.Zero;
        pocketFx.Add(new PocketFx { Pos = pocket, Col = b.Col, Number = b.Number, T = 0f });
        AudioManager.Instance?.PlaySfx(AudioManager.SfxPocketDrop, -8f, 0.05f);

        if (b.Number == 0)
            shotScratch = true;
        else
        {
            shotPocketCount++;
            shotPotted.Add(b.Number);
        }
    }

    private bool AllStopped()
    {
        foreach (var b in balls)
        {
            // 【第三轮】别指望浮点精确等于零：用速度阈值判断"停稳"，
            // 否则任何 0.0x px/s 的残余都会让回合永远结算不了。
            if (!b.Pocketed && b.Vel.LengthSquared() > 0.01f)
                return false;
        }
        return true;
    }

    // ==================== 出杆 / 回合 ====================

    private void Fire(Vector2 dir, float power, float follow, float side, bool isMe)
    {
        var white = balls[0];
        curShotDir = dir.Normalized();
        curFollow = follow;
        curSide = side;
        white.Vel = curShotDir * Mathf.Lerp(SpeedMin, SpeedMax, power);
        white.Pocketed = false;

        lastShooterMe = isMe;
        if (isMe)
        {
            myShots++;
            lastPower = power;
        }
        else
            herShots++;

        shotScratch = false;
        shotPocketCount = 0;
        shotPotted.Clear();
        physAcc = 0f;
        simElapsed = 0f;
        gs = GState.Sim;

        AudioManager.Instance?.PlaySfx(AudioManager.SfxBallClack, -6f, 0.03f);
        UpdateHud();
    }

    // ==================== 规则结算（第二十二轮 F13：迷你八球） ====================
    //
    // 规则一句话版：第一颗进的彩球定花色，之后只打自己的花色；
    // 白球落袋 = 犯规（本杆白打 + 对手下一杆自由球）；
    // 黑八是雷——没清完自己花色就打进去 = 直接判负。

    private void ResolveShot()
    {
        bool foul = shotScratch;                 // 犯规：本杆计分作废 + 对手自由球
        bool eightDown = shotPotted.Contains(8); // 黑八进袋（优先级最高，下面单独判）

        // ---- 花色与计分（犯规时整杆作废，但定色照算——球确实进了）----
        int gained = 0;   // 本杆合法净胜（进自己花色）
        int gifted = 0;   // 帮对面进的
        foreach (var n in shotPotted)
        {
            if (n == 8)
                continue;

            int suit = SuitOf(n);
            if (mySuit < 0 && herSuit < 0)
            {
                // 第一颗彩球定色：进球方拿这个花色
                if (lastShooterMe) { mySuit = suit; herSuit = 1 - suit; }
                else { herSuit = suit; mySuit = 1 - suit; }
                suitLabel.Visible = true;
            }

            int scorerSuit = lastShooterMe ? mySuit : herSuit;
            if (suit == scorerSuit)
                gained++;
            else
                gifted++; // 打错花色 = 帮对面清球（八球的直觉）
        }

        if (!foul)
        {
            if (lastShooterMe)
            {
                myScore += gained;
                herScore += gifted;
            }
            else
            {
                herScore += gained;
                myScore += gifted;
            }
        }

        // 连杆判定（第二十四轮 F30：完整八球制）：没犯规且进了自己花色 → 继续击球
        lastKeepTurn = !foul && gained > 0;
        stalemate = gained > 0 ? 0 : stalemate + 1;

        // ---- 犯规：对手下一杆自由球 ----
        if (foul)
        {
            if (lastShooterMe)
            {
                freeBallHer = true;
                RespotWhite();
            }
            else
            {
                freeBallMe = true;
                RespotWhite();
            }
        }

        UpdateHud();

        // ---- 黑八：进 = 直接定胜负（清完自己花色才算合法；否则抢打判负）----
        if (eightDown)
        {
            int shooterSuit = lastShooterMe ? mySuit : herSuit;
            bool legallyCleared = shooterSuit >= 0 && SuitCleared(shooterSuit);
            // 合法打八（自己花色全清）且没犯规 → 打八的一方赢；否则抢黑八判负
            bool shooterWins = legallyCleared && !foul;
            bool meWin = lastShooterMe ? shooterWins : !shooterWins;
            // G2：黑八定生死时桌边一句，避免只剩比分看不懂
            if (!legallyCleared || foul)
            {
                hintLabel.Text = lastShooterMe
                    ? (foul ? "黑八进了但犯规 · 这局你负" : "花色未清就打黑八 · 抢打判负")
                    : (foul ? "她黑八进了但犯规 · 这局你胜" : "她抢打黑八 · 这局你胜");
                hintLabel.Visible = true;
            }
            else
            {
                hintLabel.Text = meWin ? "合法收黑八 · 你赢了" : "她合法收黑八 · 这局她赢";
                hintLabel.Visible = true;
            }
            EndGame(8, meWin);
            return;
        }

        // ---- 点评键 ----
        string key;
        if (foul)
        {
            key = lastShooterMe ? "playerScratch" : "herScratch";
            if (lastShooterMe) lastPlayerResult = "scratch";
        }
        else if (gifted > 0 && gained == 0)
        {
            key = lastShooterMe ? "playerWrongSuit" : "herWrongSuit";
            if (lastShooterMe) lastPlayerResult = "wrong";
        }
        else if (shotPocketCount > 0)
        {
            key = lastShooterMe ? "playerPocket" : "herPocket";
            if (lastShooterMe) lastPlayerResult = "pot";
        }
        else if (lastShooterMe)
        {
            // 【第三轮反馈 11】同样没进，轻推和抡大杆该被说不一样的话
            if (lastPower < 0.3f) { key = "playerSoftMiss"; lastPlayerResult = "softMiss"; }
            else if (lastPower > 0.78f) { key = "playerHardMiss"; lastPlayerResult = "hardMiss"; }
            else { key = "playerMiss"; lastPlayerResult = "miss"; }
        }
        else
        {
            key = "herMiss";
        }

        var line = PickComment(key);
        gs = GState.Comment;
        if (line != null)
            ShowComments(new List<BilliardData.CommentLine> { line }, NextPhase);
        else
            NextPhase();
    }

    /// <summary>某花色的球是不是全部进袋了（合法打黑八的前提）</summary>
    private bool SuitCleared(int suit)
    {
        foreach (var b in balls)
        {
            if (b.Pocketed || b.Number == 0 || b.Number == 8)
                continue;
            if (SuitOf(b.Number) == suit)
                return false;
        }
        return true;
    }

    private void RespotWhite()
    {
        var white = balls[0];
        white.Pocketed = false;
        white.Vel = Vector2.Zero;
        white.Pos = new Vector2(FeltRect.Position.X + FeltRect.Size.X * 0.24f, FeltRect.Position.Y + FeltRect.Size.Y * 0.5f);

        int guard = 0;
        while (BallAt(white.Pos, white) && guard < 20)
        {
            white.Pos += new Vector2(2.4f * BallR, 0f);
            guard++;
        }
    }

    private bool BallAt(Vector2 pos, Ball self)
    {
        foreach (var b in balls)
        {
            if (b == self || b.Pocketed)
                continue;
            if ((b.Pos - pos).Length() < 2f * BallR + 1f)
                return true;
        }
        return false;
    }

    private void NextPhase()
    {
        if (Mode == BilliardMode.Puzzle)
        {
            if (activePuzzle == null || myShots >= activePuzzle.ShotLimit)
                EndGame(1, false);
            else
                BeginPlayerTurn();
            return;
        }

        // 兜底终局：目标彩球全进光（正常一定以黑八收），或连续 24 杆无进球（极端僵局按分判）
        bool anyTarget = false;
        foreach (var b in balls)
        {
            if (b.Number > 0 && b.Number != 8 && !b.Pocketed)
            {
                anyTarget = true;
                break;
            }
        }

        if (!anyTarget || stalemate >= 24)
        {
            EndGame(myScore > herScore ? 0 : (myScore < herScore ? 1 : 2), myScore > herScore);
            return;
        }

        // 连杆（第二十四轮 F30）：进了自己花色且没犯规 → 同一人继续；否则换人
        bool keepMine = lastKeepTurn && lastShooterMe;
        bool keepHers = lastKeepTurn && !lastShooterMe;

        if (lastShooterMe)
        {
            if (keepMine) BeginPlayerTurn();
            else BeginHerTurn();
        }
        else
        {
            if (keepHers) BeginHerTurn();
            else BeginPlayerTurn();
        }
    }

    private void BeginPlayerTurn()
    {
        turnIsMine = true;
        dragging = false;
        spinDragging = false;

        if (freeBallMe)
        {
            // 自由球（第二十二轮 F13）：白球跟手指走，点台面任意合法位置放下再打
            freeBallMe = false;
            gs = GState.Placing;
            hintLabel.Text = HudText("freeBallMe");
            hintLabel.Visible = true;
            UpdateHud();
            return;
        }

        gs = GState.Aim;
        if (!aimHintShown)
        {
            aimHintShown = true;
            hintLabel.Text = HudText("aimHint");
            hintLabel.Visible = true;
            flowT = 4.5f;
            flowAction = () => { hintLabel.Visible = false; };
        }
        UpdateHud();
    }

    private void BeginHerTurn()
    {
        gs = GState.Comment;
        turnIsMine = false;

        // 【第三轮反馈 11】她不只是"换我了"——你打得好她夸，打飞了她逗你，
        // 轻推没进她会说"你这是推，不是打"。台词在 data/billiard/billiard.json 里，可随时改。
        string key = lastPlayerResult switch
        {
            "pot" => "herTurnPraise",
            "scratch" => "herTurnTease",
            "hardMiss" => "herTurnTease",
            "softMiss" => "herTurnSoft",
            _ => "herTurn",
        };
        var lines = BilliardData.Comments(key);
        if (lines.Count == 0)
            lines = BilliardData.Comments("herTurn");
        ShowComments(lines, BeginHerThink);
    }

    private void BeginHerThink()
    {
        gs = GState.HerThink;

        bool herFree = freeBallHer;
        freeBallHer = false;

        PlanHerShot(out Vector2 dir, out float power, herFree);
        herAimDir = dir;
        herAimShow = true;
        hintLabel.Text = HudText(herFree ? "herFreeBall" : "sheThinks");
        hintLabel.Visible = true;

        flowT = 0.8f;
        flowAction = () =>
        {
            herAimShow = false;
            hintLabel.Visible = false;
            Fire(herAimDir, power, 0f, 0f, false);
        };
        UpdateHud();
    }

    private void EndGame(int result, bool meWin)
    {
        // 黑八判负/直胜优先于比分（result = 8 就是"黑八定生死"那一档）
        if (result == 8)
            result = meWin ? 0 : 1;
        LastResult = result;
        // 菜单玩法统一由启动它的菜单结算持久化；这里只处理剧情局。
        if (Mode == BilliardMode.Story)
        {
            var gmStory = GameManager.Instance;
            bool firstStoryTable = gmStory != null && !gmStory.HasChoice("ch09_billiard");
            gmStory?.RecordChoice("ch09_billiard", result);

            // 首通才加勇气；章节回放不再叠勇气。
            if (firstStoryTable)
            {
                if (result == 0)
                    gmStory?.AddCourage(2);
                else if (result == 2)
                    gmStory?.AddCourage(1);
            }
        }

        if (resignBtn != null && GodotObject.IsInstanceValid(resignBtn))
            resignBtn.Visible = false;

        string key = Mode == BilliardMode.Puzzle && result == 1
            ? "puzzleFail"
            : result == 0 ? "win" : (result == 1 ? "lose" : "tie");

        gs = GState.Comment;
        List<BilliardData.CommentLine> outro;
        if (Mode == BilliardMode.Story)
        {
            string storyKey = result == 0 ? "story_win" : result == 1 ? "story_lose" : "story_tie";
            outro = BilliardData.Comments(storyKey);
            if (outro.Count == 0)
            {
                var line = PickComment(key);
                outro = line != null
                    ? new List<BilliardData.CommentLine> { line }
                    : new List<BilliardData.CommentLine>();
            }
        }
        else
        {
            var line = PickComment(key);
            outro = line != null
                ? new List<BilliardData.CommentLine> { line }
                : new List<BilliardData.CommentLine>();
        }
        ShowComments(outro, () =>
        {
            gs = GState.Outro;
            bool puzzleFailed = Mode == BilliardMode.Puzzle && result == 1;
            hintLabel.Text = puzzleFailed && activePuzzle != null
                ? (string.IsNullOrEmpty(activePuzzle.Hint) ? "这页还没解开 · 调整球路，再试一次" : activePuzzle.Hint)
                : HudText("clickContinue");
            hintLabel.Visible = true;
            if (retryBtn != null)
                retryBtn.Visible = puzzleFailed;
        });
    }

    // ==================== 江洁的 AI ====================

    /// <summary>
    /// 挑一颗目标球 + 一个袋口，对着"幽灵球"位打；带一点点手感误差。
    /// 第二十二轮 F13：只打自己的花色（未定色时打任意彩球）、永远不碰黑八；
    /// 自由球时先把白球摆到目标球正后方直线位，等于她白捡一个绝佳球型。
    /// </summary>
    private class ShotCandidate
    {
        public Ball Ball;
        public Vector2 Direction;
        public Vector2 Ghost;
        public float Score;
        public float Distance;
    }

    private void PlanHerShot(out Vector2 dir, out float power, bool freeBall)
    {
        var white = balls[0];
        Ball best = null;
        Vector2 bestDir = Vector2.Right;
        Vector2 bestGhost = Vector2.Zero;
        float bestDist = 600f;
        var candidates = new List<ShotCandidate>();

        // 清完自己花色后，黑八就是她的制胜球（第二十四轮 F30）
        bool herReadyForEight = herSuit >= 0 && SuitCleared(herSuit);

        foreach (var b in balls)
        {
            if (b.Number == 0 || b.Pocketed)
                continue;
            if (b.Number == 8 && !herReadyForEight)
                continue; // 黑八是雷，没清完绝不碰
            if (b.Number != 8 && herSuit >= 0 && SuitOf(b.Number) != herSuit)
                continue; // 定了花色就只打自己的

            foreach (var p in pockets)
            {
                Vector2 dirBP = (p - b.Pos).Normalized();
                Vector2 ghost = b.Pos - dirBP * (2f * BallR);

                float dW = (ghost - white.Pos).Length();
                if (dW < 70f && !freeBall)
                    continue; // 贴脸球没角度，换一颗（自由球没这个烦恼——白球要挪过去）

                float dBP = (b.Pos - p).Length();
                float score = dW + dBP * 0.9f;
                if (PathBlocked(white.Pos, ghost, white, b))
                    score += 900f;
                if (PathBlocked(b.Pos, p, b, null))
                    score += 700f;

                candidates.Add(new ShotCandidate
                {
                    Ball = b,
                    Direction = (ghost - white.Pos).Normalized(),
                    Ghost = ghost,
                    Score = score,
                    Distance = dW + dBP,
                });
            }
        }

        if (candidates.Count > 0)
        {
            candidates.Sort((a, b) => a.Score.CompareTo(b.Score));
            int qualityPool = AiTier switch
            {
                BilliardAiTier.Casual => Math.Min(6, candidates.Count),
                BilliardAiTier.Skilled => Math.Min(3, candidates.Count),
                _ => 1,
            };
            int pick = AiTier == BilliardAiTier.Expert ? 0 : rng.RandiRange(0, qualityPool - 1);
            var chosen = candidates[pick];
            best = chosen.Ball;
            bestGhost = chosen.Ghost;
            bestDir = chosen.Direction;
            bestDist = chosen.Distance;
        }

        if (best == null)
        {
            // 没得选：对着最近的一颗合法目标轻轻碰一下
            float nearest = float.MaxValue;
            foreach (var b in balls)
            {
                if (b.Number == 0 || b.Pocketed)
                    continue;
                if (b.Number == 8 && !herReadyForEight)
                    continue;
                if (b.Number != 8 && herSuit >= 0 && SuitOf(b.Number) != herSuit)
                    continue;
                float d = (b.Pos - white.Pos).Length();
                if (d < nearest)
                {
                    nearest = d;
                    bestDir = (b.Pos - white.Pos).Normalized();
                    bestDist = d;
                }
            }
        }

        // 自由球：把白球直接摆到幽灵球正后方（连线延长线上退 2R），球型瞬间变成送分题
        if (freeBall && best != null)
        {
            Vector2 shootDir = (bestGhost - (bestGhost - bestDir * 100f)).Normalized();
            white.Pos = bestGhost - bestDir * (2f * BallR);
            int guard = 0;
            while (BallAt(white.Pos, white) && guard < 30)
            {
                white.Pos -= bestDir * (BallR * 0.8f);
                guard++;
            }
            bestDir = (bestGhost - white.Pos).Normalized();
        }

        float jitterDeg = AiTier switch
        {
            BilliardAiTier.Casual => 1.25f,
            BilliardAiTier.Skilled => 0.52f,
            _ => 0.18f,
        };
        float powerNoise = AiTier switch
        {
            BilliardAiTier.Casual => 0.13f,
            BilliardAiTier.Skilled => 0.065f,
            _ => 0.025f,
        };
        float jitter = Mathf.DegToRad(rng.RandfRange(-jitterDeg, jitterDeg));
        dir = bestDir.Rotated(jitter);

        float p0 = Mathf.Clamp(0.42f + bestDist * 0.00028f, 0.5f, 0.92f);
        p0 *= 1f + rng.RandfRange(-powerNoise, powerNoise);
        power = Mathf.Clamp(p0, 0.45f, 0.95f);
    }

    private bool PathBlocked(Vector2 a, Vector2 b, Ball ignoreA, Ball ignoreB)
    {
        for (int i = 1; i <= 11; i++)
        {
            Vector2 p = a.Lerp(b, i / 12f);
            foreach (var ball in balls)
            {
                if (ball == ignoreA || ball == ignoreB || ball.Pocketed)
                    continue;
                if ((p - ball.Pos).Length() < 2f * BallR - 2f)
                    return true;
            }
        }
        return false;
    }

    // ==================== 台词条 ====================

    private BilliardData.CommentLine PickComment(string key)
    {
        var list = BilliardData.Comments(key);
        if (list.Count == 0)
            return null;
        int idx = rng.RandiRange(0, list.Count - 1);
        if (list.Count > 1 && lastPick.TryGetValue(key, out int last) && idx == last)
            idx = (idx + 1) % list.Count;
        lastPick[key] = idx;
        return list[idx];
    }

    private void ShowComments(List<BilliardData.CommentLine> list, Action after)
    {
        commentQueue.Clear();
        commentQueue.AddRange(list);
        afterComments = after;
        commentActive = true;
        ShowNextComment();
    }

    private void ShowNextComment()
    {
        if (commentQueue.Count == 0)
        {
            commentActive = false;
            HideCommentBar();
            var a = afterComments;
            afterComments = null;
            a?.Invoke();
            return;
        }

        var line = commentQueue[0];
        commentQueue.RemoveAt(0);

        commentSpeaker.Text = line.Speaker;
        commentSpeaker.AddThemeColorOverride("font_color", SpeakerColor(line.Speaker));
        commentText.Text = line.Text;
        commentT = line.Hold;

        commentBar.Visible = true;
        barTween?.Kill();
        commentBar.Modulate = new Color(1, 1, 1, 0);
        barTween = CreateTween();
        barTween.TweenProperty(commentBar, "modulate:a", 1f, 0.16);
    }

    private void HideCommentBar()
    {
        barTween?.Kill();
        barTween = CreateTween();
        barTween.TweenProperty(commentBar, "modulate:a", 0f, 0.14);
        barTween.TweenCallback(Callable.From(() => commentBar.Visible = false));
    }

    private void SkipComment()
    {
        if (!commentActive)
            return;
        ShowNextComment();
    }

    /// <summary>
    /// 点评条上说话人的昵称颜色。
    /// 第十七轮起这里不再写死人名：颜色全部来自 data/characters.json 的角色卡，
    /// 想给谁换颜色改那个 JSON 就行。角色卡里没写到的人用一个柔绿兜底。
    /// </summary>
    private static readonly Color SpeakerFallback = new Color(0.72f, 0.92f, 0.74f);

    private static Color SpeakerColor(string s)
    {
        return DataStore.SpeakerColor(s, SpeakerFallback);
    }

    // ==================== HUD ====================

    private string HudText(string key)
    {
        var h = BilliardData.Data.Hud;
        return key switch
        {
            "scoreMe" => h.ScoreMe,
            "scoreHer" => h.ScoreHer,
            "yourTurn" => h.YourTurn,
            "herTurn" => h.HerTurn,
            "shotN" => h.ShotN,
            "power" => h.Power,
            "spin" => h.Spin,
            "aimHint" => h.AimHint,
            "sheThinks" => h.SheThinks,
            "clickContinue" => h.ClickContinue,
            "freeBallMe" => h.FreeBallMe,
            "herFreeBall" => h.HerFreeBall,
            "suitUndecided" => h.SuitUndecided,
            "suitSolid" => h.SuitSolid,
            "suitStripe" => h.SuitStripe,
            "eightWarn" => h.EightWarn,
            // G2：完整八球 HUD 键漏接时会原样显示 eightGo / suitLeft
            "suitLeft" => h.SuitLeft,
            "eightGo" => h.EightGo,
            "herEight" => h.HerEight,
            _ => key,
        };
    }

    private void UpdateHud(bool initial = false)
    {
        _ = initial;
        if (Mode == BilliardMode.Puzzle && activePuzzle != null)
        {
            int left = Math.Max(0, activePuzzle.ShotLimit - myShots);
            // D2：胜负条件一句话常驻
            string goal = string.IsNullOrEmpty(activePuzzle.GoalPreview)
                ? "清掉自己的球，再收黑八"
                : activePuzzle.GoalPreview;
            scoreLabel.Text = $"残局 · {activePuzzle.Title} · 目标：{goal}";
            turnLabel.Text = $"还剩 {left} 杆 · {goal}";
            suitLabel.Text = Remaining(mySuit) > 0
                ? $"桌上还留着 {Remaining(mySuit)} 颗自己的球"
                : "自己的球清完了 · 黑八可以打";
            return;
        }

        string modeTag = Mode == BilliardMode.Goal ? "目标局 · "
            : Mode == BilliardMode.Free ? "自由桌 · "
            : Mode == BilliardMode.Series ? "系列赛 · "
            : "";
        scoreLabel.Text = modeTag + HudText("scoreMe") + "  " + myScore + " : " + herScore + "  " + HudText("scoreHer");

        // 完整八球（第二十四轮 F30）：不再有杆数上限——显示回合归属 + 双方剩球
        string mine = mySuit == 0 ? HudText("suitSolid") : mySuit == 1 ? HudText("suitStripe") : HudText("suitUndecided");
        string hers = herSuit == 0 ? HudText("suitSolid") : herSuit == 1 ? HudText("suitStripe") : HudText("suitUndecided");
        string turn = turnIsMine ? HudText("yourTurn") : HudText("herTurn");
        if (turnLabel != null)
        {
            turnLabel.AddThemeColorOverride("font_color",
                turnIsMine ? new Color(0.98f, 0.93f, 0.62f) : new Color(0.96f, 0.70f, 0.34f));
            turnLabel.AddThemeFontSizeOverride("font_size", 24);
        }
        if (freeBallMe || freeBallHer)
        {
            hintLabel.Text = freeBallMe ? HudText("freeBallMe") : HudText("herFreeBall");
            hintLabel.Visible = true;
            hintLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.62f, 0.42f));
        }
        else if (hintLabel != null)
            hintLabel.AddThemeColorOverride("font_color", new Color(0.93f, 0.88f, 0.70f));

        if (mySuit < 0)
        {
            turnLabel.Text = (freeBallMe || freeBallHer ? "犯规 · 自由球 · " : "") + turn + " · " + HudText("suitUndecided");
            suitLabel.Text = string.Format(HudText("eightWarn"), mine, hers)
                + (Mode == BilliardMode.Goal ? " · 胜负：清己方后收黑八" : "");
            return;
        }

        int myLeft = Remaining(mySuit);
        int herLeft = Remaining(herSuit);
        bool myEight = myLeft == 0;
        bool herEight = herLeft == 0;

        turnLabel.Text = (freeBallMe || freeBallHer ? "犯规 · 自由球 · " : "") + turn + " · " + (turnIsMine
            ? (myEight ? HudText("eightGo") : string.Format(HudText("suitLeft"), mine, myLeft))
            : (herEight ? HudText("herEight") : string.Format(HudText("suitLeft"), hers, herLeft)));

        suitLabel.Text = string.Format(HudText("eightWarn"), mine, hers)
            + (Mode == BilliardMode.Goal ? " · 胜负：清己方后收黑八" : "");
    }

    /// <summary>某花色还剩几颗在桌上（不含黑八）</summary>
    private int Remaining(int suit)
    {
        int n = 0;
        foreach (var b in balls)
        {
            if (b.Pocketed || b.Number == 0 || b.Number == 8)
                continue;
            if (SuitOf(b.Number) == suit)
                n++;
        }
        return n;
    }

    private void UpdateSpinLabel()
    {
        spinLabel.Text = HudText("spin") + "：" + SpinName();
    }

    private string SpinName()
    {
        var h = BilliardData.Data.Hud;
        if (spinOff.Length() < 0.18f)
            return h.SpinCenter;
        if (Mathf.Abs(spinOff.Y) >= Mathf.Abs(spinOff.X))
            return spinOff.Y < 0 ? h.SpinHigh : h.SpinLow;
        return spinOff.X < 0 ? h.SpinLeft : h.SpinRight;
    }

    // ==================== 输入 ====================

    private static readonly Rect2 SpinZone = new(1596, 928, 112, 112);

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            lastMouse = mb.Position;
            if (mb.Pressed)
                OnPress(mb.Position);
            else
                OnRelease(mb.Position);
            AcceptEvent();
        }
        else if (@event is InputEventMouseMotion mm)
        {
            lastMouse = mm.Position;
            if (dragging || spinDragging)
                dragNow = mm.Position;
            if (spinDragging)
            {
                UpdateSpinFromPos(mm.Position);
                board.QueueRedraw();
            }
            // 鼠标一动就重画（瞄准线跟着鼠标走）——配合 _Process 的空闲跳过
            board.QueueRedraw();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            if (dragging || spinDragging)
            {
                dragging = false;
                spinDragging = false;
            }
            else if (commentActive)
            {
                SkipComment();
            }
            else
            {
                // 【第三轮反馈 2】没在拖杆也没在播点评时按 Esc = 想走：和"认输"同一个出口。
                OnResignPressed();
            }
        }
    }

    private void OnPress(Vector2 pos)
    {
        // 全屏台面有时会先接到点击。落在「认输」上就认输，别当成点台面。
        if (resignBtn != null && resignBtn.Visible && resignBtn.GetRect().HasPoint(pos))
        {
            OnResignPressed();
            return;
        }

        if (commentActive)
        {
            SkipComment();
            return;
        }

        switch (gs)
        {
            case GState.Placing:
            {
                // 自由球：点台面空位放下白球；叠球时轻挪，仍叠则提示重点
                Vector2 target = ClampToFelt(pos);
                var white = balls[0];
                white.Pos = target;
                int guard = 0;
                while (BallAt(white.Pos, white) && guard < 40)
                {
                    target += new Vector2(3f * BallR, 0f);
                    target.X = Mathf.Min(target.X, FeltRect.End.X - BallR);
                    white.Pos = target;
                    guard++;
                }
                if (BallAt(white.Pos, white))
                {
                    hintLabel.Text = "这里挤着球 · 换个空位再点";
                    hintLabel.Visible = true;
                    board.QueueRedraw();
                    break;
                }
                white.Pocketed = false;
                white.Vel = Vector2.Zero;
                gs = GState.Aim;
                hintLabel.Visible = false;
                AudioManager.Instance?.PlaySfx(AudioManager.SfxBallClack, -14f, 0.04f);
                board.QueueRedraw();
                break;
            }

            case GState.Aim:
                if (SpinZone.HasPoint(pos))
                {
                    spinDragging = true;
                    UpdateSpinFromPos(pos);
                    UpdateSpinLabel();
                }
                else
                {
                    dragging = true;
                    dragFrom = pos;
                    dragNow = pos;
                }
                board.QueueRedraw();
                break;

            case GState.Outro:
                Close();
                break;
        }
    }

    /// <summary>把台面上的点夹回台呢内（球心不出界）</summary>
    private Vector2 ClampToFelt(Vector2 p)
    {
        return new Vector2(
            Mathf.Clamp(p.X, FeltRect.Position.X + BallR, FeltRect.End.X - BallR),
            Mathf.Clamp(p.Y, FeltRect.Position.Y + BallR, FeltRect.End.Y - BallR));
    }

    private void OnRelease(Vector2 pos)
    {
        if (spinDragging)
        {
            spinDragging = false;
            return;
        }

        if (!dragging)
            return;
        dragging = false;

        Vector2 pull = dragFrom - pos; // 往后拉的反面就是出杆方向
        if (pull.Length() < DeadDrag)
        {
            board.QueueRedraw();
            return;
        }

        float power = Mathf.Clamp(pull.Length() / MaxDrag, 0f, 1f);
        float follow = -spinOff.Y;
        float side = spinOff.X;
        Fire(pull, power, follow, side, true);
    }

    private void UpdateSpinFromPos(Vector2 pos)
    {
        Vector2 c = new(1652, 984);
        Vector2 off = (pos - c) / 26f; // 26px = 满偏
        if (off.Length() > 1f)
            off = off.Normalized();
        spinOff = off;
        UpdateSpinLabel();
    }

    // ==================== 绘制 ====================

    private partial class BoardView : Control
    {
        public BilliardGame G;

        public override void _Draw()
        {
            G.DrawBoard(this);
        }
    }

    private Font drawFont;
    private Texture2D roomBgTex;
    private Texture2D tableTex;
    private Texture2D cueTex;

    private void EnsureTableArt()
    {
        if (roomBgTex != null || tableTex != null || cueTex != null)
            return;
        if (ResourceLoader.Exists("res://assets/art/minigames/billiards/billiards_room_bg.jpg"))
            roomBgTex = GD.Load<Texture2D>("res://assets/art/minigames/billiards/billiards_room_bg.jpg");
        if (ResourceLoader.Exists("res://assets/art/minigames/billiards/billiards_table_topdown.png"))
            tableTex = GD.Load<Texture2D>("res://assets/art/minigames/billiards/billiards_table_topdown.png");
        if (ResourceLoader.Exists("res://assets/art/minigames/billiards/billiards_cue.png"))
            cueTex = GD.Load<Texture2D>("res://assets/art/minigames/billiards/billiards_cue.png");
    }

    private void DrawBoard(CanvasItem c)
    {
        drawFont ??= GetThemeDefaultFont();

        EnsureTableArt();
        if (roomBgTex != null)
            c.DrawTextureRect(roomBgTex, new Rect2(0, 0, 1920, 1080), false);
        else
            c.DrawRect(new Rect2(0, 0, 1920, 1080), ScrimCol);

        if (tableTex != null)
        {
            // 手绘内库边对齐 FeltRect，袋口圆心落在皮袋正中
            c.DrawTextureRect(tableTex, new Rect2(222, 78, 1476, 836), false);
        }
        else
        {
            c.DrawRect(new Rect2(FrameRect.Position + new Vector2(6, 12), FrameRect.Size), new Color(0, 0, 0, 0.35f));
            c.DrawRect(FrameRect, WoodCol);
            c.DrawRect(FrameRect, WoodEdge, false, 6f);
            c.DrawRect(FeltRect, FeltCol);
            c.DrawRect(FeltRect.Grow(-6), new Color(1, 1, 1, 0.045f));
            c.DrawRect(FeltRect, new Color(0.16f, 0.24f, 0.15f, 0.85f), false, 4f);
        }

        // 开球线与置球点
        float headX = FeltRect.Position.X + FeltRect.Size.X * 0.24f;
        c.DrawLine(new Vector2(headX, FeltRect.Position.Y + 6), new Vector2(headX, FeltRect.End.Y - 6),
            new Color(0.62f, 0.76f, 0.55f, 0.38f), 2f);
        float footX = FeltRect.Position.X + FeltRect.Size.X * 0.70f;
        c.DrawCircle(new Vector2(footX - 0.5f * BallR * 1.732f, FeltRect.Position.Y + FeltRect.Size.Y * 0.5f), 3.5f,
            new Color(0.62f, 0.76f, 0.55f, 0.5f));

        // 袋口
        foreach (var p in pockets)
        {
            c.DrawCircle(p, PocketVisR, new Color(0.06f, 0.06f, 0.05f, 0.9f));
            c.DrawCircle(p, PocketVisR - 6, new Color(0.015f, 0.015f, 0.015f, 1f));
        }

        // 落袋小特效（缩小沉进袋口）
        foreach (var fx in pocketFx)
        {
            float k = Mathf.Clamp(fx.T, 0f, 1f);
            float r = BallR * Mathf.Lerp(1f, 0.3f, k);
            float alpha = 1f - k;
            DrawBallAt(c, fx.Pos, r, fx.Col, fx.Number, alpha);
            float ring = PocketVisR + k * 28f;
            c.DrawArc(fx.Pos, ring, 0f, Mathf.Tau, 36, fx.Col with { A = (1f - k) * 0.85f }, 3.2f, true);
            c.DrawArc(fx.Pos, ring * 0.62f, 0f, Mathf.Tau, 28, new Color(0.98f, 0.94f, 0.72f, (1f - k) * 0.55f), 2f, true);
            if (drawFont != null && fx.Number > 0)
            {
                string pop = fx.Number == 8 ? "黑八" : $"+{fx.Number}";
                var sz = drawFont.GetStringSize(pop, HorizontalAlignment.Left, -1, 20);
                c.DrawString(drawFont, fx.Pos + new Vector2(-sz.X * 0.5f, -22f - k * 18f), pop,
                    HorizontalAlignment.Left, -1, 20, new Color(0.98f, 0.94f, 0.78f, 1f - k));
            }
        }

        // 球
        foreach (var b in balls)
        {
            if (b.Pocketed)
                continue;
            DrawBallAt(c, b.Pos, BallR, b.Col, b.Number, 1f);
        }

        // 自由球摆放中：白球跟着手指走（虚影），落点非法时发红
        if (gs == GState.Placing)
        {
            var ghostPos = ClampToFelt(lastMouse);
            bool blocked = BallAt(ghostPos, balls[0]);
            var wcol = blocked ? new Color(0.95f, 0.5f, 0.45f, 0.55f) : new Color(0.93f, 0.91f, 0.84f, 0.55f);
            c.DrawCircle(ghostPos, BallR, wcol);
            c.DrawArc(ghostPos, BallR + 4f, 0f, Mathf.Tau, 32, new Color(0.98f, 0.96f, 0.82f, 0.8f), 2f, true);
        }

        // 她的看线
        if (herAimShow && gs == GState.HerThink)
        {
            var white = balls[0];
            DrawAimLine(c, white.Pos, herAimDir, HerAimCol, 0.75f);
        }

        // 我的瞄准（拖杆时）
        if (dragging && gs == GState.Aim)
        {
            Vector2 pull = dragFrom - dragNow;
            if (pull.Length() > DeadDrag)
            {
                DrawAimLine(c, balls[0].Pos, pull.Normalized(), AimCol, 1f);
                DrawPullBack(c);
            }
        }

        DrawPowerBar(c);
        DrawSpinWidget(c);
    }

    private void DrawAimLine(CanvasItem c, Vector2 from, Vector2 dir, Color col, float alpha)
    {
        float tEnd = PredictRay(from, dir, out Ball hitBall, out Vector2 hitPoint);
        Vector2 end = from + dir * tEnd;

        // 先铺一条淡底，再画虚线，瞄准线在绿呢上更清楚
        c.DrawLine(from + dir * 22f, from + dir * tEnd, col with { A = alpha * 0.28f }, 7f);

        // 虚线
        float total = tEnd;
        float dash = 18f, gap = 8f;
        float t = 26f; // 从球边外一点开始画
        while (t < total)
        {
            float segEnd = Mathf.Min(t + dash, total);
            c.DrawLine(from + dir * t, from + dir * segEnd, col with { A = alpha * 0.98f }, 3.6f);
            t = segEnd + gap;
        }

        // 幽灵球（白球心到达接触点时的位置）
        if (hitBall != null)
        {
            c.DrawCircle(hitPoint, BallR, AimGhostCol with { A = alpha * 0.18f });
            c.DrawArc(hitPoint, BallR, 0f, Mathf.Tau, 40, AimGhostCol with { A = alpha * 0.92f }, 2.6f, true);
            c.DrawArc(hitBall.Pos, BallR + 3f, 0f, Mathf.Tau, 32, col with { A = alpha * 0.55f }, 2f, true);

            // 目标球走向短线：撞上之后它往哪边走，先给玩家看一眼（学球的人都靠这条线找袋口）
            Vector2 targetDir = hitBall.Pos - hitPoint;
            if (targetDir.LengthSquared() > 0.01f)
            {
                targetDir = targetDir.Normalized();
                Vector2 t0 = hitBall.Pos + targetDir * (BallR + 4f);
                Vector2 t1 = hitBall.Pos + targetDir * (BallR + 78f);
                c.DrawLine(t0, t1, col with { A = alpha * 0.92f }, 3.4f);
                c.DrawCircle(t1, 4.2f, col with { A = alpha * 0.92f });
            }
        }

        // 箭头尖
        var tip = from + dir * Mathf.Max(tEnd - 6f, 30f);
        var left = tip - dir.Rotated(0.42f) * 18f;
        var right = tip - dir.Rotated(-0.42f) * 18f;
        c.DrawColoredPolygon(new[] { tip, left, right }, col with { A = alpha });
    }

    /// <summary>射线第一个撞点：t 是白球心能走的距离；hitBall=撞到的球（null=撞库）</summary>
    private float PredictRay(Vector2 from, Vector2 dir, out Ball hitBall, out Vector2 hitPoint)
    {
        float bestT = float.MaxValue;
        hitBall = null;

        foreach (var b in balls)
        {
            if (b.Number == 0 || b.Pocketed)
                continue;
            Vector2 oc = b.Pos - from;
            float proj = oc.Dot(dir);
            if (proj <= 0)
                continue;
            float perp2 = oc.LengthSquared() - proj * proj;
            float rr = (2f * BallR) * (2f * BallR);
            if (perp2 >= rr)
                continue;
            float t = proj - Mathf.Sqrt(rr - perp2);
            if (t > 0 && t < bestT)
            {
                bestT = t;
                hitBall = b;
            }
        }

        // 库边
        float minX = FeltRect.Position.X + BallR;
        float maxX = FeltRect.End.X - BallR;
        float minY = FeltRect.Position.Y + BallR;
        float maxY = FeltRect.End.Y - BallR;
        if (dir.X > 0.0001f) bestT = Mathf.Min(bestT, (maxX - from.X) / dir.X);
        if (dir.X < -0.0001f) bestT = Mathf.Min(bestT, (minX - from.X) / dir.X);
        if (dir.Y > 0.0001f) bestT = Mathf.Min(bestT, (maxY - from.Y) / dir.Y);
        if (dir.Y < -0.0001f) bestT = Mathf.Min(bestT, (minY - from.Y) / dir.Y);

        hitPoint = from + dir * bestT;
        return bestT;
    }

    /// <summary>拖杆时从白球后面"抽杆"的视觉：一条渐隐的杆影 + 力度方向</summary>
    private void DrawPullBack(CanvasItem c)
    {
        Vector2 pull = dragFrom - dragNow;
        float k = Mathf.Clamp(pull.Length() / MaxDrag, 0f, 1f);
        Vector2 dir = pull.Normalized();
        var white = balls[0];

        var back = white.Pos - dir * (BallR + 6f + k * 34f);
        EnsureTableArt();
        if (cueTex != null)
        {
            float cueLen = 280f + k * 40f;
            float cueH = 18f;
            c.DrawSetTransform(back, pull.Angle() + Mathf.Pi, Vector2.One);
            c.DrawTextureRect(cueTex, new Rect2(0, -cueH * 0.5f, cueLen, cueH), false);
            c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
        else
        {
            var tail = back - dir * (120f + k * 40f);
            c.DrawLine(tail, back, new Color(0.76f, 0.59f, 0.38f, 0.85f), 8f, true);
            c.DrawLine(back, back + dir * 14f, new Color(0.93f, 0.91f, 0.86f, 0.9f), 8.4f, true);
        }
    }

    private void DrawBallAt(CanvasItem c, Vector2 pos, float r, Color col, int number, float alpha)
    {
        if (r < 1f)
            return;

        // 影子
        DrawEllipse(c, pos + new Vector2(2.5f, 4.5f), r * 1.02f, r * 0.55f, new Color(0, 0, 0, 0.25f * alpha));
        // 球体（花条 9-15：白底 + 一条横向色带，第二十二轮 F13）
        if (number >= 9)
        {
            c.DrawCircle(pos, r, new Color(0.96f, 0.95f, 0.90f, alpha));
            DrawEllipse(c, pos, r * 0.94f, r * 0.52f, col with { A = alpha * 0.92f });
        }
        else
        {
            c.DrawCircle(pos, r, col with { A = alpha });
        }
        // 高光
        c.DrawCircle(pos + new Vector2(-r * 0.34f, -r * 0.4f), r * 0.32f, new Color(1, 1, 1, 0.72f * alpha));
        // 描边
        c.DrawArc(pos, r, 0f, Mathf.Tau, 32, col.Darkened(0.45f) with { A = 0.75f * alpha }, 1.6f, true);

        // 号码
        if (number > 0 && drawFont != null)
        {
            c.DrawCircle(pos, r * 0.52f, new Color(0.96f, 0.95f, 0.90f, alpha));
            string txt = number.ToString();
            var sz = drawFont.GetStringSize(txt, HorizontalAlignment.Left, -1, 15);
            c.DrawString(drawFont, pos + new Vector2(-sz.X * 0.5f, sz.Y * 0.32f), txt,
                HorizontalAlignment.Left, -1, 15, InkCol with { A = alpha });
        }
    }

    private void DrawEllipse(CanvasItem c, Vector2 center, float rx, float ry, Color col)
    {
        const int Seg = 22;
        var pts = new Vector2[Seg];
        for (int i = 0; i < Seg; i++)
        {
            float a = Mathf.Tau * i / Seg;
            pts[i] = center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
        }
        c.DrawColoredPolygon(pts, col);
    }

    private void DrawPowerBar(CanvasItem c)
    {
        var barBg = new Rect2(240, 962, 320, 34);
        c.DrawRect(barBg, new Color(0.08f, 0.09f, 0.08f, 0.86f));
        c.DrawRect(barBg, new Color(0.90f, 0.85f, 0.65f, 0.62f), false, 2f);

        float power = 0f;
        if (dragging && gs == GState.Aim)
        {
            Vector2 pull = dragFrom - dragNow;
            power = Mathf.Clamp(pull.Length() / MaxDrag, 0f, 1f);
        }
        if (power > 0.01f)
        {
            Color fill = Colors.Green.Lerp(Colors.Red, Mathf.Pow(power, 1.4f)) with { A = 0.94f };
            float fillW = (barBg.Size.X - 6) * power;
            c.DrawRect(new Rect2(barBg.Position + new Vector2(3, 3), new Vector2(fillW, barBg.Size.Y - 6)), fill);
            if (power >= 0.92f)
                c.DrawRect(barBg.Grow(2f), new Color(0.98f, 0.82f, 0.38f, 0.55f), false, 2.4f);
        }
        for (int i = 1; i <= 4; i++)
        {
            float x = barBg.Position.X + barBg.Size.X * (i / 5f);
            c.DrawLine(new Vector2(x, barBg.Position.Y + 4f), new Vector2(x, barBg.End.Y - 4f),
                new Color(0.96f, 0.92f, 0.78f, 0.28f), 1.2f);
        }

        if (drawFont != null)
        {
            string label = power > 0.01f ? $"{HudText("power")}  {power * 100f:0}%" : HudText("power");
            c.DrawString(drawFont, new Vector2(240, 950), label, HorizontalAlignment.Left, -1, 20, UIDim);
        }
    }

    private void DrawSpinWidget(CanvasItem c)
    {
        Vector2 center = new(1652, 984);
        float r = 40f;

        c.DrawCircle(center, r + 8f, new Color(0.08f, 0.09f, 0.08f, 0.65f));
        c.DrawArc(center, r + 8f, 0f, Mathf.Tau, 40, new Color(0.90f, 0.85f, 0.65f, 0.4f), 2f, true);

        c.DrawCircle(center, r, WhiteBallCol);
        c.DrawCircle(center + new Vector2(-r * 0.3f, -r * 0.36f), r * 0.26f, new Color(1, 1, 1, 0.7f));
        c.DrawArc(center, r, 0f, Mathf.Tau, 40, new Color(0.58f, 0.56f, 0.48f), 1.6f, true);

        // 十字参考线
        c.DrawLine(center + new Vector2(-r * 0.72f, 0), center + new Vector2(r * 0.72f, 0), new Color(0, 0, 0, 0.10f), 1f);
        c.DrawLine(center + new Vector2(0, -r * 0.72f), center + new Vector2(0, r * 0.72f), new Color(0, 0, 0, 0.10f), 1f);

        // 击点
        Vector2 dot = center + spinOff * (r * 0.62f);
        c.DrawCircle(dot, 7.5f, new Color(0.85f, 0.22f, 0.20f));
        c.DrawArc(dot, 7.5f, 0f, Mathf.Tau, 20, new Color(0.55f, 0.12f, 0.10f), 1.2f, true);
    }
}

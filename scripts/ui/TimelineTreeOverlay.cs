using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 时间线与分叉树：暖纸日记页上画出章节脊线与隐藏分叉。
/// 走过的是暖褐墨点，当前进度套琥珀环，没解锁的隐藏分支用虚线节点加一句不剧透线索。
/// </summary>
public partial class TimelineTreeOverlay : Control
{
    private const string DataPath = "res://data/story/timeline_tree.json";
    private const float NodeW = 168f;
    private const float NodeH = 76f;
    private const float BranchW = 156f;
    private const float BranchH = 68f;

    private static readonly Color SepiaInk = new(0.46f, 0.30f, 0.16f, 0.96f);
    private static readonly Color AmberRing = new(0.92f, 0.68f, 0.28f, 0.98f);
    private static readonly Color LineLit = new(0.62f, 0.42f, 0.22f, 0.78f);
    private static readonly Color LineMute = new(0.62f, 0.56f, 0.46f, 0.38f);
    private static readonly Color DashMute = new(0.58f, 0.52f, 0.44f, 0.55f);

    private TimelineFile data = new();
    private readonly Dictionary<string, TimelineNode> nodesById = new();
    private readonly Dictionary<string, TimelineNodeView> viewsById = new();
    private TimelineGraphBoard board;
    private Label titleLabel;
    private Label subtitleLabel;
    private Label detailTitle;
    private Label detailBody;
    private Label detailBranches;
    private Button jumpBtn;
    private string selectedId = "";

    public static void Show(Control host)
    {
        if (host == null)
            return;
        if (host.GetNodeOrNull<Control>("TimelineTreeLayer") != null)
            return;

        var overlay = new TimelineTreeOverlay { Name = "TimelineTreeLayer" };
        host.AddChild(overlay);
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(new EscDismiss());
        BuildChrome();
        LoadData();
        PaintGraph();
        SelectFirstOpenNode();
    }

    private void BuildChrome()
    {
        var dim = new ColorRect
        {
            Color = PaperUi.Dim with { A = 0.70f },
            MouseFilter = MouseFilterEnum.Stop,
        };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
                QueueFree();
        };

        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", PaperUi.Drawer(14));
        panel.AnchorLeft = 0.03f;
        panel.AnchorRight = 0.97f;
        panel.AnchorTop = 0.04f;
        panel.AnchorBottom = 0.96f;
        panel.OffsetLeft = 0;
        panel.OffsetRight = 0;
        panel.OffsetTop = 0;
        panel.OffsetBottom = 0;
        AddChild(panel);

        var root = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        root.AddThemeConstantOverride("separation", 8);
        panel.AddChild(root);
        root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        titleLabel = MakeLabel("时间线与分叉树", 30, PaperUi.Ink, true);
        root.AddChild(titleLabel);
        subtitleLabel = MakeLabel("走过的墨点还在。没走到的分叉，只留一句不剧透的线索。", 17, PaperUi.Muted, true);
        root.AddChild(subtitleLabel);
        root.AddChild(MakeLabel("已走过 · 暖褐墨点　　当前进度 · 琥珀环　　未解锁隐藏分支 · 虚线节点", 15, PaperUi.InkSoft, true));

        var body = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        body.AddThemeConstantOverride("separation", 12);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(body);

        var scroll = new ScrollContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Auto;
        scroll.VerticalScrollMode = ScrollContainer.ScrollMode.Auto;
        body.AddChild(scroll);

        board = new TimelineGraphBoard
        {
            CustomMinimumSize = new Vector2(1220, 860),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        scroll.AddChild(board);

        var detail = new PanelContainer
        {
            CustomMinimumSize = new Vector2(300, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Stop,
        };
        detail.AddThemeStyleboxOverride("panel", PaperUi.Panel(PaperUi.PaperDeep, 12, 1, 4));
        body.AddChild(detail);

        var detailCol = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        detailCol.AddThemeConstantOverride("separation", 10);
        detail.AddChild(detailCol);

        detailTitle = MakeLabel("点一处墨点", 22, PaperUi.Ink, false);
        detailCol.AddChild(detailTitle);
        detailBody = MakeLabel("章节脊线从序章走到后来。分叉挂在对应的那一章下面。", 16, PaperUi.InkSoft, false);
        detailCol.AddChild(detailBody);
        detailBranches = MakeLabel("", 15, PaperUi.Muted, false);
        detailCol.AddChild(detailBranches);

        var spacer = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        detailCol.AddChild(spacer);

        jumpBtn = new Button
        {
            Text = "回到这一章重选",
            FocusMode = FocusModeEnum.All,
            CustomMinimumSize = new Vector2(0, 44),
            Visible = false,
        };
        PaperUi.StylePrimaryButton(jumpBtn, 18);
        jumpBtn.Pressed += JumpSelected;
        detailCol.AddChild(jumpBtn);

        var close = new Button
        {
            Text = "合上时间线",
            FocusMode = FocusModeEnum.All,
            CustomMinimumSize = new Vector2(0, 42),
        };
        PaperUi.StyleDrawerRow(close, 18, false);
        close.Pressed += QueueFree;
        root.AddChild(close);
    }

    private void LoadData()
    {
        data = DataStore.LoadJson<TimelineFile>(DataPath) ?? new TimelineFile();
        nodesById.Clear();
        if (data.Nodes == null)
            return;
        foreach (var node in data.Nodes)
        {
            if (node == null || string.IsNullOrEmpty(node.Id))
                continue;
            nodesById[node.Id] = node;
        }

        if (titleLabel != null && !string.IsNullOrEmpty(data.Title))
            titleLabel.Text = data.Title;
        if (subtitleLabel != null && !string.IsNullOrEmpty(data.Subtitle))
            subtitleLabel.Text = data.Subtitle;
    }

    private void PaintGraph()
    {
        if (board == null || data.Nodes == null)
            return;

        var edges = new List<TimelineGraphBoard.EdgeDraw>();
        if (data.Edges != null)
        {
            foreach (var edge in data.Edges)
            {
                if (edge == null || !nodesById.ContainsKey(edge.From) || !nodesById.ContainsKey(edge.To))
                    continue;
                var from = nodesById[edge.From];
                var to = nodesById[edge.To];
                bool lit = NodeState(from) != NodeVisual.Locked && NodeState(to) != NodeVisual.Locked;
                edges.Add(BuildEdge(from, to, lit));
            }
        }
        board.Edges = edges;
        board.QueueRedraw();

        foreach (var node in data.Nodes)
        {
            if (node == null || string.IsNullOrEmpty(node.Id))
                continue;
            var view = new TimelineNodeView();
            bool branchLike = node.Kind != "chapter";
            view.Position = new Vector2(node.X, node.Y);
            view.Size = branchLike ? new Vector2(BranchW, BranchH) : new Vector2(NodeW, NodeH);
            view.Configure(node.Title, NodeState(node), node.Kind == "branch" || node.Kind == "ending");
            string pick = node.Id;
            view.Pressed += () => SelectNode(pick);
            board.AddChild(view);
            viewsById[node.Id] = view;
        }
    }

    private TimelineGraphBoard.EdgeDraw BuildEdge(TimelineNode from, TimelineNode to, bool lit)
    {
        Vector2 a = NodeCenter(from);
        Vector2 b = NodeCenter(to);
        bool dashed = NodeState(to) == NodeVisual.Locked && (to.Kind == "branch" || to.Kind == "ending");
        if (to.Kind == "branch" || to.Kind == "ending")
        {
            float fromBottom = from.Y + (from.Kind == "chapter" ? NodeH : BranchH);
            return new TimelineGraphBoard.EdgeDraw
            {
                Points = new[]
                {
                    new Vector2(a.X, fromBottom),
                    new Vector2(a.X, b.Y - 6f),
                    new Vector2(b.X, b.Y - 6f),
                    new Vector2(b.X, to.Y),
                },
                Lit = lit,
                Dashed = dashed,
            };
        }

        bool sameRow = Mathf.Abs(from.Y - to.Y) < 8f;
        if (sameRow)
        {
            float fromRight = from.X + NodeW;
            return new TimelineGraphBoard.EdgeDraw
            {
                Points = new[] { new Vector2(fromRight, a.Y), new Vector2(to.X, b.Y) },
                Lit = lit,
                Dashed = false,
            };
        }

        float gutter = to.Y - 14f;
        return new TimelineGraphBoard.EdgeDraw
        {
            Points = new[]
            {
                new Vector2(a.X, from.Y + NodeH),
                new Vector2(a.X, gutter),
                new Vector2(b.X, gutter),
                new Vector2(b.X, to.Y),
            },
            Lit = lit,
            Dashed = false,
        };
    }

    private void SelectFirstOpenNode()
    {
        var gm = GameManager.Instance;
        int current = gm?.CurrentChapter ?? 0;
        foreach (var node in data.Nodes ?? new List<TimelineNode>())
        {
            if (node != null && node.Kind == "chapter" && node.ChapterId == current && NodeState(node) != NodeVisual.Locked)
            {
                SelectNode(node.Id);
                return;
            }
        }
        if (data.Nodes != null && data.Nodes.Count > 0)
            SelectNode(data.Nodes[0].Id);
    }

    public void RevealNode(string id) => SelectNode(id);

    private void SelectNode(string id)
    {
        if (!nodesById.TryGetValue(id, out var node))
            return;
        selectedId = id;
        foreach (var pair in viewsById)
            pair.Value.SetSelected(pair.Key == id);

        bool chapterOpen = ChapterJump.IsUnlocked(node.ChapterId, ReachedChapter());
        detailTitle.Text = node.Title;
        if (!chapterOpen)
        {
            detailBody.Text = string.IsNullOrEmpty(node.LockedHint) ? "这一处还没走到。" : node.LockedHint;
            detailBranches.Text = "未解锁隐藏分支 · 线索只写到这里。";
            jumpBtn.Visible = false;
            return;
        }

        if ((node.Kind == "branch" || node.Kind == "ending") && !HasSeenBranch(node))
        {
            detailBody.Text = string.IsNullOrEmpty(node.LockedHint) ? node.Summary : node.LockedHint;
            detailBranches.Text = BranchReport(node);
            jumpBtn.Visible = node.Kind != "ending" || ChapterJump.IsUnlocked(17, ReachedChapter());
            jumpBtn.Disabled = !jumpBtn.Visible;
            return;
        }

        string seen = SeenSummary(node);
        detailBody.Text = string.IsNullOrEmpty(node.Summary) ? node.SeenHint : node.Summary;
        if (!string.IsNullOrEmpty(seen))
            detailBody.Text += "\n\n" + seen;

        detailBranches.Text = BranchReport(node);
        jumpBtn.Visible = ChapterJump.IsUnlocked(node.ChapterId, ReachedChapter());
        jumpBtn.Disabled = !jumpBtn.Visible;
    }

    private string BranchReport(TimelineNode node)
    {
        var lines = new List<string> { "这一处你见过的分叉：" };
        int listed = 0;
        foreach (var other in data.Nodes ?? new List<TimelineNode>())
        {
            if (other == null)
                continue;
            bool related = other.Id == node.Id
                || other.ParentId == node.Id
                || (!string.IsNullOrEmpty(node.ParentId) && (other.Id == node.ParentId || other.ParentId == node.ParentId));
            if (!related || other.Kind == "chapter")
                continue;
            listed++;
            var state = NodeState(other);
            if (state == NodeVisual.Locked)
                lines.Add("· " + other.Title + " · " + other.LockedHint);
            else if (HasSeenBranch(other))
                lines.Add("· " + other.Title + " · " + SeenSummary(other));
            else
                lines.Add("· " + other.Title + " · 走到了，这条还没留下痕迹");
        }
        if (listed == 0)
            lines.Add("· 这一章没有另挂隐藏分叉。");
        return string.Join("\n", lines);
    }

    private string SeenSummary(TimelineNode node)
    {
        var gm = GameManager.Instance;
        if (gm == null || string.IsNullOrEmpty(node.BranchConditionKey))
            return node.SeenHint;

        if (node.BranchConditionKey == "heart_pulled" && gm.HasChoice("heart_pulled"))
        {
            int pulled = gm.GetChoice("heart_pulled");
            return pulled >= 4 ? "四把刀，你全拔了出来。"
                : pulled > 0 ? $"那些刀，你拔出来了 {pulled} 把。"
                : "那些刀，你一把都没拔。";
        }

        if (node.BranchConditionKey == "ch16_final" && gm.GetChoice("ch16_final") == 99)
            return "光标闪着的时候，你没有点下去。";

        if (data.OptionLabels != null
            && data.OptionLabels.TryGetValue(node.BranchConditionKey, out var labels)
            && labels != null
            && gm.HasChoice(node.BranchConditionKey))
        {
            int idx = gm.GetChoice(node.BranchConditionKey);
            if (idx >= 0 && idx < labels.Count)
                return labels[idx];
        }

        if (HasSeenBranch(node) || HasWalkedChapter(node.ChapterId))
            return string.IsNullOrEmpty(node.SeenHint) ? "这一处你走过。" : node.SeenHint;
        return "这一处已经打开，痕迹还没写下。";
    }

    private void JumpSelected()
    {
        if (!nodesById.TryGetValue(selectedId, out var node))
            return;
        if (!ChapterJump.IsUnlocked(node.ChapterId, ReachedChapter()))
            return;

        var gm = GameManager.Instance;
        if (gm == null)
            return;

        if (!string.IsNullOrEmpty(node.ReplayChoice) && !string.IsNullOrEmpty(node.ReplayChapterId))
        {
            GameManager.ReplayTargetChoice = node.ReplayChoice;
            GameManager.ReplayTargetChapterId = node.ReplayChapterId;
        }

        QueueFree();
        gm.ChangeSceneWithTransition(ChapterJump.ScenePath(node.ChapterId), node.ChapterId);
    }

    private NodeVisual NodeState(TimelineNode node)
    {
        int reached = ReachedChapter();
        bool chapterOpen = ChapterJump.IsUnlocked(node.ChapterId, reached);
        if (!chapterOpen)
            return NodeVisual.Locked;

        var gm = GameManager.Instance;
        int current = gm?.CurrentChapter ?? -1;
        bool cleared = gm != null && (gm.Cleared || gm.FurthestChapter >= 99);

        if (node.Kind == "chapter")
        {
            if (!cleared && node.ChapterId == current)
                return NodeVisual.Current;
            if (HasWalkedChapter(node.ChapterId) || ChapterJump.StoryRank(reached) > ChapterJump.StoryRank(node.ChapterId) || reached >= 99)
                return NodeVisual.Walked;
            return node.ChapterId == current ? NodeVisual.Current : NodeVisual.Walked;
        }

        if (node.Kind == "ending")
            return HasSeenBranch(node) ? NodeVisual.Walked : NodeVisual.Locked;

        if (HasSeenBranch(node))
            return NodeVisual.Walked;
        if (!cleared && node.ChapterId == current)
            return NodeVisual.Current;
        return NodeVisual.Locked;
    }

    private bool HasSeenBranch(TimelineNode node)
    {
        var gm = GameManager.Instance;
        if (gm == null || string.IsNullOrEmpty(node.BranchConditionKey))
            return false;
        return gm.HasChoice(node.BranchConditionKey) || gm.HasAnsweredChoice(node.BranchConditionKey);
    }

    private static bool HasWalkedChapter(int chapter)
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return false;
        if (gm.HasChoice($"growth_done_{chapter}") || gm.HasSeenPage($"walked_{chapter}"))
            return true;
        string prefix = chapter == 0 ? "prologue_" : $"ch{chapter}_";
        foreach (var key in gm.ChoiceHistory.Keys)
            if (key.StartsWith(prefix))
                return true;
        return false;
    }

    private static int ReachedChapter()
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return 0;
        if (gm.Cleared || gm.FurthestChapter >= 99)
            return 99;
        return gm.FurthestChapter;
    }

    private static Vector2 NodeCenter(TimelineNode node)
    {
        bool branchLike = node.Kind != "chapter";
        float w = branchLike ? BranchW : NodeW;
        float h = branchLike ? BranchH : NodeH;
        return new Vector2(node.X + w * 0.5f, node.Y + h * 0.5f);
    }

    private static float NodeHalfH(TimelineNode node) =>
        (node.Kind == "chapter" ? NodeH : BranchH) * 0.5f;

    private static Label MakeLabel(string text, int size, Color color, bool center)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private enum NodeVisual
    {
        Walked,
        Current,
        Locked,
    }

    private class TimelineFile
    {
        public string Title { get; set; } = "";
        public string Subtitle { get; set; } = "";
        public List<TimelineNode> Nodes { get; set; } = new();
        public List<TimelineEdge> Edges { get; set; } = new();
        public Dictionary<string, List<string>> OptionLabels { get; set; } = new();
    }

    private class TimelineNode
    {
        public string Id { get; set; } = "";
        public string Kind { get; set; } = "chapter";
        public int ChapterId { get; set; }
        public string Title { get; set; } = "";
        public string Summary { get; set; } = "";
        public string BranchConditionKey { get; set; } = "";
        public string SeenHint { get; set; } = "";
        public string LockedHint { get; set; } = "";
        public string ParentId { get; set; } = "";
        public string ReplayChoice { get; set; } = "";
        public string ReplayChapterId { get; set; } = "";
        public float X { get; set; }
        public float Y { get; set; }
    }

    private class TimelineEdge
    {
        public string From { get; set; } = "";
        public string To { get; set; } = "";
    }

    /// <summary>日记纸上的脊线与分叉连线。</summary>
    private partial class TimelineGraphBoard : Control
    {
        public List<EdgeDraw> Edges { get; set; } = new();

        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.96f, 0.93f, 0.86f, 0.55f), true);
            foreach (var edge in Edges)
            {
                if (edge?.Points == null || edge.Points.Length < 2)
                    continue;
                Color color = edge.Lit ? LineLit : LineMute;
                for (int i = 0; i < edge.Points.Length - 1; i++)
                {
                    if (edge.Dashed)
                        DrawDashedLine(edge.Points[i], edge.Points[i + 1], DashMute, 2.0f, 7f);
                    else
                        DrawLine(edge.Points[i], edge.Points[i + 1], color, 2.4f, true);
                }
            }
        }

        public class EdgeDraw
        {
            public Vector2[] Points = Array.Empty<Vector2>();
            public bool Lit;
            public bool Dashed;
        }
    }

    /// <summary>一枚章节 / 分叉节点：墨点、琥珀环或虚线圆。</summary>
    private partial class TimelineNodeView : Control
    {
        public event Action Pressed;

        private string title = "";
        private NodeVisual state = NodeVisual.Locked;
        private bool hiddenStyle;
        private bool selected;
        private Label caption;

        public void Configure(string nodeTitle, NodeVisual visual, bool hidden)
        {
            title = nodeTitle ?? "";
            state = visual;
            hiddenStyle = hidden;
            MouseFilter = MouseFilterEnum.Stop;
            MouseDefaultCursorShape = CursorShape.PointingHand;
            FocusMode = FocusModeEnum.All;

            caption = new Label
            {
                Text = title,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            caption.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            caption.OffsetTop = 22;
            caption.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(14));
            caption.AddThemeColorOverride("font_color", state == NodeVisual.Locked ? PaperUi.Muted : PaperUi.Ink);
            AddChild(caption);
            QueueRedraw();
        }

        public void SetSelected(bool on)
        {
            selected = on;
            QueueRedraw();
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                AcceptEvent();
                Pressed?.Invoke();
            }
        }

        public override void _Draw()
        {
            Vector2 c = new(Size.X * 0.5f, 16f);
            if (state == NodeVisual.Locked && hiddenStyle)
            {
                DrawArc(c, 8.5f, 0f, Mathf.Tau, 28, DashMute, 1.6f, true);
                DrawDashedHint(c);
            }
            else if (state == NodeVisual.Current)
            {
                DrawCircle(c, 6.2f, SepiaInk);
                DrawArc(c, 11.5f, 0f, Mathf.Tau, 32, AmberRing, 2.6f, true);
            }
            else if (state == NodeVisual.Locked)
            {
                DrawCircle(c, 5.4f, new Color(0.70f, 0.64f, 0.54f, 0.70f));
            }
            else
            {
                DrawCircle(c, 6.4f, SepiaInk);
            }

            var fill = state == NodeVisual.Locked
                ? new Color(0.90f, 0.86f, 0.78f, 0.72f)
                : selected
                    ? new Color(0.96f, 0.88f, 0.70f, 0.96f)
                    : new Color(0.97f, 0.93f, 0.84f, 0.92f);
            var rect = new Rect2(4, 28, Size.X - 8, Size.Y - 32);
            DrawRect(rect, fill, true);
            Color border = state == NodeVisual.Current ? AmberRing
                : state == NodeVisual.Locked ? DashMute
                : new Color(0.52f, 0.36f, 0.20f, 0.45f);
            if (state == NodeVisual.Locked && hiddenStyle)
                DrawDashedRect(rect, border);
            else
                DrawRect(rect, border, false, state == NodeVisual.Current ? 2.2f : 1.2f);
        }

        private void DrawDashedHint(Vector2 c)
        {
            DrawArc(c, 8.5f, 0.2f, 1.1f, 8, DashMute, 1.6f, true);
            DrawArc(c, 8.5f, 1.8f, 2.7f, 8, DashMute, 1.6f, true);
            DrawArc(c, 8.5f, 3.4f, 4.3f, 8, DashMute, 1.6f, true);
            DrawArc(c, 8.5f, 5.0f, 5.9f, 8, DashMute, 1.6f, true);
        }

        private void DrawDashedRect(Rect2 rect, Color color)
        {
            Vector2 a = rect.Position;
            Vector2 b = rect.Position + new Vector2(rect.Size.X, 0);
            Vector2 c = rect.Position + rect.Size;
            Vector2 d = rect.Position + new Vector2(0, rect.Size.Y);
            DrawDashedLine(a, b, color, 1.3f, 6f);
            DrawDashedLine(b, c, color, 1.3f, 6f);
            DrawDashedLine(c, d, color, 1.3f, 6f);
            DrawDashedLine(d, a, color, 1.3f, 6f);
        }
    }
}

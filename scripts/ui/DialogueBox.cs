using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 对话框 UI —— 负责"显示"这一件事
///
/// 【知识点 - 打字机效果】
/// RichTextLabel 的 VisibleCharacters 属性控制"显示前几个字"：
///   - 设为 0    → 一个字都不显示
///   - 设为 10   → 只显示前 10 个字
///   - 设为 -1   → 全部显示
/// 我们在每帧(_Process)里让这个数字慢慢变大，就形成了打字效果。
/// 
/// 分工：DialogueBox 只管显示，DialogueManager 管流程逻辑。
/// </summary>
public partial class DialogueBox : Control
{
    /// <summary>一行打完时发出这个信号，DialogueManager 收到后切换状态</summary>
    [Signal]
    public delegate void TypewriterFinishedEventHandler();

    /// <summary>打字速度：每秒显示多少个字</summary>
    [Export]
    public float CharsPerSecond { get; set; } = 28f;

    private Label nameLabel;
    private RichTextLabel textLabel;
    private Label continueHint;
    private Label autoBadge;   // "自动播放中"小角标（第十一轮）
    private Control panel;

    // 立绘（圆形头像）：静帧 TextureRect + 可选 Live2D 槽（江晚萤/陆洵有模型时）
    private Control portraitRoot;
    private TextureRect portraitRect;
    private Live2DPortraitHost portraitLive;
    private Tween portraitTween;
    private string currentPortraitId = "";
    private CharacterLive2D.Who currentLiveWho = CharacterLive2D.Who.None;

    // 立绘贴图缓存：id → 贴图（避免每次说话都重新读盘）
    private static readonly Dictionary<string, Texture2D> portraitCache = new();

    private float charsShown = 0f;
    private bool typing = false;
    private float punctPause; // 标点停顿剩余秒数（打字机呼吸感：句读之处自然慢半拍）
    private bool hintOn = false;   // "点击继续"是否该亮（用透明度切换，避免高度跳变）

    // 打字机音效：每显示 N 个字"滴答"一声
    private const int TickEveryChars = 3;
    private int nextTickChar;

    // 弹出动画的基准位置（第一次显示时记录）
    private Vector2 panelBasePos;
    private bool panelBaseCaptured;

    public bool IsTyping => typing;

    /// <summary>第三轮：文字大小（设置页可调）——RichTextLabel 用 normal_font_size</summary>
    private void ApplyTextScale()
    {
        int size = GameSettings.ScaledFont(29);
        textLabel.AddThemeFontSizeOverride("normal_font_size", size);
        textLabel.AddThemeFontSizeOverride("italics_font_size", size);
        textLabel.AddThemeFontSizeOverride("bold_font_size", size);
        nameLabel?.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(27));
        continueHint?.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(18));
    }

    public override void _Ready()
    {
        panel = GetNode<Control>("Panel");
        nameLabel = GetNode<Label>("Panel/VBox/NameLabel");
        textLabel = GetNode<RichTextLabel>("Panel/VBox/TextLabel");
        continueHint = GetNode<Label>("Panel/VBox/ContinueHint");
        autoBadge = GetNode<Label>("AutoBadge");
        portraitRoot = GetNode<Control>("PortraitRoot");
        portraitRect = GetNode<TextureRect>("PortraitRoot/Portrait");
        EnsurePortraitLiveHost();

        // 文案搬到 data/text/ui_text.json，想改字不用回这里（试玩反馈 C6）
        continueHint.Text = DataStore.Text("ui.continue_hint");
        autoBadge.Text = DataStore.Text("ui.auto_badge");

        // 文本自适应高度：对话框按内容长高矮，单句话不再留一大片空
        textLabel.FitContent = true;
        textLabel.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        continueHint.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(18));
        continueHint.HorizontalAlignment = HorizontalAlignment.Right;
        ApplyTextScale();
        ApplyDialogAlpha();
        ApplyContinueHintInk();
        KeepPortraitAbovePanel();

        Hide(); // 默认隐藏，需要时再显示
    }

    private void ApplyContinueHintInk()
    {
        if (continueHint == null)
            return;
        if (paperOn)
            continueHint.AddThemeColorOverride("font_color", new Color(0.42f, 0.28f, 0.14f, 0.95f));
        else
            continueHint.AddThemeColorOverride("font_color", new Color(1f, 0.90f, 0.70f, 0.95f));
    }

    private bool paperOn;
    private float capturedBaseAlpha = -1f;
    private bool capturedKind;

    /// <summary>
    /// 对话框透明度（设置页滑条）：把当前底板的基准 alpha 乘上玩家偏好。
    /// 基准值按"深色底/纸信底"各记一次，免得反复调用越乘越淡。
    /// </summary>
    public void ApplyDialogAlpha()
    {
        if (panel is not PanelContainer pc)
            return;
        var cur = pc.GetThemeStylebox("panel") as StyleBoxFlat;
        if (cur == null)
            return;
        if (capturedBaseAlpha < 0f || capturedKind != paperOn)
        {
            capturedBaseAlpha = cur.BgColor.A;
            capturedKind = paperOn;
        }
        var sb = (StyleBoxFlat)cur.Duplicate();
        var c = sb.BgColor;
        c.A = capturedBaseAlpha * (GameSettings.Instance?.DialogAlpha ?? 1f);
        sb.BgColor = c;
        pc.AddThemeStyleboxOverride("panel", sb);
    }

    /// <summary>
    /// 序章试看用的信纸对话框。只改这一层的颜色，不换场景。关掉后回到原来的深色面板。
    /// </summary>
    public void SetPaperStyle(bool on)
    {
        paperOn = on;
        if (panel is not PanelContainer paperPanel)
            return;

        if (!on)
        {
            paperPanel.RemoveThemeStyleboxOverride("panel");
            nameLabel.RemoveThemeColorOverride("font_color");
            textLabel.RemoveThemeColorOverride("default_color");
            ApplyContinueHintInk();
            ApplyDialogAlpha();
            return;
        }

        var paper = new StyleBoxFlat
        {
            BgColor = new Color(0.97f, 0.94f, 0.87f, 0.96f),
            BorderColor = new Color(0.42f, 0.30f, 0.18f, 0.62f),
            ShadowColor = new Color(0.22f, 0.12f, 0.06f, 0.22f),
            ShadowSize = 12,
            ShadowOffset = new Vector2(0, 4),
            ContentMarginLeft = 36,
            ContentMarginTop = 18,
            ContentMarginRight = 36,
            ContentMarginBottom = 14,
        };
        paper.SetBorderWidthAll(1);
        paper.SetCornerRadiusAll(10);
        paperPanel.AddThemeStyleboxOverride("panel", paper);
        nameLabel.AddThemeColorOverride("font_color", new Color(0.40f, 0.28f, 0.14f));
        textLabel.AddThemeColorOverride("default_color", new Color(0.20f, 0.14f, 0.10f));
        ApplyContinueHintInk();
        ApplyDialogAlpha();
    }

    /// <summary>按当前内容收紧/放宽面板高度（底边不动，向上长）</summary>
    private void FitPanel()
    {
        if (panel == null || !IsInstanceValid(panel))
            return;
        float h = Mathf.Clamp(panel.GetCombinedMinimumSize().Y, 128f, 420f);
        panel.OffsetTop = -48f - h;
        panelBasePos = panel.Position;
        panelBaseCaptured = true;
        // "自动播放中"角标贴着面板上沿走
        autoBadge.OffsetTop = panel.OffsetTop - 42f;
        autoBadge.OffsetBottom = panel.OffsetTop - 8f;
        if (skipBadge != null)
        {
            skipBadge.OffsetTop = autoBadge.OffsetTop;
            skipBadge.OffsetBottom = autoBadge.OffsetBottom;
        }
        // 面板向上长时，立绘跟着抬，始终停在对话框上方，不压文字
        KeepPortraitAbovePanel();
    }

    private void KeepPortraitAbovePanel()
    {
        if (portraitRoot == null || !IsInstanceValid(portraitRoot) || panel == null)
            return;
        const float portraitH = 248f;
        const float gap = 22f;
        // 用面板真实上沿，避免弹出动画改 Position 后 OffsetTop 对不上
        float panelTop = panel.GetGlobalRect().Position.Y;
        float parentTop = GetGlobalRect().Position.Y;
        float bottom = panelTop - parentTop - gap;
        portraitRoot.AnchorLeft = 0.5f;
        portraitRoot.AnchorRight = 0.5f;
        portraitRoot.AnchorTop = 0f;
        portraitRoot.AnchorBottom = 0f;
        portraitRoot.OffsetLeft = -700f;
        portraitRoot.OffsetRight = -436f;
        portraitRoot.OffsetTop = bottom - portraitH;
        portraitRoot.OffsetBottom = bottom;
        portraitRoot.MoveToFront();
    }

    private void SetHint(bool on)
    {
        hintOn = on;
        if (!on)
            continueHint.Modulate = new Color(1, 1, 1, 0);
    }

    /// <summary>显示/隐藏"自动播放中"角标（Tab 切换时由 DialogueManager 调用）</summary>
    public void SetAutoBadgeVisible(bool visible)
    {
        autoBadge.Visible = visible;
    }

    private Label skipBadge; // "已读跳过中"小角标（S 切换；代码创建，贴在自动角标左边）

    /// <summary>显示/隐藏"已读跳过中"角标（S 切换时由 DialogueManager 调用）</summary>
    public void SetSkipBadgeVisible(bool visible)
    {
        if (skipBadge == null)
        {
            skipBadge = new Label
            {
                Text = "已读跳过中 · S 关闭",
                MouseFilter = MouseFilterEnum.Ignore,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            skipBadge.AddThemeFontSizeOverride("font_size", 20);
            skipBadge.AddThemeColorOverride("font_color", new Color(0.98f, 0.90f, 0.72f, 0.95f));
            skipBadge.AnchorLeft = 0.5f; skipBadge.AnchorRight = 0.5f;
            skipBadge.AnchorTop = 1f; skipBadge.AnchorBottom = 1f;
            skipBadge.OffsetLeft = -560; skipBadge.OffsetRight = -260;
            skipBadge.OffsetTop = autoBadge.OffsetTop; skipBadge.OffsetBottom = autoBadge.OffsetBottom;
            AddChild(skipBadge);
        }
        skipBadge.Visible = visible;
        if (visible)
            FitPanel();
    }

    /// <summary>
    /// 显示一句话（开始打字机）
    /// </summary>
    /// <param name="portraitId">立绘编号，比如 "roommate_smile"。
    ///   传 null（默认）= 保持当前立绘不变；传 "" = 收起立绘；传编号 = 换成立绘。</param>
    public void ShowLine(string speaker, string text, bool instant = false, string portraitId = null)
    {
        bool wasHidden = !Visible; // 之前藏着吗？（决定要不要播弹出动画）
        Show();

        // 先按内容收高度，再播弹出，避免动画把面板位置打回旧坐标
        FitPanel();
        if (wasHidden)
            PlayPopIn();

        // 立绘在对话框之前处理，这样淡入动画和打字机同时进行
        if (portraitId != null)
            SetPortrait(portraitId);
        KeepPortraitAbovePanel();

        nameLabel.Text = speaker; // 空字符串 = 旁白（没有名字）

        textLabel.Text = text;
        textLabel.VisibleCharacters = 0;
        charsShown = 0f;
        punctPause = 0f;
        typing = true;
        nextTickChar = TickEveryChars;
        SetHint(false);
        CallDeferred(nameof(FitPanel));

        if (instant)
        {
            CompleteTyping();
        }
    }

    private Vector2 PortraitSlotSize()
    {
        // PortraitRoot 设计约 264²；未布局完成时 Size 可能为 0
        if (portraitRoot != null)
        {
            var s = portraitRoot.Size;
            if (s.X >= 32f && s.Y >= 32f)
                return s;
        }
        return new Vector2(248, 248);
    }

    private void EnsurePortraitLiveHost()
    {
        if (portraitLive != null || portraitRoot == null || portraitRect == null)
            return;
        var size = PortraitSlotSize();
        portraitLive = new Live2DPortraitHost
        {
            Name = "PortraitLive2D",
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
            ClipContents = true,
        };
        portraitLive.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        portraitLive.OffsetLeft = 8;
        portraitLive.OffsetTop = 8;
        portraitLive.OffsetRight = -8;
        portraitLive.OffsetBottom = -8;
        portraitRoot.AddChild(portraitLive);
        portraitLive.CustomMinimumSize = size;
    }

    /// <summary>
    /// 切换立绘（内部方法）
    /// </summary>
    private void SetPortrait(string id)
    {
        if (id == currentPortraitId && portraitRoot.Visible)
            return; // 没变化，不折腾

        // 空字符串 = 收起立绘
        if (string.IsNullOrEmpty(id))
        {
            currentPortraitId = "";
            currentLiveWho = CharacterLive2D.Who.None;
            portraitRoot.Visible = false;
            if (portraitLive != null)
                portraitLive.Visible = false;
            return;
        }

        currentPortraitId = id;
        portraitRoot.Visible = true;
        EnsurePortraitLiveHost();

        var who = CharacterLive2D.WhoFromPortraitId(id);
        string model = CharacterLive2D.ResolveModelPath(who);
        if (who != CharacterLive2D.Who.None && !string.IsNullOrEmpty(model) && portraitLive != null)
        {
            bool sameWho = currentLiveWho == who && portraitLive.UsingLive2D;
            var size = PortraitSlotSize();
            portraitLive.FaceSign = who == CharacterLive2D.Who.Jie ? 1f : -1f;
            portraitLive.EnsureModel(size, model, Live2DPortraitHost.Framing.CircleAvatar);
            if (portraitLive.UsingLive2D)
            {
                portraitRect.Visible = false;
                portraitLive.Visible = true;
                currentLiveWho = who;
                CharacterLive2D.ExpressionHints(id, who, out var pref, out var fb);
                portraitLive.SetExpressionHint(pref, fb);
                portraitLive.StartIdle();
                if (GameSettings.Instance?.ReduceMotion != true)
                {
                    portraitLive.Pulse(sameWho
                        ? PortraitSkeleton.PulseKind.SoftLean
                        : PortraitSkeleton.PulseKind.Nod);
                }
                KeepPortraitAbovePanel();
                FadePortraitIn(fromHidden: !sameWho);
                return;
            }
        }

        // 静帧路径
        currentLiveWho = CharacterLive2D.Who.None;
        if (portraitLive != null)
            portraitLive.Visible = false;
        portraitRect.Visible = true;

        if (!portraitCache.TryGetValue(id, out var texture))
        {
            string path = $"res://assets/portraits/{id}.png";
            texture = GD.Load<Texture2D>(path);
            if (texture == null)
            {
                GD.PrintErr($"[对话] 找不到立绘：{path}");
                currentPortraitId = "";
                portraitRoot.Visible = false;
                return;
            }
            portraitCache[id] = texture;
        }

        portraitRect.Texture = texture;
        ApplyPortraitWash(id);
        KeepPortraitAbovePanel();
        FadePortraitIn(fromHidden: true);
        StartPortraitBreath();
        // 换表情时轻弹一下圆框，再淡入（无 Live2D 时也有反馈）
        if (GameSettings.Instance?.ReduceMotion != true)
            PunchPortraitRoot();
    }

    /// <summary>
    /// 立绘统一暖纸水色：偏亮的圆框立绘（luxun_round / jie_smile）压一点饱和，
    /// 和手绘水彩立绘站在同一张纸上。
    /// </summary>
    private void ApplyPortraitWash(string id)
    {
        if (portraitRect == null)
            return;
        portraitRect.Modulate = new Color(1.00f, 0.97f, 0.92f, 1f);
        EnsurePortraitPaper();
    }

    private TextureRect portraitPaper;

    private void EnsurePortraitPaper()
    {
        if (portraitRoot == null)
            return;
        if (portraitPaper != null && GodotObject.IsInstanceValid(portraitPaper))
            return;
        portraitPaper = new TextureRect
        {
            Name = "PortraitPaper",
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Tile,
            Modulate = new Color(1f, 0.96f, 0.88f, 0.18f),
        };
        portraitPaper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        if (ResourceLoader.Exists("res://assets/ride/paper_grain.jpg"))
            portraitPaper.Texture = GD.Load<Texture2D>("res://assets/ride/paper_grain.jpg");
        portraitRoot.AddChild(portraitPaper);
    }

    private void FadePortraitIn(bool fromHidden = true)
    {
        portraitTween?.Kill();
        if (fromHidden)
            portraitRoot.Modulate = new Color(1, 1, 1, 0);
        portraitTween = CreateTween();
        portraitTween.TweenProperty(portraitRoot, "modulate:a", 1.0f, fromHidden ? 0.18f : 0.12f);
    }

    private Tween breathTween;

    private void StartPortraitBreath()
    {
        if (portraitRoot == null || GameSettings.Instance?.ReduceMotion == true)
            return;
        breathTween?.Kill();
        portraitRoot.PivotOffset = portraitRoot.Size * 0.5f;
        breathTween = CreateTween().SetLoops();
        breathTween.TweenProperty(portraitRoot, "scale", new Vector2(1.012f, 1.018f), 1.85f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        breathTween.TweenProperty(portraitRoot, "scale", Vector2.One, 1.85f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }

    private void PunchPortraitRoot()
    {
        if (portraitRoot == null)
            return;
        portraitRoot.PivotOffset = portraitRoot.Size * 0.5f;
        portraitRoot.Scale = Vector2.One * 1.035f;
        var tw = CreateTween();
        tw.TweenProperty(portraitRoot, "scale", Vector2.One, 0.28f)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        if (portraitRect != null)
        {
            var wash = portraitRect.Modulate;
            portraitRect.Modulate = new Color(wash.R, wash.G, wash.B, 0.35f);
            var fade = CreateTween();
            fade.TweenProperty(portraitRect, "modulate:a", 1f, 0.16f);
        }
    }

    /// <summary>
    /// 小演出：对话框从下方轻轻滑出来的弹出动画
    /// </summary>
    private void PlayPopIn()
    {
        if (!panelBaseCaptured)
        {
            panelBasePos = panel.Position;
            panelBaseCaptured = true;
        }

        if (GameSettings.Instance?.ReduceMotion == true)
        {
            panel.Position = panelBasePos;
            panel.Modulate = Colors.White;
            KeepPortraitAbovePanel();
            return;
        }

        panel.Position = panelBasePos + new Vector2(0, 20);
        panel.Modulate = new Color(1, 1, 1, 0);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(panel, "position", panelBasePos, 0.22f)
            .SetEase(Tween.EaseType.Out)
            .SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(panel, "modulate:a", 1.0f, 0.18f);
        tween.Chain().TweenCallback(Callable.From(KeepPortraitAbovePanel));
        KeepPortraitAbovePanel();
    }

    /// <summary>
    /// 立即显示整句（点击时跳过打字机）
    /// </summary>
    public void CompleteTyping()
    {
        if (!typing) return;

        typing = false;
        textLabel.VisibleCharacters = -1; // -1 = 全部显示
        SetHint(true);
        EmitSignal(SignalName.TypewriterFinished);
    }

    /// <summary>
    /// 隐藏对话框
    /// </summary>
    public void HideBox()
    {
        typing = false;
        Hide();

        // 对话框收起时，立绘也跟着收起
        portraitTween?.Kill();
        breathTween?.Kill();
        portraitRoot.Visible = false;
        if (portraitLive != null)
            portraitLive.Visible = false;
        currentPortraitId = "";
        currentLiveWho = CharacterLive2D.Who.None;
    }

    /// <summary>
    /// 单独控制"点击继续"提示的显示（选项阶段把它藏起来）
    /// </summary>
    public void SetContinueHintVisible(bool visible)
    {
        SetHint(visible);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;

        if (portraitRoot != null && portraitRoot.Visible)
            KeepPortraitAbovePanel();

        if (typing)
        {
            // 逐帧增加显示字数（速度来自设置页，玩家可快可慢）
            float cps = GameSettings.Instance != null
                ? GameSettings.Instance.CharsPerSecond
                : CharsPerSecond;
            // 第三轮：按住 Ctrl 快进（二周目想快点过已读段落）
            if (Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Meta))
                cps *= 8f;
            int total = textLabel.GetTotalCharacterCount();

            // 标点停顿：刚打出句读标点时先停一拍，再继续（像真人说话换气）
            if (punctPause > 0f)
            {
                punctPause -= (float)delta;
            }
            else
            {
                int before = (int)charsShown;
                charsShown += cps * (float)delta;

                if (charsShown >= total)
                {
                    CompleteTyping();
                }
                else
                {
                    textLabel.VisibleCharacters = (int)charsShown;

                    // 刚越过一个标点 → 安排停顿（后面还有字才停，句尾自然收）
                    int now = (int)charsShown;
                    if (now > before && now >= 1 && now < textLabel.Text.Length)
                    {
                        punctPause = textLabel.Text[now - 1] switch
                        {
                            '。' or '！' or '？' => 0.24f,
                            '…' => 0.16f,
                            '，' or '、' or '；' or '：' => 0.09f,
                            _ => 0f,
                        };
                    }

                    // 打字机"滴答"音效：每 TickEveryChars 个字一声，音高小幅随机（避免机械感）
                    if ((int)charsShown >= nextTickChar)
                    {
                        AudioManager.Instance?.PlaySfx(AudioManager.SfxTick, -20f, 0.07f);
                        nextTickChar = (int)charsShown + TickEveryChars;
                    }
                }
            }
        }
        else if (hintOn)
        {
            // "点击继续"：减弱动效时保持常亮，不开呼吸闪
            if (GameSettings.Instance?.ReduceMotion == true)
            {
                continueHint.Modulate = Colors.White;
            }
            else
            {
                float alpha = 0.62f + 0.38f * (0.5f + 0.5f * Mathf.Sin((float)Time.GetTicksMsec() * 0.0045f));
                continueHint.Modulate = new Color(1, 1, 1, alpha);
            }
        }
    }
}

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

    // 立绘（圆形头像）
    private Control portraitRoot;
    private TextureRect portraitRect;
    private Tween portraitTween;
    private string currentPortraitId = "";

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
        float scale = GameSettings.Instance?.TextScale ?? 1.0f;
        int baseSize = 27;
        textLabel.AddThemeFontSizeOverride("normal_font_size", (int)(baseSize * scale));
        textLabel.AddThemeFontSizeOverride("italics_font_size", (int)(baseSize * scale));
        textLabel.AddThemeFontSizeOverride("bold_font_size", (int)(baseSize * scale));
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

        // 文案搬到 data/text/ui_text.json，想改字不用回这里（试玩反馈 C6）
        continueHint.Text = DataStore.Text("ui.continue_hint");
        autoBadge.Text = DataStore.Text("ui.auto_badge");

        // 文本自适应高度：对话框按内容长高矮，单句话不再留一大片空
        textLabel.FitContent = true;
        ApplyTextScale();
        ApplyDialogAlpha();

        Hide(); // 默认隐藏，需要时再显示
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
            continueHint.RemoveThemeColorOverride("font_color");
            ApplyDialogAlpha();
            return;
        }

        var paper = new StyleBoxFlat
        {
            BgColor = new Color(0.96f, 0.93f, 0.86f, 0.94f),
            BorderColor = new Color(0.42f, 0.32f, 0.22f, 0.55f),
            ShadowColor = new Color(0.28f, 0.18f, 0.1f, 0.16f),
            ShadowSize = 10,
            ShadowOffset = new Vector2(0, 4),
            ContentMarginLeft = 40,
            ContentMarginTop = 24,
            ContentMarginRight = 40,
            ContentMarginBottom = 18,
        };
        paper.SetBorderWidthAll(1);
        paper.SetCornerRadiusAll(6);
        paperPanel.AddThemeStyleboxOverride("panel", paper);
        nameLabel.AddThemeColorOverride("font_color", new Color(0.45f, 0.32f, 0.18f));
        textLabel.AddThemeColorOverride("default_color", new Color(0.24f, 0.18f, 0.13f));
        continueHint.AddThemeColorOverride("font_color", new Color(0.45f, 0.34f, 0.24f, 0.85f));
        ApplyDialogAlpha();
    }

    /// <summary>按当前内容收紧/放宽面板高度（底边不动，向上长）</summary>
    private void FitPanel()
    {
        if (panel == null || !IsInstanceValid(panel))
            return;
        float h = Mathf.Clamp(panel.GetCombinedMinimumSize().Y, 150f, 460f);
        panel.OffsetTop = -56f - h;
        // "自动播放中"角标贴着面板上沿走
        autoBadge.OffsetTop = panel.OffsetTop - 42f;
        autoBadge.OffsetBottom = panel.OffsetTop - 8f;
        if (skipBadge != null)
        {
            skipBadge.OffsetTop = autoBadge.OffsetTop;
            skipBadge.OffsetBottom = autoBadge.OffsetBottom;
        }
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

        if (wasHidden)
            PlayPopIn();

        // 立绘在对话框之前处理，这样淡入动画和打字机同时进行
        if (portraitId != null)
            SetPortrait(portraitId);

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
            portraitRoot.Visible = false;
            return;
        }

        // 从缓存或磁盘取贴图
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

        currentPortraitId = id;
        portraitRect.Texture = texture;
        portraitRoot.Visible = true;

        // 淡入（换表情也有一个柔和的过渡）
        portraitTween?.Kill();
        portraitRoot.Modulate = new Color(1, 1, 1, 0);
        portraitTween = CreateTween();
        portraitTween.TweenProperty(portraitRoot, "modulate:a", 1.0f, 0.18f);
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

        panel.Position = panelBasePos + new Vector2(0, 20);
        panel.Modulate = new Color(1, 1, 1, 0);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(panel, "position", panelBasePos, 0.22f)
            .SetEase(Tween.EaseType.Out)
            .SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(panel, "modulate:a", 1.0f, 0.18f);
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
        portraitRoot.Visible = false;
        currentPortraitId = "";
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
            // "点击继续"提示呼吸闪烁
            float alpha = 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin((float)Time.GetTicksMsec() * 0.004f));
            continueHint.Modulate = new Color(1, 1, 1, alpha);
        }
    }
}

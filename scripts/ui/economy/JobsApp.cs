using Godot;
using System;

/// <summary>
/// 日常兼职：手机 App / 主菜单养成入口共用。
/// 花精力换生活费，等级随重复次数上涨。
/// </summary>
public partial class JobsAppPage : PhoneAppPage
{
    private VBoxContainer list;
    private Label walletLabel;
    private Label energyLabel;
    private Label feedback;
    private bool compact;
    private bool standalone;
    private Action requestRefresh;

    public static void Show(Control host)
    {
        var tree = host?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;
        if (tree.Root.GetNodeOrNull("JobsLayer") != null)
            return;
        var canvas = new CanvasLayer { Name = "JobsLayer", Layer = 80 };
        tree.Root.AddChild(canvas);
        var layer = MakeLayer(canvas, "JobsLayerBody");
        var page = new JobsAppPage { compact = false, standalone = true };
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        page.OffsetLeft = -460;
        page.OffsetRight = 460;
        page.OffsetTop = -330;
        page.OffsetBottom = 330;
        layer.AddChild(page);
        page.BuildStandalone(() => canvas.QueueFree());
    }

    public static void FillPhoneBody(Control bodyHost, Action refresh = null)
    {
        foreach (var c in bodyHost.GetChildren())
            (c as Node)?.QueueFree();
        var page = new JobsAppPage { compact = true, requestRefresh = refresh };
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        bodyHost.AddChild(page);
        page.BuildPhone();
    }

    private bool built;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        if (!standalone)
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        if (!built && !standalone)
            BuildPhone();
    }

    public override void OnShown() => Rebuild();

    private void BuildPhone()
    {
        if (built)
            return;
        built = true;
        var bg = new ColorRect { Color = new Color(0.96f, 0.93f, 0.88f), MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var (_, box, _) = MakeHeader(new Color(0.55f, 0.38f, 0.24f));
        AddBackAndTitle(box, PhoneData.App("jobs")?.Name ?? "日常兼职", Colors.White);

        var body = new Control { MouseFilter = MouseFilterEnum.Ignore };
        body.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        body.OffsetTop = 100;
        AddChild(body);
        BuildContent(body, phone: true, onClose: null);
        Rebuild();
    }

    private void BuildStandalone(Action onClose)
    {
        if (built)
            return;
        built = true;
        MouseFilter = MouseFilterEnum.Stop;
        var shell = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        shell.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        shell.AddThemeStyleboxOverride("panel", PaperUi.Panel(PaperUi.Paper, radius: 14, border: 1, shadow: 8));
        AddChild(shell);
        BuildContent(shell, phone: false, onClose: onClose);
        Rebuild();
    }

    private void BuildContent(Control host, bool phone, Action onClose)
    {
        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 8);
        if (host is PanelContainer)
            host.AddChild(UiKit.WrapMargin(outer, 18, 14, 18, 14));
        else
        {
            var wrap = UiKit.WrapMargin(outer, phone ? 22 : 18, 12, phone ? 22 : 18, 12);
            wrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            host.AddChild(wrap);
        }

        if (!phone)
            outer.AddChild(MakeLabel("日常兼职 · 生活费", 24, PaperUi.Ink));

        walletLabel = MakeLabel("", compact || phone ? 16 : 18, PaperUi.InkSoft);
        energyLabel = MakeLabel("", compact || phone ? 15 : 17, PaperUi.Muted);
        outer.AddChild(walletLabel);
        outer.AddChild(energyLabel);
        outer.AddChild(MakeLabel("同一份兼职每天一次。做得熟了，工钱会慢慢涨。主线对白不耗精力。", compact || phone ? 13 : 15, PaperUi.Muted));

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, phone ? 520 : 360),
        };
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        outer.AddChild(scroll);
        list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(list);

        feedback = MakeLabel("", compact || phone ? 14 : 16, PaperUi.Accent);
        feedback.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        outer.AddChild(feedback);

        if (onClose != null)
        {
            var close = new Button { Text = "合上" };
            PaperUi.StylePrimaryButton(close, 18);
            close.Pressed += () => onClose();
            outer.AddChild(close);
        }
    }

    private void Rebuild()
    {
        var gm = GameManager.Instance;
        Cultivate.EnsureDay(gm);
        Economy.EnsureWallet(gm);
        Economy.GrantDailyStipend(gm);

        if (walletLabel != null)
            walletLabel.Text = $"{Economy.CurrencyName}  {Economy.LivingAllowance}";
        if (energyLabel != null)
        {
            int em = Cultivate.Data.EnergyMax;
            energyLabel.Text = $"精力 {gm?.Energy ?? em}/{em} · 今日补贴已入账";
        }
        if (list == null)
            return;
        foreach (var c in list.GetChildren())
            c.QueueFree();

        foreach (var job in EconomyData.Jobs.Jobs ?? new System.Collections.Generic.List<EconomyData.JobDef>())
        {
            bool open = Economy.JobOpen(job);
            bool done = Economy.JobDoneToday(job.Id);
            int lv = Economy.JobLevel(job.Id);
            int pay = Economy.PayOf(job);
            string title = !open
                ? $"{job.Name}（走到第 {job.FromChapter} 章后可做）"
                : done
                    ? $"✓ {job.Name} · 今日已做"
                    : $"{job.Name}（精力 {job.Energy} · {Economy.CurrencyName} +{pay} · 熟练 {lv}/{job.MaxLevel}）";
            var btn = new Button
            {
                Text = title,
                Disabled = !open || done,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 42),
            };
            PaperUi.StyleDrawerRow(btn, compact ? 15 : 17);
            var id = job.Id;
            btn.Pressed += () =>
            {
                string msg = Economy.DoJob(GameManager.Instance, id);
                if (feedback != null)
                    feedback.Text = msg;
                Toast(msg.Replace("\n", " "));
                Rebuild();
                requestRefresh?.Invoke();
            };
            list.AddChild(btn);
            list.AddChild(MakeLabel(job.Blurb, compact ? 13 : 14, PaperUi.Muted));
            if (job.Id == "job_bar" && open)
            {
                var sing = new Button
                {
                    Text = SidePlay.BarPaidToday()
                        ? "跟拍上台 · 今晚已结过驻唱费，仍可再唱"
                        : "跟拍上台 · 按拍子唱一晚（可另结生活费）",
                    Alignment = HorizontalAlignment.Left,
                    CustomMinimumSize = new Vector2(0, 40),
                };
                PaperUi.StyleDrawerRow(sing, compact ? 14 : 16);
                sing.Pressed += () => BarSingGame.Show(this, Rebuild);
                list.AddChild(sing);
            }
        }
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        l.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    internal static Control MakeLayer(Node host, string name)
    {
        var layer = new Control { Name = name, MouseFilter = MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        host.AddChild(layer);
        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.72f }, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        layer.AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
                host.QueueFree();
        };
        var esc = new JobsEscClose { Target = host };
        layer.AddChild(esc);
        return layer;
    }
}

/// <summary>生活层浮层的 Esc 关闭：关掉整层 CanvasLayer，而不是只关里面的纸板。</summary>
public partial class JobsEscClose : Node
{
    public Node Target;

    public override void _UnhandledInput(InputEvent @event)
    {
        bool esc = @event.IsActionPressed("ui_cancel")
            || (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape);
        if (!esc)
            return;
        GetViewport().SetInputAsHandled();
        Target?.QueueFree();
    }
}

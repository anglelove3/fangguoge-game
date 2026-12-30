using Godot;
using System;

/// <summary>
/// 设置界面（第十一轮重做）
///
/// 【原来什么样 / 为什么改】
/// 旧版只有一个"全屏"勾选框，而且是本地临时生效——关掉游戏就忘（试玩反馈 C3）。
/// 现在四项都能调、并且会存进 user://settings.cfg，下次开机自动恢复：
///   音乐音量 / 音效音量 / 文字速度 / 自动播放速度 + 全屏
///
/// 【知识点 - 代码搭 UI】
/// 整个界面都是 new 出来再 AddChild 挂上去的，场景文件里只留一个空壳。
/// 好处：改布局不用在编辑器里拖，看代码就知道长什么样；
/// 这套写法在本项目里已经用过很多次（ChatOverlay、ConfirmHost 都是这么搭的）。
///
/// 【文案在哪】
/// 所有中文字都来自 data/text/ui_text.json 的 settings.* 键，改字不用碰代码。
/// </summary>
public partial class Settings : Control
{
    private const float CardWidth = 900f;

    // 纸片上的字色（和选项面板同一套暖褐色）
    private static readonly Color InkNormal = new(0.3f, 0.2f, 0.12f);
    private static readonly Color InkFaint = new(0.45f, 0.34f, 0.22f, 0.85f);

    public override void _Ready()
    {
        BuildBackground();

        // ---- 居中的"纸片"卡片 ----
        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);

        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", MakePaper());
        float viewH = GetViewportRect().Size.Y;
        float cardH = Mathf.Clamp(viewH - 72f, 520f, 980f);
        card.CustomMinimumSize = new Vector2(CardWidth, cardH);
        center.AddChild(card);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 56);
        margin.AddThemeConstantOverride("margin_right", 56);
        margin.AddThemeConstantOverride("margin_top", 40);
        margin.AddThemeConstantOverride("margin_bottom", 36);
        card.AddChild(margin);

        // 内容越加越长，整列放进可滚容器，矮窗口也够得到最下面的按钮
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        margin.AddChild(scroll);

        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 22);
        scroll.AddChild(box);

        // ---- 标题 ----
        var title = new Label
        {
            Text = DataStore.Text("settings.title"),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        title.AddThemeFontSizeOverride("font_size", 44);
        title.AddThemeColorOverride("font_color", InkNormal);
        box.AddChild(title);

        box.AddChild(MakeLine());

        // ---- 滑条（按声音 / 文字与显示 / 玩法分组） ----
        var gs = GameSettings.Instance;
        AddSection(box, DataStore.Text("settings.sec_sound"));
        AddSliderRow(box, DataStore.Text("settings.music"), gs.MusicVolume, value =>
        {
            gs.MusicVolume = value;
            AudioManager.Instance?.RefreshVolumes();
        });
        AddSliderRow(box, DataStore.Text("settings.sfx"), gs.SfxVolume, value =>
        {
            gs.SfxVolume = value;
        });
        AddSliderRow(box, DataStore.Text("settings.ambience"), gs.AmbienceVolume, value =>
        {
            gs.AmbienceVolume = value;
            AudioManager.Instance?.RefreshVolumes();
        });
        var ambienceMute = new CheckButton
        {
            Text = DataStore.Text("settings.ambience_mute"),
            ButtonPressed = gs.AmbienceMuted,
        };
        ambienceMute.AddThemeFontSizeOverride("font_size", 26);
        ambienceMute.AddThemeColorOverride("font_color", InkNormal);
        ambienceMute.Toggled += pressed =>
        {
            gs.AmbienceMuted = pressed;
            gs.Save();
            AudioManager.Instance?.RefreshVolumes();
        };
        box.AddChild(ambienceMute);
        AddSection(box, DataStore.Text("settings.sec_text"));
        AddSliderRow(box, DataStore.Text("settings.dialog_alpha"), (gs.DialogAlpha - 0.55f) / 0.45f, value =>
        {
            gs.DialogAlpha = 0.55f + value * 0.45f;
            DialogueManager.Instance?.DialogueBoxNode?.ApplyDialogAlpha();
        });
        AddSliderRow(box, DataStore.Text("settings.text_speed"), gs.TextSpeed, value =>
        {
            gs.TextSpeed = value;
            RestartPreview();
        });
        AddSliderRow(box, DataStore.Text("settings.auto_speed"), gs.AutoSpeed, value =>
        {
            gs.AutoSpeed = value;
        });
        // 第三轮：文字大小（0.85 ~ 1.35，中间值 1.0）
        AddSliderRow(box, DataStore.Text("settings.text_scale"),
            Mathf.InverseLerp(0.85f, 1.35f, gs.TextScale), value =>
        {
            gs.TextScale = Mathf.Lerp(0.85f, 1.35f, value);
            RestartPreview();
        });

        // 实时预览：调文字速度/大小时，这行示例立刻按新参数重打一遍——不用进章节试
        previewLabel = new Label
        {
            Text = DataStore.Text("settings.preview_text"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        previewLabel.AddThemeColorOverride("font_color", InkFaint);
        box.AddChild(previewLabel);
        RestartPreview();

        // ---- 全屏开关 ----
        AddSection(box, DataStore.Text("settings.sec_play"));
        var fullscreen = new CheckButton
        {
            Text = DataStore.Text("settings.fullscreen"),
            ButtonPressed = gs.Fullscreen,
        };
        fullscreen.AddThemeFontSizeOverride("font_size", 26);
        fullscreen.AddThemeColorOverride("font_color", InkNormal);
        fullscreen.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        fullscreen.Toggled += pressed =>
        {
            gs.Fullscreen = pressed;
            gs.ApplyWindowMode();
            gs.Save();
        };
        box.AddChild(fullscreen);

        var windowed = new CheckButton
        {
            Text = DataStore.Text("settings.windowed"),
            ButtonPressed = !gs.Fullscreen,
        };
        windowed.AddThemeFontSizeOverride("font_size", 26);
        windowed.AddThemeColorOverride("font_color", InkNormal);
        windowed.AddThemeColorOverride("font_pressed_color", InkNormal);
        windowed.AddThemeColorOverride("font_hover_color", InkNormal);
        windowed.AddThemeColorOverride("font_focus_color", InkNormal);
        windowed.Toggled += pressed =>
        {
            if (!pressed)
                return;
            gs.Fullscreen = false;
            fullscreen.ButtonPressed = false;
            gs.ApplyWindowMode();
            gs.Save();
        };
        box.AddChild(windowed);

        var resLabel = new Label { Text = DataStore.Text("settings.resolution") };
        resLabel.AddThemeFontSizeOverride("font_size", 22);
        resLabel.AddThemeColorOverride("font_color", InkNormal);
        box.AddChild(resLabel);
        var resPick = new OptionButton { FocusMode = FocusModeEnum.All };
        resPick.AddItem("1280 × 720", 0);
        resPick.AddItem("1600 × 900", 1);
        resPick.AddItem("1920 × 1080", 2);
        resPick.Selected = gs.WindowWidth >= 1920 ? 2 : gs.WindowWidth >= 1600 ? 1 : 0;
        resPick.ItemSelected += idx =>
        {
            (gs.WindowWidth, gs.WindowHeight) = idx switch
            {
                2 => (1920, 1080),
                1 => (1600, 900),
                _ => (1280, 720),
            };
            gs.Fullscreen = false;
            fullscreen.ButtonPressed = false;
            windowed.ButtonPressed = true;
            gs.ApplyWindowMode();
            gs.Save();
        };
        box.AddChild(resPick);

        // 自动播放默认打开（懒人福音：进对白自己走，Tab 随时能关）
        var autoDefault = new CheckButton
        {
            Text = DataStore.Text("settings.auto_default"),
            ButtonPressed = gs.AutoDefault,
        };
        autoDefault.AddThemeFontSizeOverride("font_size", 26);
        autoDefault.AddThemeColorOverride("font_color", InkNormal);
        autoDefault.Toggled += pressed =>
        {
            gs.AutoDefault = pressed;
            gs.Save();
        };
        box.AddChild(autoDefault);

        // 减弱动效：震屏/弹跳一关，世界安静下来
        var reduceMotion = new CheckButton
        {
            Text = DataStore.Text("settings.reduce_motion"),
            ButtonPressed = gs.ReduceMotion,
        };
        reduceMotion.AddThemeFontSizeOverride("font_size", 26);
        reduceMotion.AddThemeColorOverride("font_color", InkNormal);
        reduceMotion.Toggled += pressed =>
        {
            gs.ReduceMotion = pressed;
            gs.Save();
        };
        box.AddChild(reduceMotion);

        var showcaseHints = new CheckButton
        {
            Text = DataStore.Text("settings.showcase_hints"),
            ButtonPressed = gs.ShowcaseHints,
        };
        showcaseHints.AddThemeFontSizeOverride("font_size", 26);
        showcaseHints.AddThemeColorOverride("font_color", InkNormal);
        showcaseHints.Toggled += pressed =>
        {
            gs.ShowcaseHints = pressed;
            gs.Save();
        };
        box.AddChild(showcaseHints);

        // E3：一键开演示旁白（比翻开关更醒目）
        var demoOn = new Button { Text = "一键开启作品集演示旁白" };
        PaperUi.StylePrimaryButton(demoOn, 22);
        demoOn.Pressed += () =>
        {
            gs.ShowcaseHints = true;
            gs.SoftFeedback = true;
            gs.Save();
            showcaseHints.ButtonPressed = true;
            DialogueManager.Instance?.ShowMetaToast("作品集演示", "结构/组件旁白已开。主菜单「90 秒演示轨」可按分镜跳。");
        };
        box.AddChild(demoOn);

        var charLive2d = new CheckButton
        {
            Text = "角色 Live2D",
            ButtonPressed = gs.EnableCharacterLive2D,
        };
        charLive2d.AddThemeFontSizeOverride("font_size", 26);
        charLive2d.AddThemeColorOverride("font_color", InkNormal);
        charLive2d.Toggled += pressed =>
        {
            gs.EnableCharacterLive2D = pressed;
            gs.Save();
        };
        box.AddChild(charLive2d);
        var live2dHint = new Label
        {
            Text = DataStore.Text("settings.character_live2d"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        live2dHint.AddThemeFontSizeOverride("font_size", 18);
        live2dHint.AddThemeColorOverride("font_color", InkFaint);
        box.AddChild(live2dHint);

        var softFeedback = new CheckButton
        {
            Text = DataStore.Text("settings.soft_feedback"),
            ButtonPressed = gs.SoftFeedback,
        };
        softFeedback.AddThemeFontSizeOverride("font_size", 26);
        softFeedback.AddThemeColorOverride("font_color", InkNormal);
        softFeedback.Toggled += pressed =>
        {
            gs.SoftFeedback = pressed;
            gs.Save();
        };
        box.AddChild(softFeedback);

        // ---- 开发者选项：章节直达（第三轮试玩请求）----
        // 只在这里放一个入口，真正的章表复用 ChapterJump（它和主菜单共用同一份章名/路径，
        // 避免又出现"两份表对不上"的老问题）。跳章只切场景，不带存档数值——
        // 拿来验收某一章的演出/美术足够，不用从头再打一遍。
        box.AddChild(MakeLine());
        var devTitle = new Label { Text = "开发者选项" };
        devTitle.AddThemeFontSizeOverride("font_size", 20);
        devTitle.AddThemeColorOverride("font_color", new Color(0.62f, 0.42f, 0.22f, 0.9f));
        box.AddChild(devTitle);

        var jump = new Button
        {
            Text = "章节直达 · 选一章开始测试",
            CustomMinimumSize = new Vector2(320, 52),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        jump.AddThemeFontSizeOverride("font_size", 21);
        jump.AddThemeColorOverride("font_color", InkNormal);
        jump.AddThemeColorOverride("font_hover_color", new Color(0.2f, 0.12f, 0.05f));
        jump.AddThemeStyleboxOverride("normal", MakeButtonPaper(new Color(0.90f, 0.82f, 0.68f), 5));
        jump.AddThemeStyleboxOverride("hover", MakeButtonPaper(new Color(0.97f, 0.88f, 0.72f), 10));
        jump.AddThemeStyleboxOverride("pressed", MakeButtonPaper(new Color(0.80f, 0.65f, 0.46f), 2));
        jump.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        jump.Pressed += () => ChapterJump.ShowPanel(this, ChapterJump.LastChapter);
        box.AddChild(jump);

        var devTip = new Label
        {
            Text = "跳章只切换场景，不读取存档进度（好感/物品沿用当前内存）。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        devTip.AddThemeFontSizeOverride("font_size", 16);
        devTip.AddThemeColorOverride("font_color", InkFaint);
        box.AddChild(devTip);

        // ---- 操作一览：功能都做了，得让人知道（S/H 以前只写在仓库说明里）----
        box.AddChild(MakeLine());
        var keysTitle = new Label { Text = DataStore.Text("settings.keys_title") };
        keysTitle.AddThemeFontSizeOverride("font_size", 20);
        keysTitle.AddThemeColorOverride("font_color", new Color(0.62f, 0.42f, 0.22f, 0.9f));
        box.AddChild(keysTitle);

        var keys = new Label
        {
            Text = DataStore.Text("settings.keys_body"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        keys.AddThemeFontSizeOverride("font_size", 19);
        keys.AddThemeColorOverride("font_color", InkNormal);
        box.AddChild(keys);

        // ---- 试玩反馈：把版本/进度复制好，再打开反馈页，玩家粘贴就能提交 ----
        var feedback = new Button
        {
            Text = DataStore.Text("settings.feedback"),
            CustomMinimumSize = new Vector2(320, 52),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        feedback.AddThemeFontSizeOverride("font_size", 21);
        feedback.AddThemeColorOverride("font_color", InkNormal);
        feedback.AddThemeColorOverride("font_hover_color", new Color(0.2f, 0.12f, 0.05f));
        feedback.AddThemeStyleboxOverride("normal", MakeButtonPaper(new Color(0.90f, 0.82f, 0.68f), 5));
        feedback.AddThemeStyleboxOverride("hover", MakeButtonPaper(new Color(0.97f, 0.88f, 0.72f), 10));
        feedback.AddThemeStyleboxOverride("pressed", MakeButtonPaper(new Color(0.80f, 0.65f, 0.46f), 2));
        feedback.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        feedback.Pressed += () =>
        {
            var gm = GameManager.Instance;
            string info = $"《开始懂了》试玩版 v{GameSettings.Version} 反馈\n"
                + $"进度：最远章节 {gm?.FurthestChapter ?? 0}，成长 {gm?.Growth ?? 0}\n"
                + $"系统：{OS.GetName()} {OS.GetVersion()}\n"
                + "遇到的问题（写在这行下面）：\n";
            DisplayServer.ClipboardSet(info);
            OS.ShellOpen("https://github.com/anglelove3/fangguoge-demo/issues");
            feedback.Text = DataStore.Text("settings.feedback_done");
        };
        box.AddChild(feedback);

        // ---- 诊断包：把存档/设置/槽位复制一份到 user://diagnostics 并打开文件夹 ----
        // 玩家报问题时把这一包发回来，进度、设置、槽位都在，定位不用靠猜。
        var diag = new Button
        {
            Text = DataStore.Text("settings.diag"),
            CustomMinimumSize = new Vector2(320, 52),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        diag.AddThemeFontSizeOverride("font_size", 21);
        diag.AddThemeColorOverride("font_color", InkNormal);
        diag.AddThemeColorOverride("font_hover_color", new Color(0.2f, 0.12f, 0.05f));
        diag.AddThemeStyleboxOverride("normal", MakeButtonPaper(new Color(0.90f, 0.82f, 0.68f), 5));
        diag.AddThemeStyleboxOverride("hover", MakeButtonPaper(new Color(0.97f, 0.88f, 0.72f), 10));
        diag.AddThemeStyleboxOverride("pressed", MakeButtonPaper(new Color(0.80f, 0.65f, 0.46f), 2));
        diag.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        diag.Pressed += () =>
        {
            var gm = GameManager.Instance;
            gm?.SaveGame(); // 先落盘，导出的才是这一秒的进度
            string dir = "user://diagnostics";
            DirAccess.MakeDirRecursiveAbsolute(dir);

            string summary = "《开始懂了》诊断包\n"
                + $"版本：v{GameSettings.Version}\n"
                + $"导出时间：{Time.GetDatetimeStringFromSystem()}\n"
                + $"进度：最远章节 {gm?.FurthestChapter ?? 0}，成长 {gm?.Growth ?? 0}（{gm?.GrowthStageTitle ?? ""}）\n"
                + $"系统：{OS.GetName()} {OS.GetVersion()}\n"
                + "反馈时把整个 diagnostics 文件夹发给开发者，并简单说一句问题出在哪一章、点了什么。\n";
            using (var f = FileAccess.Open(dir + "/说明.txt", FileAccess.ModeFlags.Write))
                f?.StoreString(summary);

            CopyIfExists("user://savegame.json", dir + "/savegame.json");
            CopyIfExists("user://settings.cfg", dir + "/settings.cfg");
            for (int s = 1; s <= 3; s++)
                CopyIfExists($"user://savegame_slot{s}.json", dir + $"/savegame_slot{s}.json");

            diag.Text = DataStore.Text("settings.diag_done");
            OS.ShellOpen(ProjectSettings.GlobalizePath(dir));
        };
        box.AddChild(diag);

        // ---- 恢复默认：调乱了不用重装，一键回到出厂样子（存档不动） ----
        var reset = new Button
        {
            Text = DataStore.Text("settings.reset"),
            CustomMinimumSize = new Vector2(320, 52),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        reset.AddThemeFontSizeOverride("font_size", 21);
        reset.AddThemeColorOverride("font_color", InkNormal);
        reset.AddThemeColorOverride("font_hover_color", new Color(0.2f, 0.12f, 0.05f));
        reset.AddThemeStyleboxOverride("normal", MakeButtonPaper(new Color(0.90f, 0.82f, 0.68f), 5));
        reset.AddThemeStyleboxOverride("hover", MakeButtonPaper(new Color(0.97f, 0.88f, 0.72f), 10));
        reset.AddThemeStyleboxOverride("pressed", MakeButtonPaper(new Color(0.80f, 0.65f, 0.46f), 2));
        reset.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        reset.Pressed += () => ConfirmHost.Ask("settings.reset_title", "settings.reset_body", () =>
        {
            gs.MusicVolume = 0.7f;
            gs.SfxVolume = 1.0f;
            gs.AmbienceVolume = 1.0f;
            gs.AmbienceMuted = false;
            gs.DialogAlpha = 1.0f;
            gs.TextSpeed = 0.45f;
            gs.AutoSpeed = 0.5f;
            gs.TextScale = 1.0f;
            gs.Fullscreen = false;
            gs.WindowWidth = 1280;
            gs.WindowHeight = 720;
            gs.AutoDefault = false;
            gs.ReduceMotion = false;
            gs.ShowcaseHints = false;
            gs.AllowSampleLive2D = false;
            gs.EnableCharacterLive2D = true;
            gs.SoftFeedback = true;
            gs.Save();
            gs.ApplyWindowMode();
            AudioManager.Instance?.RefreshVolumes();
            DialogueManager.Instance?.DialogueBoxNode?.ApplyDialogAlpha();
            GetTree().ReloadCurrentScene(); // 滑条/开关都按新值重摆一遍
        }, null, "settings.reset_ok", "settings.reset_cancel");
        box.AddChild(reset);

        // ---- 小提示 + 返回 ----
        var tip = new Label
        {
            Text = DataStore.Text("settings.tip"),
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        tip.AddThemeFontSizeOverride("font_size", 18);
        tip.AddThemeColorOverride("font_color", InkFaint);
        box.AddChild(tip);

        var back = new Button
        {
            Text = DataStore.Text("settings.back"),
            CustomMinimumSize = new Vector2(320, 58),
        };
        back.AddThemeFontSizeOverride("font_size", 24);
        back.AddThemeColorOverride("font_color", InkNormal);
        back.AddThemeColorOverride("font_hover_color", new Color(0.2f, 0.12f, 0.05f));
        back.AddThemeStyleboxOverride("normal", MakeButtonPaper(new Color(0.945f, 0.855f, 0.718f), 6));
        back.AddThemeStyleboxOverride("hover", MakeButtonPaper(new Color(1f, 0.913f, 0.788f), 11));
        back.AddThemeStyleboxOverride("pressed", MakeButtonPaper(new Color(0.82f, 0.66f, 0.47f), 3));
        back.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        back.Pressed += OnBackPressed;
        box.AddChild(back);
        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18) });

        // 滑条的落盘挂在各自的 DragEnded 上（见 AddSliderRow），这里不用统一处理

        UiSounds.WireAll(this);
        GD.Print("[设置界面] 已加载");
    }

    /// <summary>分组小标题（声音 / 文字与显示 / 玩法……）</summary>
    private static void AddSection(VBoxContainer parent, string text)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", 20);
        l.AddThemeColorOverride("font_color", new Color(0.62f, 0.42f, 0.22f, 0.9f));
        parent.AddChild(l);
    }

    // ==================== 一行滑条 ====================

    /// <summary>
    /// 加一行"名称 ——— 滑条 ——— 数值"，改动立刻写进 GameSettings 并存档。
    /// </summary>
    private void AddSliderRow(VBoxContainer parent, string label, float startValue, Action<float> apply)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 22);
        parent.AddChild(row);

        var name = new Label
        {
            Text = label,
            CustomMinimumSize = new Vector2(200, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        name.AddThemeFontSizeOverride("font_size", 24);
        name.AddThemeColorOverride("font_color", InkNormal);
        row.AddChild(name);

        var slider = new HSlider
        {
            MinValue = 0,
            MaxValue = 1,
            Step = 0.01,
            Value = startValue,
            CustomMinimumSize = new Vector2(440, 40),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        slider.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(slider);

        var value = new Label
        {
            Text = Percent(startValue),
            CustomMinimumSize = new Vector2(96, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        value.AddThemeFontSizeOverride("font_size", 22);
        value.AddThemeColorOverride("font_color", InkFaint);
        row.AddChild(value);

        // 拖动过程只更新显示和内存里的值，落盘放到松手之后（ValueChanged 一路都在触发，别每次都写文件）
        slider.DragEnded += _ => GameSettings.Instance?.Save();
        slider.ValueChanged += newValue =>
        {
            apply((float)newValue);
            value.Text = Percent((float)newValue);
        };
    }

    private static string Percent(float v) => $"{Mathf.RoundToInt(v * 100f)}%";

    /// <summary>诊断包用：源文件在就整份复制过去</summary>
    private static void CopyIfExists(string from, string to)
    {
        if (!FileAccess.FileExists(from))
            return;
        using var src = FileAccess.Open(from, FileAccess.ModeFlags.Read);
        if (src == null)
            return;
        using var dst = FileAccess.Open(to, FileAccess.ModeFlags.Write);
        dst?.StoreString(src.GetAsText());
    }

    // ==================== 实时预览 ====================

    private Label previewLabel;
    private float previewShown;
    private float previewHold;

    /// <summary>按当前文字速度/大小把预览行从头打一遍</summary>
    private void RestartPreview()
    {
        if (previewLabel == null)
            return;
        var gs = GameSettings.Instance;
        previewLabel.AddThemeFontSizeOverride("font_size", (int)(26f * (gs?.TextScale ?? 1f)));
        previewShown = 0f;
        previewHold = 0f;
        previewLabel.VisibleCharacters = 0;
    }

    public override void _Process(double delta)
    {
        if (previewLabel == null)
            return;
        int total = previewLabel.Text.Length;
        if (previewShown < total)
        {
            previewShown += (GameSettings.Instance?.CharsPerSecond ?? 28f) * (float)delta;
            previewLabel.VisibleCharacters = Mathf.Min((int)previewShown, total);
        }
        else
        {
            // 打完停一会儿，再重打——玩家慢慢拖滑条也能看清差别
            previewHold += (float)delta;
            if (previewHold > 2.2f)
                RestartPreview();
        }
    }

    // ==================== 小工具 ====================

    private void BuildBackground()
    {
        var bg = new ColorRect { Color = new Color(0.09f, 0.075f, 0.11f) };
        bg.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(bg);

        // 左上角一点点暖光，免得整屏死黑
        var glow = new ColorRect
        {
            Color = new Color(0.98f, 0.86f, 0.66f, 0.05f),
            OffsetLeft = -200,
            OffsetTop = -260,
            OffsetRight = 900,
            OffsetBottom = 520,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(glow);
    }

    /// <summary>标题下面那条细细的分隔线</summary>
    private static Control MakeLine()
    {
        var line = new ColorRect
        {
            Color = new Color(0.3f, 0.2f, 0.12f, 0.18f),
            CustomMinimumSize = new Vector2(0, 2),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        line.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return line;
    }

    private static StyleBoxFlat MakePaper()
    {
        var sb = new StyleBoxFlat { BgColor = new Color(0.95f, 0.91f, 0.82f, 0.97f) };
        sb.SetCornerRadiusAll(22);
        sb.CornerDetail = 22;
        sb.BorderWidthLeft = sb.BorderWidthTop = sb.BorderWidthRight = sb.BorderWidthBottom = 1;
        sb.BorderColor = new Color(1f, 0.96f, 0.88f, 0.5f);
        sb.ShadowColor = new Color(0.1f, 0.06f, 0.02f, 0.5f);
        sb.ShadowSize = 20;
        sb.ShadowOffset = new Vector2(0, 8);
        return sb;
    }

    private static StyleBoxFlat MakeButtonPaper(Color bg, int shadow)
    {
        var sb = new StyleBoxFlat { BgColor = bg };
        sb.SetCornerRadiusAll(16);
        sb.CornerDetail = 16;
        sb.ShadowColor = new Color(0.22f, 0.12f, 0.05f, 0.35f);
        sb.ShadowSize = shadow;
        sb.ShadowOffset = new Vector2(0, 3);
        sb.ContentMarginLeft = sb.ContentMarginRight = 30;
        sb.ContentMarginTop = sb.ContentMarginBottom = 14;
        return sb;
    }

    /// <summary>返回主菜单（改动已经实时存进 settings.cfg，不用再点"保存"）</summary>
    private void OnBackPressed()
    {
        GameSettings.Instance?.Save();
        GameManager.Instance.ChangeSceneWithTransition("res://scenes/main_menu/main_menu.tscn");
    }
}

using Godot;
using System;

/// <summary>
/// 游戏设置（自动加载单例）—— 负责把玩家调好的设置存到硬盘、下次开机自动恢复
///
/// 【知识点 - ConfigFile（Godot 自带的配置文件工具）】
/// 不用自己手写 JSON：
///   cfg.Save("user://settings.cfg")  → 写文件
///   cfg.Load(path)                   → 读文件（文件不存在会返回错误，我们忽略即可）
/// user:// 指向用户的存档目录（和 savegame.json 同一个文件夹）。
///
/// 【为什么数值用 0~1】
/// 界面上滑条是 0~1，落到音频上换算成分贝（dB）：
///   Mathf.LinearToDb(0) = 负无穷（静音），LinearToDb(1) = 0dB（原音量）。
/// 这样"音量拉到底"才是真的没声音，而不是"很小声"。
/// </summary>
public partial class GameSettings : Node
{
    public static GameSettings Instance { get; private set; }

    private const string ConfigPath = "user://settings.cfg";
    private const string Section = "settings";

    // ---------- 可调项（0~1） ----------

    /// <summary>音乐音量（默认 0.7：原 DEMO 的 BGM 音量偏大，压一点更好听）</summary>
    public float MusicVolume { get; set; } = 0.7f;

    /// <summary>音效音量</summary>
    public float SfxVolume { get; set; } = 1.0f;

    /// <summary>环境音音量（第四轨：雨声/风声/江水底噪，独立于音效）</summary>
    public float AmbienceVolume { get; set; } = 1.0f;

    /// <summary>关闭环境音：滑条仍记住上次音量，打开后立刻恢复</summary>
    public bool AmbienceMuted { get; set; } = false;

    /// <summary>对话框底板不透明度（0.55~1：纸感场景里有人喜欢更透）</summary>
    public float DialogAlpha { get; set; } = 1.0f;

    /// <summary>减弱动效：关掉震屏、弹跳这类动静大的动画（晕动效的玩家用）</summary>
    public bool ReduceMotion { get; set; } = false;

    /// <summary>作品集演示：本幕结构 / 组件旁白每次进章都提，不记「已看过」</summary>
    public bool ShowcaseHints { get; set; } = false;

    /// <summary>
    /// 允许冷场旁观者使用官方样例 Live2D（Haru/Mao）。默认关，避免串戏；
    /// 正式 `.model3.json` 不走此开关。开发按 F10 切换。
    /// </summary>
    public bool AllowSampleLive2D { get; set; } = false;

    /// <summary>
    /// 江晚萤/陆洵正式 Live2D：有模型时在冷场/对白/同框启用。默认开；关则强制 L2/静帧。
    /// </summary>
    public bool EnableCharacterLive2D { get; set; } = true;

    /// <summary>软反馈：重要选择后用心跳灯色暗示「有分量」，不飘好感数字（默开；可关）</summary>
    public bool SoftFeedback { get; set; } = true;

    /// <summary>全游戏唯一的版本号来源（project.godot 的 config/version；反馈文案/诊断包都从这里读，别再各写一份）</summary>
    public static string Version => ProjectSettings.GetSetting("application/config/version", "dev").AsString();

    /// <summary>文字速度（0 = 很慢，1 = 很快）→ 每秒 12~60 个字</summary>
    public float TextSpeed { get; set; } = 0.45f;

    /// <summary>自动播放停留速度（0 = 慢读，1 = 快读）</summary>
    public float AutoSpeed { get; set; } = 0.5f;

    /// <summary>全屏</summary>
    public bool Fullscreen { get; set; } = false;

    /// <summary>窗口宽度预设（窗口化时生效）</summary>
    public int WindowWidth { get; set; } = 1280;

    /// <summary>窗口高度预设（窗口化时生效）</summary>
    public int WindowHeight { get; set; } = 720;

    /// <summary>自动播放默认打开（进了对白就自己往下走；Tab 随时可关，只管"默认")</summary>
    public bool AutoDefault { get; set; } = false;

    /// <summary>文字大小（0.85~1.35，第三轮：玩家反馈字小看不清）</summary>
    public float TextScale { get; set; } = 1.0f;

    /// <summary>按文字大小设置换算字号（选项 / 手机主文 / 冷场状态栏共用）</summary>
    public static int ScaledFont(int baseSize)
    {
        float scale = Instance?.TextScale ?? 1.0f;
        return Math.Max(12, (int)(baseSize * scale));
    }

    /// <summary>文字速度换算成"每秒几个字"（打字机用）</summary>
    public float CharsPerSecond => Mathf.Lerp(12f, 60f, Mathf.Clamp(TextSpeed, 0f, 1f));

    /// <summary>自动播放：读完一句该停多久（按字数估算，再乘上玩家的快慢偏好）</summary>
    public double AutoAdvanceDelay(int charCount)
    {
        float perChar = Mathf.Lerp(0.16f, 0.05f, Mathf.Clamp(AutoSpeed, 0f, 1f));
        return Mathf.Clamp(0.9 + charCount * perChar, 1.2, 8.0);
    }

    /// <summary>音乐音量对应的分贝（BGM 基础音量 -14dB，再乘上玩家设置）</summary>
    public float MusicDb(float baseDb = -14f) => baseDb + Mathf.LinearToDb(Mathf.Max(0.0001f, MusicVolume));

    /// <summary>音效音量对应的分贝</summary>
    public float SfxDb(float baseDb = -10f) => baseDb + Mathf.LinearToDb(Mathf.Max(0.0001f, SfxVolume));

    public override void _Ready()
    {
        Instance = this;
        Load();
        ApplyWindowMode();
        GD.Print($"[设置] 已加载：音乐 {MusicVolume:F2} / 音效 {SfxVolume:F2} / 语速 {TextSpeed:F2}");
    }

    /// <summary>从硬盘读设置（第一次运行没有文件 = 用默认值）</summary>
    public void Load()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(ConfigPath) != Error.Ok)
            return;

        MusicVolume = (float)cfg.GetValue(Section, "music", MusicVolume);
        SfxVolume = (float)cfg.GetValue(Section, "sfx", SfxVolume);
        AmbienceVolume = (float)cfg.GetValue(Section, "ambience", AmbienceVolume);
        AmbienceMuted = (bool)cfg.GetValue(Section, "ambience_muted", AmbienceMuted);
        DialogAlpha = Mathf.Clamp((float)cfg.GetValue(Section, "dialog_alpha", DialogAlpha), 0.55f, 1f);
        ReduceMotion = (bool)cfg.GetValue(Section, "reduce_motion", ReduceMotion);
        ShowcaseHints = (bool)cfg.GetValue(Section, "showcase_hints", ShowcaseHints);
        AllowSampleLive2D = (bool)cfg.GetValue(Section, "allow_sample_live2d", AllowSampleLive2D);
        EnableCharacterLive2D = (bool)cfg.GetValue(Section, "enable_character_live2d", EnableCharacterLive2D);
        SoftFeedback = (bool)cfg.GetValue(Section, "soft_feedback", SoftFeedback);
        TextSpeed = (float)cfg.GetValue(Section, "text_speed", TextSpeed);
        TextScale = Mathf.Clamp((float)cfg.GetValue(Section, "text_scale", TextScale), 0.85f, 1.35f);
        AutoSpeed = (float)cfg.GetValue(Section, "auto_speed", AutoSpeed);
        Fullscreen = (bool)cfg.GetValue(Section, "fullscreen", Fullscreen);
        WindowWidth = (int)cfg.GetValue(Section, "window_width", WindowWidth);
        WindowHeight = (int)cfg.GetValue(Section, "window_height", WindowHeight);
        AutoDefault = (bool)cfg.GetValue(Section, "auto_default", AutoDefault);
    }

    /// <summary>把当前设置写回硬盘（设置页每次改动都会调用）</summary>
    public void Save()
    {
        var cfg = new ConfigFile();
        cfg.SetValue(Section, "music", MusicVolume);
        cfg.SetValue(Section, "sfx", SfxVolume);
        cfg.SetValue(Section, "ambience", AmbienceVolume);
        cfg.SetValue(Section, "ambience_muted", AmbienceMuted);
        cfg.SetValue(Section, "dialog_alpha", DialogAlpha);
        cfg.SetValue(Section, "reduce_motion", ReduceMotion);
        cfg.SetValue(Section, "showcase_hints", ShowcaseHints);
        cfg.SetValue(Section, "allow_sample_live2d", AllowSampleLive2D);
        cfg.SetValue(Section, "enable_character_live2d", EnableCharacterLive2D);
        cfg.SetValue(Section, "soft_feedback", SoftFeedback);
        cfg.SetValue(Section, "text_speed", TextSpeed);
        cfg.SetValue(Section, "text_scale", TextScale);
        cfg.SetValue(Section, "auto_speed", AutoSpeed);
        cfg.SetValue(Section, "fullscreen", Fullscreen);
        cfg.SetValue(Section, "window_width", WindowWidth);
        cfg.SetValue(Section, "window_height", WindowHeight);
        cfg.SetValue(Section, "auto_default", AutoDefault);

        var err = cfg.Save(ConfigPath);
        if (err != Error.Ok)
            GD.PrintErr($"[设置] 保存失败：{err}");
    }

    /// <summary>应用窗口模式（启动时 + 设置页切换时）</summary>
    public void ApplyWindowMode()
    {
        if (Fullscreen)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            return;
        }
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        int w = WindowWidth > 0 ? WindowWidth : 1280;
        int h = WindowHeight > 0 ? WindowHeight : 720;
        DisplayServer.WindowSetSize(new Vector2I(w, h));
    }
}

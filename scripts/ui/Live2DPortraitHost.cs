using Godot;
using System;
using System.Linq;

/// <summary>
/// 通用 Live2D / L2 立绘槽（冷场旁观者、对白圆头像、同框迷你脸共用）。
/// 正式角色模型见 CharacterLive2D；样例 Haru/Mao 仅 F10 演示。
/// </summary>
public partial class Live2DPortraitHost : Control
{
    public const string SampleHerModel = "res://assets/live2d/haru/Haru.model3.json";
    public const string SampleHimModel = "res://assets/live2d/mao/Mao.model3.json";

    /// <summary>兼容旧名。</summary>
    public const string DefaultHerModel = SampleHerModel;
    public const string DefaultHimModel = SampleHimModel;

    public enum Framing
    {
        /// <summary>冷场纸笺半身</summary>
        PaperBust,
        /// <summary>对白圆形头像：更近、偏脸</summary>
        CircleAvatar,
        /// <summary>同框迷你脸</summary>
        MiniStamp,
    }

    public float FaceSign { get; set; } = 1f;
    public Framing Shot { get; set; } = Framing.PaperBust;
    public bool UsingLive2D { get; private set; }
    public string MountedModelPath { get; private set; } = "";

    private PortraitSkeleton fallback;
    private GDCubismUserModelCS cubism;
    private Node2D cubismNode;
    private SubViewportContainer vpc;
    private SubViewport viewport;
    private string[] expressions = Array.Empty<string>();
    private string currentExpr = "";
    private bool lastReduce;
    private Tween pulseParamTw;

    public Texture2D Texture
    {
        get => fallback?.Texture;
        set
        {
            if (fallback != null)
                fallback.Texture = value;
        }
    }

    public Color PicModulate
    {
        get => fallback?.PicModulate ?? Colors.White;
        set
        {
            if (fallback != null)
                fallback.PicModulate = value;
            if (cubismNode != null && GodotObject.IsInstanceValid(cubismNode))
                cubismNode.Modulate = value;
        }
    }

    public static bool CubismReady()
    {
        if (!ClassDB.ClassExists("GDCubismUserModel"))
            return false;

        string core = OS.GetName() switch
        {
            "Windows" => "res://addons/gd_cubism/bin/windows/x86_64/Live2DCubismCore.dll",
            "macOS" => "res://addons/gd_cubism/bin/macos/libLive2DCubismCore.dylib",
            "Linux" => "res://addons/gd_cubism/bin/linux/x86_64/libLive2DCubismCore.so",
            _ => "",
        };
        return string.IsNullOrEmpty(core) || FileAccess.FileExists(core);
    }

    public static bool IsSampleModel(string path)
    {
        if (string.IsNullOrEmpty(path))
            return false;
        return path.Contains("/live2d/haru/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/live2d/mao/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>正式角色模型始终可启用；样例仅当 AllowSampleLive2D。</summary>
    public static bool ShouldMountModel(string path)
    {
        if (string.IsNullOrEmpty(path) || !ResourceLoader.Exists(path) || !CubismReady())
            return false;
        if (IsSampleModel(path))
            return GameSettings.Instance?.AllowSampleLive2D == true;
        return true;
    }

    public void Build(Vector2 size, string model3Path, Framing framing = Framing.PaperBust)
    {
        Shot = framing;
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
        CustomMinimumSize = size;
        Size = size;

        TeardownLive2D();
        foreach (var c in GetChildren())
            c.QueueFree();

        fallback = new PortraitSkeleton
        {
            Name = "FallbackSkeleton",
            FaceSign = FaceSign,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        fallback.Build(size);
        AddChild(fallback);

        UsingLive2D = false;
        MountedModelPath = "";
        if (ShouldMountModel(model3Path) && TryMountLive2D(size, model3Path))
        {
            UsingLive2D = true;
            MountedModelPath = model3Path;
            fallback.Visible = false;
        }
    }

    /// <summary>已挂同一模型则只刷新表情；换人/换路径才重建。</summary>
    public void EnsureModel(Vector2 size, string model3Path, Framing framing = Framing.PaperBust)
    {
        if (UsingLive2D
            && MountedModelPath == model3Path
            && Shot == framing
            && Mathf.IsEqualApprox(Size.X, size.X)
            && Mathf.IsEqualApprox(Size.Y, size.Y))
            return;
        Build(size, model3Path, framing);
    }

    public void StartIdle()
    {
        if (UsingLive2D && cubism != null)
        {
            ApplyReduceMotionToCubism();
            TryStartIdleMotion();
            return;
        }
        fallback?.StartIdle();
    }

    public void Pulse(PortraitSkeleton.PulseKind kind)
    {
        if (UsingLive2D && cubism != null)
        {
            ApplyReduceMotionToCubism();
            if (GameSettings.Instance?.ReduceMotion == true)
                return;
            // 不用 TapBody（Haru 带样例语音）；改参数轻推，保持无声
            TryPulseParams(kind);
            return;
        }
        fallback?.Pulse(kind);
    }

    /// <summary>按冷场心情切 Expression；无匹配则保持当前。</summary>
    public void SetExpressionHint(string preferred, params string[] fallbacks)
    {
        if (!UsingLive2D || cubism == null || expressions.Length == 0)
            return;

        string pick = null;
        if (!string.IsNullOrEmpty(preferred) && expressions.Contains(preferred))
            pick = preferred;
        else
        {
            foreach (var f in fallbacks)
            {
                if (!string.IsNullOrEmpty(f) && expressions.Contains(f))
                {
                    pick = f;
                    break;
                }
            }
        }

        if (pick == null)
            pick = expressions[0];

        if (pick == currentExpr)
            return;
        currentExpr = pick;
        // 表情切换略降速，避免冷场 Mood 连跳时「闪脸」
        float prevSpeed = cubism.SpeedScale;
        if (GameSettings.Instance?.ReduceMotion != true)
            cubism.SpeedScale = Mathf.Max(0.35f, prevSpeed * 0.72f);
        cubism.StartExpression(pick);
        var tw = CreateTween();
        tw.TweenInterval(0.22f);
        tw.TweenCallback(Callable.From(() =>
        {
            if (cubism != null)
                ApplyReduceMotionToCubism();
        }));
    }

    public override void _Process(double delta)
    {
        if (!UsingLive2D || cubism == null)
            return;
        bool reduce = GameSettings.Instance?.ReduceMotion == true;
        if (reduce != lastReduce)
            ApplyReduceMotionToCubism();
    }

    private bool TryMountLive2D(Vector2 size, string path)
    {
        try
        {
            int vw = Mathf.Clamp((int)(size.X * 2.5f), 160, 512);
            int vh = Mathf.Clamp((int)(size.Y * 2.5f), 220, 720);

            vpc = new SubViewportContainer
            {
                Name = "Live2DViewport",
                Stretch = true,
                CustomMinimumSize = size,
                Size = size,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            viewport = new SubViewport
            {
                Size = new Vector2I(vw, vh),
                TransparentBg = true,
                HandleInputLocally = false,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            };
            vpc.AddChild(viewport);

            cubism = new GDCubismUserModelCS();
            cubismNode = cubism.GetInternalObject();
            if (cubismNode == null)
                return false;

            cubism.MaskViewportSize = 256;
            cubismNode.Name = "GDCubismUserModel";
            viewport.AddChild(cubismNode);

            TryAddEffect(cubismNode, "GDCubismEffectEyeBlink");
            TryAddEffect(cubismNode, "GDCubismEffectBreath");

            cubism.Assets = path;
            if (string.IsNullOrEmpty(cubism.Assets))
            {
                TeardownLive2D();
                return false;
            }

            ApplyBustFraming();

            if (FaceSign < 0f)
            {
                var s = cubismNode.Scale;
                cubismNode.Scale = new Vector2(-Mathf.Abs(s.X), s.Y);
                cubismNode.Position = new Vector2(vw, cubismNode.Position.Y);
            }

            var exprArr = cubism.GetExpressions();
            expressions = exprArr != null
                ? exprArr.Select(e => (string)e).Where(x => !string.IsNullOrEmpty(x)).ToArray()
                : Array.Empty<string>();

            ApplyReduceMotionToCubism();
            TryStartIdleMotion();

            AddChild(vpc);
            return true;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Live2DPortraitHost] mount failed: {ex.Message}");
            TeardownLive2D();
            return false;
        }
    }

    /// <summary>按槽位裁成半身 / 脸部特写，避免全身豆人。</summary>
    private void ApplyBustFraming()
    {
        if (cubismNode == null)
            return;
        cubismNode.Set("auto_scale", true);
        switch (Shot)
        {
            case Framing.CircleAvatar:
                cubismNode.Set("adjust_scale", 2.9f);
                cubismNode.Set("adjust_position", new Vector2(0f, 0.38f));
                break;
            case Framing.MiniStamp:
                cubismNode.Set("adjust_scale", 2.55f);
                cubismNode.Set("adjust_position", new Vector2(0f, 0.32f));
                break;
            default:
                cubismNode.Set("adjust_scale", 2.35f);
                cubismNode.Set("adjust_position", new Vector2(0f, 0.28f));
                break;
        }
    }

    private void TryStartIdleMotion()
    {
        if (cubism == null)
            return;
        if (GameSettings.Instance?.ReduceMotion == true)
        {
            cubism.StopMotion();
            return;
        }
        var motions = cubism.GetMotions();
        if (motions == null || !motions.ContainsKey("Idle"))
            return;
        cubism.StartMotionLoop(
            "Idle",
            0,
            GDCubismUserModelCS.PriorityEnum.PriorityIdle,
            true,
            true);
    }

    private void TryPulseParams(PortraitSkeleton.PulseKind kind)
    {
        if (cubism == null)
            return;

        float angleX = 0f;
        float angleY = 0f;
        float bodyX = 0f;
        switch (kind)
        {
            case PortraitSkeleton.PulseKind.Listen:
                angleX = 12f * FaceSign;
                angleY = -4f;
                bodyX = 4f * FaceSign;
                break;
            case PortraitSkeleton.PulseKind.Nod:
                angleY = 14f;
                break;
            case PortraitSkeleton.PulseKind.Flinch:
                angleX = -10f * FaceSign;
                angleY = 6f;
                bodyX = -6f * FaceSign;
                break;
            case PortraitSkeleton.PulseKind.SoftLean:
                angleX = 8f * FaceSign;
                bodyX = 7f * FaceSign;
                break;
            default:
                return;
        }

        // 停掉 Idle，避免动作覆盖手填角度；绝不走 TapBody（样例语音）
        cubism.StopMotion();
        cubism.ParameterMode = GDCubismUserModelCS.ParameterModeEnum.FullParameter;
        SetParam("ParamAngleX", angleX);
        SetParam("ParamAngleY", angleY);
        SetParam("ParamBodyAngleX", bodyX);

        pulseParamTw?.Kill();
        pulseParamTw = CreateTween();
        float hold = kind == PortraitSkeleton.PulseKind.Listen ? 0.55f : 0.18f;
        pulseParamTw.TweenInterval(hold);
        pulseParamTw.TweenCallback(Callable.From(() =>
        {
            SetParam("ParamAngleX", 0f);
            SetParam("ParamAngleY", 0f);
            SetParam("ParamBodyAngleX", 0f);
            if (GameSettings.Instance?.ReduceMotion != true)
                TryStartIdleMotion();
        }));
    }

    private void SetParam(string id, float value)
    {
        if (cubism == null)
            return;
        foreach (var p in cubism.GetParameters())
        {
            if (p.Id == id)
            {
                p.Value = value;
                return;
            }
        }
    }

    private void ApplyReduceMotionToCubism()
    {
        if (cubism == null)
            return;
        bool reduce = GameSettings.Instance?.ReduceMotion == true;
        lastReduce = reduce;
        // 不完全冻死：极慢速度 + 关物理，眨眼 Effect 仍可偶尔动
        cubism.SpeedScale = reduce ? 0.12f : 1f;
        cubism.PhysicsEvaluate = !reduce;
        if (viewport != null && GodotObject.IsInstanceValid(viewport))
        {
            viewport.RenderTargetUpdateMode = reduce
                ? SubViewport.UpdateMode.WhenVisible
                : SubViewport.UpdateMode.Always;
        }

        // 减弱时停掉 Idle 循环，避免身体还在晃
        if (reduce)
            cubism.StopMotion();
        else
            TryStartIdleMotion();

        SetEffectEnabled("GDCubismEffectBreath", !reduce);
        SetEffectEnabled("GDCubismEffectEyeBlink", true);
    }

    private void SetEffectEnabled(string name, bool on)
    {
        if (cubismNode == null)
            return;
        var n = cubismNode.GetNodeOrNull(name);
        if (n == null)
            return;
        n.Set("active", on);
        n.SetProcess(on);
    }

    private static void TryAddEffect(Node parent, string className)
    {
        if (!ClassDB.ClassExists(className))
            return;
        try
        {
            var node = ClassDB.Instantiate(className).As<Node>();
            if (node == null)
                return;
            node.Name = className;
            parent.AddChild(node);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Live2DPortraitHost] effect {className}: {ex.Message}");
        }
    }

    private void TeardownLive2D()
    {
        pulseParamTw?.Kill();
        pulseParamTw = null;
        if (vpc != null && GodotObject.IsInstanceValid(vpc))
            vpc.QueueFree();
        vpc = null;
        viewport = null;
        cubismNode = null;
        cubism = null;
        expressions = Array.Empty<string>();
        currentExpr = "";
        UsingLive2D = false;
    }

    public override void _ExitTree()
    {
        TeardownLive2D();
        base._ExitTree();
    }
}

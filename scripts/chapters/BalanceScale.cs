using Godot;

/// <summary>
/// 天平 —— 第三章《天平》的核心道具（纯代码绘制，无美术素材）
///
/// 一根横梁架在立柱上，两端各吊一个托盘：
///   左盘：堆"记忆纸片"（每放一张回忆，多一片）
///   右盘：落着一颗很小的、很新的光点
///
/// 横梁角度用指数平滑逼近目标值（SetTilt），待机时轻轻摇摆——
/// 像一件很旧、却还在认真工作的东西。
/// </summary>
public partial class BalanceScale : Node2D
{
    // ---------- 形状常量（本地下标：原点 = 横梁转轴） ----------
    private const float BeamHalf = 258f;      // 横梁半长（第三轮改：适配水彩天平贴图的托盘位置）
    private const float BeamThickness = 13f;
    private const float StringLen = 205f;     // 吊绳长（贴图托盘垂直偏移）
    private const float PanWidth = 214f;
    private const float PanHeight = 24f;
    private const float GroundY = 218f;       // 底座落地高度（长柱+底座按贴图比例）
    private const float ColumnWidth = 15f;

    // ---------- 配色 ----------
    private static readonly Color MetalDark = new(0.32f, 0.26f, 0.21f);
    private static readonly Color MetalMid = new(0.56f, 0.45f, 0.35f);
    private static readonly Color MetalLight = new(0.75f, 0.63f, 0.48f);
    private static readonly Color ChipPaper = new(0.96f, 0.91f, 0.81f);
    private static readonly Color ChipPaper2 = new(0.90f, 0.84f, 0.72f);
    private static readonly Color ChipEdge = new(0.72f, 0.62f, 0.47f);
    // "补偿物"的纸：冷灰蓝，和暖白的回忆一眼能分开
    private static readonly Color CompensationPaper = new(0.86f, 0.87f, 0.90f);
    private static readonly Color CompensationPaper2 = new(0.79f, 0.81f, 0.86f);
    private static readonly Color CompensationEdge = new(0.55f, 0.58f, 0.66f);
    private static readonly Color OrbWarm = new(1.0f, 0.55f, 0.5f);

    private float targetAngle;   // 目标倾角（度；正 = 右端下沉）
    private float currentAngle;  // 当前角（平滑逼近）
    private float timeAcc;
    private const float IdleAmp = 1.0f; // 待机轻摇幅度（度）

    /// <summary>当前倾斜比例 0~1（±10 度满量程；分屏塌陷感用，第二十四轮 F33）</summary>
    public float CurrentTilt01 => Mathf.Clamp(Mathf.Abs(currentAngle) / 10f, 0f, 1f);

    /// <summary>接近平衡（|角度| < 1.5°）——第三轮 F5：平衡的瞬间左右浮现美好画面</summary>
    private float IdleNow => GameSettings.Instance?.ReduceMotion == true ? 0f : IdleAmp;

    public bool IsBalanced => Mathf.Abs(currentAngle + IdleNow * Mathf.Sin(timeAcc * 1.15f)) < 1.5f;

    /// <summary>左托盘上的记忆纸片数量（三张卡片）</summary>
    public int MemoryChips { get; private set; }

    /// <summary>左托盘上的"补偿物"数量（道歉 / 成绩 / 熬夜——越加越歪，天平的失败互动）</summary>
    public int CompensationChips { get; private set; }

    /// <summary>右托盘的小光点是否可见</summary>
    public bool OrbVisible { get; set; } = true;

    private static readonly float[] ChipTilt = { -0.06f, 0.05f, -0.08f, 0.09f, -0.03f, 0.07f, -0.1f, 0.04f, 0.06f, -0.05f };
    private static readonly float[] ChipJitter = { -6f, 7f, -3f, 9f, 0f, -8f, 4f, -2f, 6f, -9f };

    /// <summary>设置目标倾角（度；正 = 右端下沉）。角度一变，木头就"吱呀"一声。</summary>
    public void SetTilt(float degrees)
    {
        if (Mathf.IsEqualApprox(degrees, targetAngle))
            return;
        targetAngle = degrees;
        AudioManager.Instance?.PlaySfx(AudioManager.SfxScaleCreak, -16f, 0.08f);
    }

    /// <summary>往左托盘加一张记忆纸片</summary>
    public void AddMemoryChip() => MemoryChips++;

    /// <summary>往左托盘加一样"补偿物"（第十一轮 C7：想让它平衡，却越加越歪）</summary>
    public void AddCompensationChip() => CompensationChips++;

    // ---------- 坐标换算 ----------

    /// <summary>托盘位置（本地坐标）：按给定角度算吊点，再垂下来</summary>
    private static Vector2 PanLocal(bool left, float angleDeg)
    {
        float a = Mathf.DegToRad(angleDeg);
        float dir = left ? -1f : 1f;
        var end = new Vector2(dir * Mathf.Cos(a), dir * Mathf.Sin(a)) * BeamHalf;
        return end + new Vector2(0, StringLen);
    }

    /// <summary>左盘上方（卡片飞过来的落点，本地坐标，按目标角度算）</summary>
    public Vector2 LeftPanDropLocal() => PanLocal(true, targetAngle) + new Vector2(0, -30f);

    /// <summary>左盘落点的全局坐标（给 Control 层的 Tween 用）</summary>
    public Vector2 LeftPanDropGlobal() => ToGlobal(LeftPanDropLocal());

    /// <summary>右盘盘面的全局坐标。贴图在的时候按水彩天平的右托盘算，不按程序化吊绳。</summary>
    public Vector2 RightPanDropGlobal()
    {
        EnsureTexture();
        if (scaleTex != null)
        {
            const float drawW = 660f;
            float k = drawW / scaleTex.GetWidth();
            var size = scaleTex.GetSize() * k;
            var topLeft = new Vector2(-0.50f, -0.10f) * size + new Vector2(26f, 0f);
            // 右托盘中心 (0.82, 0.54)，略高于盘底，钥匙落在盘里
            return ToGlobal(topLeft + new Vector2(0.82f, 0.54f) * size);
        }
        return ToGlobal(PanLocal(false, targetAngle) + new Vector2(0, -28f));
    }

    public override void _Ready()
    {
        // 第三轮反馈：天平偏左——窗口比例不同时设计坐标 896 不再是"可见画布的中心"。
        // 用实际视口宽度重新居中（Node2D 在 stretch 画布空间里，vp 即画布尺寸）
        var vp = GetViewportRect().Size;
        Position = new Vector2(vp.X / 2f, Position.Y);
        EnsureTexture();
    }

    private float redrawAcc;

    public override void _Process(double delta)
    {
        timeAcc += (float)delta;
        // 指数趋近目标角：任何帧率下都稳定，转向过程中自然经过"平衡点"
        float prev = currentAngle;
        currentAngle = Mathf.Lerp(currentAngle, targetAngle, 1f - Mathf.Exp(-2.6f * (float)delta));

        // 【第四轮反馈 5】天平是逐帧整幅重绘的大件：倾斜在变时保持满帧，
        // 静止时（只剩那点极轻的呼吸摆动）降到 30fps——肉眼几乎看不出，省一半绘制。
        redrawAcc += (float)delta;
        bool tilting = Mathf.Abs(currentAngle - prev) > 0.01f;
        if (tilting || redrawAcc >= 1f / 30f)
        {
            redrawAcc = 0f;
            QueueRedraw();
        }
    }

    private Texture2D scaleTex;
    private bool texChecked;

    private void EnsureTexture()
    {
        if (texChecked)
            return;
        texChecked = true;
        const string path = "res://assets/art/props/balance_scale_v1.png";
        if (ResourceLoader.Exists(path))
            scaleTex = GD.Load<Texture2D>(path);
    }

    public override void _Draw()
    {
        float shown = currentAngle + IdleNow * Mathf.Sin(timeAcc * 1.15f);

        // 第三轮：水彩天平贴图（与分屏两幅画的画风统一）——整图绕横杆中点旋转表达倾斜，
        // 贴图缺失时回退到下面的程序化绘制
        EnsureTexture();
        if (scaleTex != null)
        {
            // 图 1006x581：横杆中点在图内 (0.50, 0.10)、托盘中心 (±0.32, 0.57)。
            // 绘制时把横杆中点对齐到局部原点（topLeft 偏移），再绕原点旋转——等于绕横杆中点转
            const float drawW = 660f;
            float k = drawW / scaleTex.GetWidth();
            var size = scaleTex.GetSize() * k;
            // 第三轮反馈 3：视觉重心略偏左——整体右移 26px 贴住中缝
            var topLeft = new Vector2(-0.50f, -0.10f) * size + new Vector2(26f, 0f);
            DrawSetTransform(Vector2.Zero, Mathf.DegToRad(shown), Vector2.One);
            DrawTextureRect(scaleTex, new Rect2(topLeft, size), false);
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            return;
        }

        float a = Mathf.DegToRad(shown);

        Vector2 rightEnd = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * BeamHalf;
        Vector2 leftEnd = -rightEnd;
        Vector2 leftPan = leftEnd + new Vector2(0, StringLen);
        Vector2 rightPan = rightEnd + new Vector2(0, StringLen);

        // 1) 底座 + 立柱（不随横梁动）
        DrawColoredPolygon(new Vector2[]
        {
            new(-150, GroundY + 34), new(150, GroundY + 34),
            new(96, GroundY), new(-96, GroundY),
        }, MetalDark);
        DrawRect(new Rect2(-ColumnWidth / 2f, 0, ColumnWidth, GroundY), MetalMid);
        DrawRect(new Rect2(-ColumnWidth / 2f, 0, 4, GroundY), MetalLight);
        DrawCircle(Vector2.Zero, 22, MetalDark);

        // 2) 吊绳 + 托盘
        DrawPanWithStrings(leftEnd, leftPan);
        DrawPanWithStrings(rightEnd, rightPan);

        // 第三轮反馈 5：托盘里要真的留下东西——放上去的卡片/物件在盘点成小堆
        DrawPanPile(leftPan, MemoryChips, new Color(0.88f, 0.82f, 0.68f), true);
        DrawPanPile(rightPan, CompensationChips, new Color(0.72f, 0.78f, 0.86f), false);

        // 3) 左盘的纸片堆：先是三张回忆（暖白纸），再是"补偿物"（冷灰纸）
        //    每一张都比上一张歪得更厉害，像随手码上去、越码越不稳
        int total = MemoryChips + CompensationChips;
        for (int i = 0; i < total && i < ChipTilt.Length; i++)
        {
            bool isCompensation = i >= MemoryChips;
            float cx = leftPan.X + ChipJitter[i] + i * 2f;
            float cy = leftPan.Y - 12f - i * 15f;
            DrawSetTransform(new Vector2(cx, cy), ChipTilt[i], Vector2.One);
            Color face = isCompensation
                ? (i % 2 == 0 ? CompensationPaper : CompensationPaper2)
                : (i % 2 == 0 ? ChipPaper : ChipPaper2);
            DrawRect(new Rect2(-62, -7, 124, 14), face);
            DrawRect(new Rect2(-62, -7, 124, 14), isCompensation ? CompensationEdge : ChipEdge, false, 2f);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        // 4) 右盘的小光点（会呼吸）
        if (OrbVisible)
        {
            float pulse = 0.8f + 0.2f * Mathf.Sin(timeAcc * 2.1f);
            Vector2 o = rightPan + new Vector2(0, -16);
            DrawCircle(o, 34 * pulse, new Color(OrbWarm, 0.06f));
            DrawCircle(o, 22 * pulse, new Color(OrbWarm, 0.13f));
            DrawCircle(o, 12, new Color(OrbWarm, 0.5f));
            DrawCircle(o, 5.5f, new Color(1f, 0.88f, 0.8f, 0.95f));
        }

        // 5) 横梁（旋转绘制，盖在吊绳结上面）
        DrawSetTransform(Vector2.Zero, a, Vector2.One);
        DrawLine(new Vector2(-BeamHalf, 0), new Vector2(BeamHalf, 0), MetalDark, BeamThickness + 4, true);
        DrawLine(new Vector2(-BeamHalf, 0), new Vector2(BeamHalf, 0), MetalMid, BeamThickness, true);
        DrawCircle(new Vector2(-BeamHalf, 0), 10, MetalLight);
        DrawCircle(new Vector2(BeamHalf, 0), 10, MetalLight);
        DrawCircle(Vector2.Zero, 15, MetalLight);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    /// <summary>画一个托盘：两根八字吊绳 + 浅浅的梯形盘面</summary>
    /// <summary>盘里的小堆：卡片像一叠纸片，补偿物像小石头——数量多了自然压弯天平</summary>
    private void DrawPanPile(Vector2 pan, int count, Color col, bool cards)
    {
        for (int i = 0; i < Mathf.Min(count, 8); i++)
        {
            var p = pan + new Vector2((i % 3 - 1) * 22f, -8f - (i / 3) * 7f);
            if (cards)
            {
                DrawRect(new Rect2(p - new Vector2(16, 3), new Vector2(32, 6)), col);
                DrawRect(new Rect2(p - new Vector2(16, 3), new Vector2(32, 6)),
                    new Color(0, 0, 0, 0.22f), false, 1f);
            }
            else
            {
                DrawCircle(p, 7f, col);
                DrawArc(p, 7f, 0, Mathf.Tau, 14, new Color(0, 0, 0, 0.25f), 1.2f);
            }
        }
    }

    private void DrawPanWithStrings(Vector2 end, Vector2 pan)
    {
        float spread = PanWidth * 0.38f;
        DrawLine(end, pan + new Vector2(-spread, 0), MetalDark, 3, true);
        DrawLine(end, pan + new Vector2(spread, 0), MetalDark, 3, true);

        float half = PanWidth / 2f;
        DrawColoredPolygon(new Vector2[]
        {
            new(pan.X - half, pan.Y),
            new(pan.X + half, pan.Y),
            new(pan.X + half - 22, pan.Y + PanHeight),
            new(pan.X - half + 22, pan.Y + PanHeight),
        }, MetalMid);
        DrawLine(new Vector2(pan.X - half, pan.Y), new Vector2(pan.X + half, pan.Y), MetalLight, 4, true);
    }
}

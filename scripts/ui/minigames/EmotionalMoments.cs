using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 自由日里的三段动手情感时刻：拼回道歉、雨夜挪伞、深夜删改微信。
/// 键鼠都能玩；右上角可轻轻跳过。纸色暖墨，不闪、不喊分。
/// </summary>
public partial class EmotionalMoments : Control
{
    public enum Kind
    {
        Reconcile,
        Umbrella,
        Rewrite,
    }

    public const string LayerName = "EmotionalMomentLayer";

    private static readonly string[] Apology =
    {
        "我不是故意不回你",
        "昨晚驻唱结束太晚手机没电",
        "怕你担心又不知道怎么开口",
        "下次再晚也一定先告诉你",
    };

    private const string StiffDraft = "我没事，你别多想。";
    private const string HonestLine = "今晚有点想你。不是客套。";

    private Kind kind;
    private Action<bool> onFinished;
    private bool qaAuto;
    private bool finished;
    private bool skipped;

    private Label titleLabel;
    private Label hintLabel;
    private Label statusLabel;
    private Button skipBtn;
    private Button doneBtn;

    // 拼图
    private readonly List<int> tray = new();
    private readonly int[] slots = { -1, -1, -1, -1 };
    private int picked = -1;
    private readonly List<Button> pieceButtons = new();
    private readonly List<Button> slotButtons = new();
    private float crackWarm;

    // 挪伞
    private float tilt = 0.28f;
    private float dry = 0.42f;
    private float umbrellaTime;
    private float gust;
    private bool draggingUmbrella;
    private UmbrellaCanvas umbrellaCanvas;

    // 删改微信
    private string draft = StiffDraft;
    private string honestTyped = "";
    private bool rewriting;
    private bool writingHonest;
    private float holdErase;
    private float holdWrite;
    private Label chatDraftLabel;

    public static void Show(Control host, Kind moment, Action<bool> finishedCb, bool qaAutoComplete = false)
    {
        var tree = host?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;
        var existing = tree.Root.GetNodeOrNull(LayerName);
        if (existing != null)
        {
            tree.Root.RemoveChild(existing);
            existing.Free();
        }
        var canvas = new CanvasLayer { Name = LayerName, Layer = 96 };
        tree.Root.AddChild(canvas);
        var game = new EmotionalMoments
        {
            kind = moment,
            onFinished = finishedCb,
            qaAuto = qaAutoComplete,
        };
        game.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        canvas.AddChild(game);
    }

    public static bool IsOpen()
    {
        var tree = Engine.GetMainLoop() as SceneTree;
        return tree?.Root?.GetNodeOrNull(LayerName) != null;
    }

    public void DebugAutoComplete()
    {
        if (finished)
            return;
        skipped = false;
        if (kind == Kind.Reconcile)
        {
            for (int i = 0; i < 4; i++)
                slots[i] = i;
            tray.Clear();
            crackWarm = 1f;
        }
        else if (kind == Kind.Umbrella)
        {
            tilt = 0.78f;
            dry = 1f;
            umbrellaTime = 12f;
        }
        else
        {
            draft = "";
            honestTyped = HonestLine;
        }
        Finish(false);
    }

    public void DebugSkip() => Finish(true);

    public string DebugKind() => kind.ToString();

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;
        GrabFocus();

        var paper = new ColorRect { Color = new Color(0.93f, 0.87f, 0.74f), MouseFilter = MouseFilterEnum.Ignore };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(paper);

        titleLabel = MakeLabel("", 30, PaperUi.Ink);
        titleLabel.Position = new Vector2(80, 42);
        titleLabel.Size = new Vector2(1400, 44);
        AddChild(titleLabel);

        hintLabel = MakeLabel("", 20, PaperUi.InkSoft);
        hintLabel.Position = new Vector2(80, 96);
        hintLabel.Size = new Vector2(1500, 56);
        hintLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(hintLabel);

        statusLabel = MakeLabel("", 20, PaperUi.Accent);
        statusLabel.Position = new Vector2(80, 980);
        statusLabel.Size = new Vector2(1200, 40);
        AddChild(statusLabel);

        skipBtn = new Button { Text = "先轻轻放下", Position = new Vector2(1540, 42), Size = new Vector2(200, 48) };
        PaperUi.StyleGhostButton(skipBtn, 18);
        skipBtn.Pressed += () => Finish(true);
        AddChild(skipBtn);

        doneBtn = new Button { Text = "把这一刻收下", Position = new Vector2(1480, 970), Size = new Vector2(260, 50) };
        PaperUi.StylePrimaryButton(doneBtn, 18);
        doneBtn.Visible = false;
        doneBtn.Pressed += Close;
        AddChild(doneBtn);

        if (kind == Kind.Reconcile)
            BuildReconcile();
        else if (kind == Kind.Umbrella)
            BuildUmbrella();
        else
            BuildRewrite();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (finished)
            return;
        if (qaAuto)
        {
            DebugAutoComplete();
            return;
        }
        if (kind == Kind.Reconcile)
            ProcessReconcile(dt);
        else if (kind == Kind.Umbrella)
            ProcessUmbrella(dt);
        else
            ProcessRewrite(dt);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (finished)
        {
            if (@event.IsActionPressed("ui_accept") || (@event is InputEventMouseButton mb && mb.Pressed))
            {
                GetViewport().SetInputAsHandled();
                Close();
            }
            return;
        }
        if (@event.IsActionPressed("ui_cancel")
            || (@event is InputEventKey esc && esc.Pressed && !esc.Echo && esc.Keycode == Key.Escape))
        {
            GetViewport().SetInputAsHandled();
            Finish(true);
            return;
        }
        if (kind == Kind.Reconcile)
            HandleReconcileInput(@event);
        else if (kind == Kind.Umbrella)
            HandleUmbrellaInput(@event);
        else
            HandleRewriteInput(@event);
    }

    private void BuildReconcile()
    {
        titleLabel.Text = "冷战和好 · 拼回对话块";
        hintLabel.Text = "把撕开的四句话按心里的顺序放回去。点纸片，再点空位。数字键也可选，回车放下。";
        statusLabel.Text = "纸缝还硬着。";

        for (int i = 0; i < 4; i++)
            tray.Add(i);
        Shuffle(tray);

        for (int i = 0; i < 4; i++)
        {
            int slotIndex = i;
            var slot = new Button
            {
                Position = new Vector2(180, 200 + i * 110),
                Size = new Vector2(1560, 92),
                Alignment = HorizontalAlignment.Left,
            };
            PaperUi.StyleDrawerRow(slot, 22, true);
            slot.Pressed += () => PlaceInto(slotIndex);
            AddChild(slot);
            slotButtons.Add(slot);
        }

        for (int i = 0; i < 4; i++)
        {
            int trayIndex = i;
            var piece = new Button
            {
                Position = new Vector2(180 + (i % 2) * 780, 680 + (i / 2) * 100),
                Size = new Vector2(740, 84),
                Alignment = HorizontalAlignment.Left,
            };
            PaperUi.StyleCardButton(piece, new Color(0.96f, 0.90f, 0.76f, 0.98f), false);
            piece.Pressed += () => PickTray(trayIndex);
            AddChild(piece);
            pieceButtons.Add(piece);
        }
        RefreshReconcile();
    }

    private void ProcessReconcile(float dt)
    {
        if (crackWarm < TargetWarm())
            crackWarm = Math.Min(TargetWarm(), crackWarm + dt * 0.8f);
        if (IsReconcileSolved())
            Finish(false);
    }

    private void HandleReconcileInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            int n = key.Keycode switch
            {
                Key.Key1 or Key.Kp1 => 0,
                Key.Key2 or Key.Kp2 => 1,
                Key.Key3 or Key.Kp3 => 2,
                Key.Key4 or Key.Kp4 => 3,
                _ => -1,
            };
            if (n >= 0)
            {
                GetViewport().SetInputAsHandled();
                if (picked < 0)
                    PickByPieceId(n);
                else
                    PlaceInto(n);
            }
            else if (key.Keycode is Key.Enter or Key.Space)
            {
                GetViewport().SetInputAsHandled();
                PlaceInto(FirstEmptySlot());
            }
        }
    }

    private void PickTray(int trayIndex)
    {
        if (trayIndex < 0 || trayIndex >= tray.Count)
            return;
        picked = tray[trayIndex];
        RefreshReconcile();
    }

    private void PickByPieceId(int pieceId)
    {
        if (tray.Contains(pieceId))
        {
            picked = pieceId;
            RefreshReconcile();
        }
    }

    private void PlaceInto(int slotIndex)
    {
        if (picked < 0 || slotIndex < 0 || slotIndex > 3)
            return;
        if (slots[slotIndex] >= 0)
            tray.Add(slots[slotIndex]);
        slots[slotIndex] = picked;
        tray.Remove(picked);
        picked = -1;
        RefreshReconcile();
        if (slots[slotIndex] == slotIndex)
            AudioManager.Instance?.PlaySfx(AudioManager.SfxClick, -14f);
    }

    private void RefreshReconcile()
    {
        for (int i = 0; i < 4; i++)
        {
            string text = slots[i] < 0 ? $"空位 {i + 1} · 把下一句放在这里" : Apology[slots[i]];
            slotButtons[i].Text = "  " + text;
            bool warm = slots[i] == i;
            PaperUi.StyleDrawerRow(slotButtons[i], 22, slots[i] >= 0);
            if (warm)
                slotButtons[i].Modulate = new Color(1f, 0.96f - crackWarm * 0.04f, 0.86f);
        }
        for (int i = 0; i < pieceButtons.Count; i++)
        {
            if (i >= tray.Count)
            {
                pieceButtons[i].Visible = false;
                continue;
            }
            pieceButtons[i].Visible = true;
            int id = tray[i];
            pieceButtons[i].Text = "  " + Apology[id];
            pieceButtons[i].Modulate = picked == id ? new Color(1f, 0.92f, 0.72f) : Colors.White;
        }
        int placed = 0;
        int correct = 0;
        for (int i = 0; i < 4; i++)
        {
            if (slots[i] >= 0)
                placed++;
            if (slots[i] == i)
                correct++;
        }
        statusLabel.Text = correct == 4
            ? "纸缝慢慢暖成墨色。这句话终于能寄出去。"
            : $"已放下 {placed} 块。对上的缝，颜色会软一点。";
    }

    private bool IsReconcileSolved()
    {
        for (int i = 0; i < 4; i++)
            if (slots[i] != i)
                return false;
        return tray.Count == 0;
    }

    private float TargetWarm()
    {
        int correct = 0;
        for (int i = 0; i < 4; i++)
            if (slots[i] == i)
                correct++;
        return correct / 4f;
    }

    private int FirstEmptySlot()
    {
        for (int i = 0; i < 4; i++)
            if (slots[i] < 0)
                return i;
        return 0;
    }

    private void BuildUmbrella()
    {
        titleLabel.Text = "雨夜挪伞";
        hintLabel.Text = "按住方向键、A/D，或拖那条暖墨横杆，把伞轻轻偏到江晚萤肩上。风会一阵一阵推回来。";
        statusLabel.Text = "雨还斜着。";
        umbrellaCanvas = new UmbrellaCanvas { MouseFilter = MouseFilterEnum.Stop };
        umbrellaCanvas.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        umbrellaCanvas.OffsetTop = 160;
        umbrellaCanvas.OffsetBottom = -80;
        AddChild(umbrellaCanvas);
        umbrellaCanvas.GuiInput += OnUmbrellaGui;
    }

    private void ProcessUmbrella(float dt)
    {
        umbrellaTime += dt;
        gust = 0.5f + 0.5f * Mathf.Sin(umbrellaTime * 1.7f);
        bool holdLeft = Input.IsKeyPressed(Key.Left) || Input.IsKeyPressed(Key.A);
        bool holdRight = Input.IsKeyPressed(Key.Right) || Input.IsKeyPressed(Key.D);
        if (holdRight)
            tilt += dt * 0.38f;
        if (holdLeft)
            tilt -= dt * 0.38f;
        tilt -= dt * (0.08f + gust * 0.16f);
        tilt = Mathf.Clamp(tilt, 0.05f, 0.95f);

        float cover = Mathf.Clamp((tilt - 0.48f) / 0.32f, 0f, 1f);
        dry = Mathf.Clamp(dry + dt * (cover * 0.16f - (1f - cover) * 0.10f), 0f, 1f);
        umbrellaCanvas?.SetState(tilt, dry, gust, umbrellaTime);
        statusLabel.Text = dry >= 0.92f
            ? "她肩上干了。你自己的一边却潮了一圈。"
            : $"她那边还潮着。伞偏过去 {Mathf.RoundToInt(tilt * 100)}%。";
        if (umbrellaTime >= 11.5f && dry >= 0.78f)
            Finish(false);
        else if (umbrellaTime >= 15f)
            Finish(false);
    }

    private void HandleUmbrellaInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode is Key.Right or Key.D)
            tilt = Mathf.Clamp(tilt + 0.04f, 0.05f, 0.95f);
        if (@event is InputEventKey key2 && key2.Pressed && !key2.Echo && key2.Keycode is Key.Left or Key.A)
            tilt = Mathf.Clamp(tilt - 0.04f, 0.05f, 0.95f);
    }

    private void OnUmbrellaGui(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
            draggingUmbrella = mb.Pressed;
        if (draggingUmbrella && @event is InputEventMouseMotion motion)
        {
            float x = motion.Position.X / Math.Max(1f, umbrellaCanvas.Size.X);
            tilt = Mathf.Clamp(x, 0.05f, 0.95f);
        }
    }

    private void BuildRewrite()
    {
        titleLabel.Text = "深夜删改微信";
        hintLabel.Text = "按住暖墨键，或按住退格，把那句硬邦邦的草稿一字一字删掉。再按住回车，写成一句老实话。";
        statusLabel.Text = "草稿还停在输入框里。";

        var card = new PanelContainer
        {
            Position = new Vector2(360, 220),
            Size = new Vector2(1200, 520),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        card.AddThemeStyleboxOverride("panel", PaperUi.TravelNote(18));
        AddChild(card);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 16);
        card.AddChild(col);
        col.AddChild(MakeLabel("江晚萤", 22, PaperUi.Accent));
        chatDraftLabel = MakeLabel(draft, 28, PaperUi.Ink);
        chatDraftLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(chatDraftLabel);
        col.AddChild(MakeLabel("发出去之前，还可以改。", 18, PaperUi.Muted));

        var hold = new Button
        {
            Text = "按住删改",
            Position = new Vector2(760, 780),
            Size = new Vector2(400, 72),
        };
        PaperUi.StylePrimaryButton(hold, 22);
        hold.ButtonDown += () => rewriting = true;
        hold.ButtonUp += () => rewriting = false;
        AddChild(hold);
    }

    private void ProcessRewrite(float dt)
    {
        bool holdBack = rewriting || Input.IsKeyPressed(Key.Backspace) || Input.IsKeyPressed(Key.Delete);
        bool holdEnter = writingHonest || Input.IsKeyPressed(Key.Enter) || Input.IsKeyPressed(Key.Space);
        if (draft.Length > 0)
        {
            if (holdBack)
            {
                holdErase += dt;
                if (holdErase >= 0.16f)
                {
                    holdErase = 0f;
                    draft = draft.Substring(0, draft.Length - 1);
                    AudioManager.Instance?.PlaySfx(AudioManager.SfxClick, -18f);
                }
            }
            statusLabel.Text = draft.Length == 0 ? "硬的那句删干净了。" : "还剩：" + draft;
        }
        else
        {
            if (holdEnter && honestTyped.Length < HonestLine.Length)
            {
                holdWrite += dt;
                if (holdWrite >= 0.12f)
                {
                    holdWrite = 0f;
                    honestTyped = HonestLine.Substring(0, honestTyped.Length + 1);
                }
            }
            statusLabel.Text = honestTyped.Length == 0 ? "现在可以写那句老实话。" : honestTyped;
            if (honestTyped == HonestLine)
                Finish(false);
        }
        if (chatDraftLabel != null)
            chatDraftLabel.Text = draft.Length > 0 ? draft : (string.IsNullOrEmpty(honestTyped) ? "…" : honestTyped);
    }

    private void HandleRewriteInput(InputEvent @event)
    {
        if (@event is InputEventKey key && !key.Echo)
        {
            if (key.Keycode is Key.Backspace or Key.Delete)
                rewriting = key.Pressed;
            if (key.Keycode is Key.Enter or Key.Space)
                writingHonest = key.Pressed;
        }
        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && !mb.Pressed)
        {
            rewriting = false;
            writingHonest = false;
        }
    }

    private void Finish(bool skip)
    {
        if (finished)
            return;
        finished = true;
        skipped = skip;
        skipBtn.Visible = false;
        doneBtn.Visible = true;
        if (kind == Kind.Reconcile)
        {
            hintLabel.Text = skip
                ? "你没有把纸片一块块拼完。道歉还是说出口了，只是轻一点。"
                : "四句话按原来的顺序躺好。纸缝不再割手。";
            DelayedEchoes.RecordDeed("reconciled_honestly");
        }
        else if (kind == Kind.Umbrella)
        {
            hintLabel.Text = skip
                ? "你把伞撑过去了。她后来还是看了你一眼湿掉的肩。"
                : "她发现你一边肩膀湿了，伸手把你的袖口往她这边拉了拉。";
            DelayedEchoes.RecordDeed("umbrella_shared");
        }
        else
        {
            hintLabel.Text = skip
                ? "你还是把那句硬的删了，换成一句短的：今晚有点想你。"
                : "发送。她那边很快亮了一下。";
            DelayedEchoes.RecordDeed("rewrote_honestly");
        }
        statusLabel.Text = skipped ? "这一刻被轻轻放下了。" : "这一刻留下了。";
        onFinished?.Invoke(!skipped);
    }

    private void Close()
    {
        if (!finished)
            Finish(true);
        GetParent()?.QueueFree();
    }

    private static void Shuffle(List<int> list)
    {
        var rng = new Random(CityFreeDayState.Day * 17 + 3);
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        if (list.Count == 4 && list[0] == 0 && list[1] == 1 && list[2] == 2 && list[3] == 3)
            (list[0], list[3]) = (list[3], list[0]);
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var label = new Label
        {
            Text = text ?? "",
            MouseFilter = MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        label.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private partial class UmbrellaCanvas : Control
    {
        private float tilt = 0.28f;
        private float dry = 0.42f;
        private float gust;
        private float time;

        public void SetState(float tiltValue, float dryValue, float gustValue, float timeValue)
        {
            tilt = tiltValue;
            dry = dryValue;
            gust = gustValue;
            time = timeValue;
            QueueRedraw();
        }

        public override void _Draw()
        {
            float w = Size.X;
            float h = Size.Y;
            DrawRect(new Rect2(80, 40, w - 160, h - 80), new Color(0.90f, 0.84f, 0.72f, 0.55f));
            var rng = new Random(9);
            for (int i = 0; i < 70; i++)
            {
                float x = 100 + (float)rng.NextDouble() * (w - 200);
                float y = 60 + ((float)rng.NextDouble() * (h - 140) + time * 80f) % (h - 160);
                DrawLine(new Vector2(x, y), new Vector2(x - 6, y + 16), new Color(0.42f, 0.46f, 0.48f, 0.35f + gust * 0.2f), 1.4f);
            }

            float herX = w * 0.62f;
            float meX = w * 0.40f;
            float ground = h * 0.72f;
            DrawPerson(new Vector2(meX, ground), new Color(0.46f, 0.34f, 0.24f), 1f - dry * 0.15f);
            DrawPerson(new Vector2(herX, ground), new Color(0.62f, 0.40f, 0.36f), dry);

            float canopyX = Mathf.Lerp(meX, herX, tilt);
            var canopy = new Vector2(canopyX, ground - 210);
            DrawArc(canopy, 150, Mathf.Pi, Mathf.Tau, 28, new Color(0.38f, 0.26f, 0.16f, 0.9f), 4f, true);
            DrawLine(canopy, new Vector2(canopyX, ground - 40), new Color(0.32f, 0.22f, 0.14f), 3f);

            var bar = new Rect2(w * 0.18f, h * 0.86f, w * 0.64f, 18);
            DrawRect(bar, new Color(0.86f, 0.78f, 0.62f));
            DrawRect(bar, PaperUi.Border, false, 1.5f);
            float knobX = bar.Position.X + bar.Size.X * tilt;
            DrawCircle(new Vector2(knobX, bar.Position.Y + 9), 16, new Color(0.72f, 0.42f, 0.28f, 0.95f));
        }

        private void DrawPerson(Vector2 feet, Color ink, float dryness)
        {
            DrawCircle(feet + new Vector2(0, -118), 22, ink);
            DrawLine(feet + new Vector2(0, -96), feet + new Vector2(0, -36), ink, 6f);
            DrawLine(feet + new Vector2(0, -80), feet + new Vector2(-28, -50), ink, 4f);
            DrawLine(feet + new Vector2(0, -80), feet + new Vector2(28, -50), ink, 4f);
            DrawLine(feet + new Vector2(0, -36), feet + new Vector2(-18, 0), ink, 4f);
            DrawLine(feet + new Vector2(0, -36), feet + new Vector2(18, 0), ink, 4f);
            if (dryness < 0.7f)
                DrawCircle(feet + new Vector2(18, -88), 8, new Color(0.42f, 0.50f, 0.54f, 0.35f));
        }
    }
}

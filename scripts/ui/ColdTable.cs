using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

/// <summary>
/// 约会章·冷场保卫战（数据在 data/cards/ch18_cold.json）
///
/// 层叠玩法：
///   布阵 —— 三路、前后两排。先选一张手牌，再点格子放下；点已放的牌可以收回重摆。
///   自动 —— 点「开始这一波」后驻场卡自己打，后排持续产暖场，攒够了回气氛。
///   干预 —— 每波打完给三张行动卡，选一张（倾听/诚实/递热饮……）再进下一波布阵。
///   放置 —— 后排的 Gen 每拍往暖场池里加，攒够比率（numeric.json 经济表）换 1 点气氛，不用玩家一直点。
///   数值 —— 伤害/敌人/评分/成长全在 data/numeric/numeric.json：伤害分层（基础−敌防 ×气氛 ×连击，暴击×1.8），
///           场上牌逐波升级，剧情成长阶段反过来给战斗发暖场与暴击加成。
///
/// 五波，最后一波是冷场王。气氛打没了也不失败：战斗照样走完，最后按分数和剩余气氛评 S/A/B。
/// </summary>
public partial class ColdTable : Control
{
    public sealed class Result
    {
        public int Grade;                 // 0=S 1=A 2=B
        public int Score;
        public int Atmosphere;
        public bool BossDown;
        public int Waves;                 // 守住的波数（自由挑战结算用）
        public bool Easy;                 // 轻松难度打的（最佳评级与成长分开记账）
        public bool Daily;                // 今日饭局（日期种子局）
        public List<string> CardsUsed = new();
    }

    /// <summary>自由挑战模式：五波打完不收摊，冷场一波波返场，直到气氛见底或打满上限</summary>
    public bool Endless;

    /// <summary>轻松难度：敌人更软、气氛上限 +6。只在自由挑战/今日饭局里可切，剧情桌恒为标准</summary>
    public bool EasyMode;

    /// <summary>今日饭局：按日期定种子的固定局（五波），同一天打开多少次都是同一副牌序</summary>
    public bool DailyMode;
    public ulong DailySeed;
    private const int EndlessCap = 12;

    /// <summary>取第 n 波定义：剧情五波读数据表，自由挑战的返场波按波数现场生成</summary>
    private WaveDef WaveFor(int n)
    {
        if (n >= 1 && n <= cfg.Waves.Count)
            return cfg.Waves[n - 1];
        if (!Endless || n < 1)
            return null;
        var def = new WaveDef
        {
            Title = n % 3 == 0 ? "冷场王返场" : $"返场冷场 · 第 {n} 波",
            Intro = n % 3 == 0 ? "它换了件衣服又回来了。" : "菜还没上齐，冷场又凑了过来。",
        };
        string[] kinds = { "normal", "mini", "heavy", "normal", "rusher" };
        int lanes = n % 3 == 0 ? 3 : 2;
        for (int lane = 0; lane < lanes; lane++)
        {
            string kind = n % 3 == 0 && lane == 1 ? "boss" : kinds[(n + lane) % kinds.Length];
            def.Enemies.Add(new EnemyDef
            {
                Lane = lane,
                Kind = kind,
                Name = kind switch { "boss" => "冷场王", "heavy" => "大块头冷场", "mini" => "小股冷场", "rusher" => "催场客", _ => "冷场" },
            });
        }
        return def;
    }

    public event Action<Result> Finished;

    /// <summary>结算页点了「再坐一桌」：先结算本局，父节点收完账后可立刻重开（仅自由/今日）</summary>
    public bool WantRematch { get; private set; }

    /// <summary>给背包卡册读牌表：名字与收集进度只认这一份数据，不在 UI 里再抄一份。</summary>
    public static List<CardDef> CardCatalog()
    {
        var file = DataStore.LoadJson<ColdFile>("res://data/cards/ch18_cold.json") ?? new ColdFile();
        return file.Cards ?? new List<CardDef>();
    }

    // ---------- 数据结构（对应 ch18_cold.json） ----------
    public class CardDef
    {
        public string Id { get; set; } = "";
        public string Icon { get; set; } = "";
        public string Name { get; set; } = "";
        public string Source { get; set; } = "";
        public string SourceName { get; set; } = "";
        public string Row { get; set; } = "any";
        public int Atk { get; set; }
        public int Hp { get; set; }
        public int Cost { get; set; } = 1;
        public int Gen { get; set; }
        public string Text { get; set; } = "";
        public string OnPlace { get; set; } = "";
        /// <summary>被打散时触发的动词（giftOpen = 没拆的礼物：拆开抽 1 + 暖场 2）</summary>
        public string OnDeath { get; set; } = "";
    }

    /// <summary>连携套餐：两张指定的牌同桌一波，触发一次组合效果</summary>
    public class ComboDef
    {
        public string A { get; set; } = "";
        public string B { get; set; } = "";
        public string Name { get; set; } = "";
        public string Text { get; set; } = "";
        public string Effect { get; set; } = "";
    }

    public class ActionDef
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Text { get; set; } = "";
        public string Effect { get; set; } = "";
    }

    public class EnemyDef
    {
        public int Lane { get; set; }
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "normal"; // mini / normal / heavy / boss，数值由敌人曲线生成
    }

    public class WaveDef
    {
        public string Title { get; set; } = "";
        public string Intro { get; set; } = "";
        public List<EnemyDef> Enemies { get; set; } = new();
    }

    public class ColdFile
    {
        public int Atmosphere { get; set; } = 24;
        public int StartWarmth { get; set; } = 4;
        public int WaveWarmth { get; set; } = 3;
        public int MaxTicksPerWave { get; set; } = 6;
        // 评级阈值与公式口径统一在 data/numeric/numeric.json，这里不再存第二份
        public List<CardDef> Cards { get; set; } = new();
        public List<ActionDef> Actions { get; set; } = new();
        public List<WaveDef> Waves { get; set; } = new();
        public List<ComboDef> Combos { get; set; } = new();
    }

    private sealed class CardInst
    {
        public CardDef Def;
        public int Hp;
        public int Level = 1; // 驻场成长：每活过一波 +1 级
        public int MaxHp => Def.Hp + (Level - 1) * 2;
        public int AtkNow => Def.Atk + (Level - 1) / 2;
    }

    private sealed class EnemyInst
    {
        public string Name;
        public string Kind = "normal"; // 体型：催场客(rusher)专打后排，反击选目标时要看它
        public int Atk;
        public int Guard;
        public int Hp;
        public int Max;
    }

    private enum Phase { Deploy, Auto, Intermission, Done }

    private ColdFile cfg = new();
    private readonly List<CardDef> deck = new();
    private readonly List<CardDef> hand = new();
    private readonly CardInst[] front = new CardInst[3];
    private readonly CardInst[] back = new CardInst[3];
    private readonly EnemyInst[] enemies = new EnemyInst[3];
    private readonly List<string> cardsUsed = new();
    private readonly List<string> logLines = new();
    private readonly RandomNumberGenerator rng = new();

    private Phase phase = Phase.Deploy;
    private int wave = 1;
    private int atmosphere;
    private int maxAtmosphere;
    private int warmth;
    private int warmthPool;
    private int selected = -1;
    private bool bossDown;
    private bool finishedSent;
    private bool nextAtkBuff, nextShield, atkBuffWave, shieldWave;
    private int nextEnemyHpCut;

    // 数值策划线：伤害分项、连击、抽牌保底、成长换算（口径在 data/numeric/numeric.json）
    private int damageDealt, killCount, wavesCleared, comboStreak, drawsSinceFront, playerGrowth;
    private float critChanceBonus;

    private Label titleLabel, waveLabel, atmosphereLabel, warmthLabel, scoreLabel, collectLabel;
    private Label statusLabel;
    private readonly Button[] enemySlots = new Button[3];
    private readonly Button[] frontSlots = new Button[3];
    private readonly Button[] backSlots = new Button[3];
    private readonly TextureRect[] frontIcons = new TextureRect[3];
    private readonly TextureRect[] backIcons = new TextureRect[3];
    private static readonly System.Collections.Generic.Dictionary<string, Texture2D> iconCache = new();

    private static Texture2D LoadCardIcon(CardDef card)
    {
        if (card == null || string.IsNullOrEmpty(card.Icon))
            return null;
        if (!iconCache.TryGetValue(card.Icon, out var tex))
        {
            tex = ResourceLoader.Exists(card.Icon) ? GD.Load<Texture2D>(card.Icon) : null;
            iconCache[card.Icon] = tex;
        }
        return tex;
    }
    private HBoxContainer handRow, actionRow;
    private Button mainButton;
    private Button quitButton;
    private Button speedButton, recallButton;
    private Control settlePanel, tutorialPanel;
    private Label settleGrade, settleBody;

    public override void _Ready()
    {
        // 今日饭局用日期种子：同一天第几次打开，牌序都一样；平时随机
        if (DailyMode)
            rng.Seed = DailySeed;
        else
            rng.Randomize();
        cfg = DataStore.LoadJson<ColdFile>("res://data/cards/ch18_cold.json") ?? new ColdFile();
        atmosphere = maxAtmosphere = Math.Max(1, cfg.Atmosphere);
        baseMaxAtmosphere = maxAtmosphere;
        if (EasyMode)
        {
            maxAtmosphere += 6;
            atmosphere += 6;
        }
        warmth = cfg.StartWarmth;
        // 双线换算：剧情成长阶段反哺战斗（开始懂了 ≥60 分：开局暖场 +1；很懂了 ≥110：暴击 +5%）
        playerGrowth = GameManager.Instance?.Growth ?? 0;
        var stage = NumericData.StageOf(playerGrowth);
        warmth += NumericData.CombatWarmthBonus(playerGrowth);
        critChanceBonus = NumericData.CombatCritBonus(playerGrowth);
        BuildUi();
        BuildDeck();
        SpawnWavePreview();
        Log("她把一叠牌摊在桌上。冷场从玻璃那边过来，先守住这一桌。");
        if (NumericData.CombatWarmthBonus(playerGrowth) > 0)
            Log($"成长阶段《{stage.Title}》：开局暖场 +{NumericData.CombatWarmthBonus(playerGrowth)}。");
        if (critChanceBonus > 0)
            Log($"成长阶段《{stage.Title}》：她更容易先笑一下（暴击率 +{critChanceBonus:P0}）。");
        if (NumericData.StageIndex(playerGrowth) >= 2)
            Log($"成长阶段《{stage.Title}》：开局多抽一张牌。");
        if (cfg.Waves.Count > 0)
            Log($"第 1 波 · {cfg.Waves[0].Title}。先看冷场在哪一路，再放牌。");
        Refresh();
        ShowTutorialIfNeeded();
    }

    // ==================== 搭建 ====================

    private void BuildUi()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var dim = new ColorRect { Color = new Color(0.07f, 0.05f, 0.04f, 0.62f), MouseFilter = MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var board = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        var paper = new StyleBoxFlat
        {
            BgColor = new Color(0.94f, 0.90f, 0.82f, 0.98f),
            BorderColor = new Color(0.45f, 0.32f, 0.22f, 0.45f),
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
        };
        paper.SetCornerRadiusAll(16);
        board.AddThemeStyleboxOverride("panel", paper);
        board.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        board.OffsetLeft = 30; board.OffsetTop = 22; board.OffsetRight = -30; board.OffsetBottom = -22;
        AddChild(board);

        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 26);
        margin.AddThemeConstantOverride("margin_right", 26);
        margin.AddThemeConstantOverride("margin_top", 16);
        margin.AddThemeConstantOverride("margin_bottom", 14);
        board.AddChild(margin);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        margin.AddChild(col);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 22);
        titleLabel = MakeLabel("冷场保卫战", 28, new Color(0.22f, 0.16f, 0.1f));
        waveLabel = MakeLabel("", 21, new Color(0.42f, 0.3f, 0.2f));
        atmosphereLabel = MakeLabel("", 21, new Color(0.55f, 0.25f, 0.2f));
        warmthLabel = MakeLabel("", 21, new Color(0.25f, 0.35f, 0.5f));
        scoreLabel = MakeLabel("", 21, new Color(0.35f, 0.28f, 0.14f));
        collectLabel = MakeLabel("", 19, new Color(0.45f, 0.38f, 0.28f));
        head.AddChild(titleLabel);
        head.AddChild(waveLabel);
        head.AddChild(atmosphereLabel);
        head.AddChild(warmthLabel);
        head.AddChild(scoreLabel);
        var sp = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        head.AddChild(sp);
        head.AddChild(collectLabel);
        col.AddChild(head);

        col.AddChild(MakeCaption("冷场（三路）"));
        col.AddChild(MakeSlotRow(enemySlots, -1));
        col.AddChild(MakeSlotRow(frontSlots, 0));
        col.AddChild(MakeCaption("前排 · 挡"));
        col.AddChild(MakeSlotRow(backSlots, 1));
        col.AddChild(MakeCaption("后排 · 产暖场"));

        statusLabel = MakeLabel("", 19, new Color(0.25f, 0.18f, 0.12f));
        statusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        statusLabel.CustomMinimumSize = new Vector2(0, 62);
        col.AddChild(statusLabel);

        col.AddChild(MakeCaption("手牌（先点牌，再点格子；点已放的牌可收回重摆）"));
        handRow = MakeCardRow();
        col.AddChild(handRow);

        actionRow = MakeCardRow();
        actionRow.Visible = false;
        col.AddChild(actionRow);

        mainButton = new Button
        {
            Text = "开始这一波",
            CustomMinimumSize = new Vector2(320, 50),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        mainButton.AddThemeFontSizeOverride("font_size", 21);
        mainButton.Pressed += OnMainPressed;
        var hold = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        hold.AddChild(mainButton);
        col.AddChild(hold);

        // 中途收摊：打一半不想打了，按已经守住的波数评级结算（先弹确认，别误触）
        quitButton = new Button
        {
            Text = "打一半也行 · 收摊结算",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        quitButton.AddThemeFontSizeOverride("font_size", 17);
        quitButton.AddThemeColorOverride("font_color", new Color(0.45f, 0.34f, 0.22f, 0.8f));
        quitButton.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        quitButton.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        quitButton.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        quitButton.Pressed += () => ConfirmHost.Ask("cold.quit_title", "cold.quit_body", FinishEarly);
        var quitHold = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        quitHold.AddChild(quitButton);
        col.AddChild(quitHold);

        // 战斗小工具行：倍速（赶时间）+ 一键收回（布阵摆错了不用一张张点）
        var toolRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        toolRow.AddThemeConstantOverride("separation", 16);
        var toolHold = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        toolHold.AddChild(toolRow);
        col.AddChild(toolHold);

        speedButton = new Button { FocusMode = FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.PointingHand };
        speedButton.AddThemeFontSizeOverride("font_size", 17);
        speedButton.AddThemeColorOverride("font_color", new Color(0.45f, 0.34f, 0.22f, 0.9f));
        speedButton.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        speedButton.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        speedButton.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        speedButton.Pressed += () =>
        {
            speedMul = speedMul >= 2f ? 1f : 2f;
            Refresh();
        };
        toolRow.AddChild(speedButton);

        recallButton = new Button
        {
            Text = "收回全部牌",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        recallButton.AddThemeFontSizeOverride("font_size", 17);
        recallButton.AddThemeColorOverride("font_color", new Color(0.45f, 0.34f, 0.22f, 0.9f));
        recallButton.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        recallButton.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        recallButton.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        recallButton.Pressed += RecallAll;
        toolRow.AddChild(recallButton);

        difficultyButton = new Button
        {
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        difficultyButton.AddThemeFontSizeOverride("font_size", 17);
        difficultyButton.AddThemeColorOverride("font_color", new Color(0.45f, 0.34f, 0.22f, 0.9f));
        difficultyButton.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        difficultyButton.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        difficultyButton.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        difficultyButton.Pressed += ToggleDifficulty;
        toolRow.AddChild(difficultyButton);

        BuildSettlement();
        BuildTutorial();
    }

    // ==================== 结算与教学浮层 ====================

    private Control MakeOverlay(out VBoxContainer box)
    {
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Stop, Visible = false };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(560, 0) };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.96f, 0.92f, 0.84f, 0.99f),
            BorderColor = new Color(0.45f, 0.32f, 0.22f, 0.6f),
            ShadowColor = new Color(0, 0, 0, 0.35f),
            ShadowSize = 16,
        };
        style.SetCornerRadiusAll(18);
        style.SetBorderWidthAll(2);
        style.ContentMarginLeft = 34; style.ContentMarginRight = 34;
        style.ContentMarginTop = 26; style.ContentMarginBottom = 26;
        panel.AddThemeStyleboxOverride("panel", style);
        center.AddChild(panel);

        box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        panel.AddChild(box);
        return center;
    }

    private void BuildSettlement()
    {
        settlePanel = MakeOverlay(out var box);
        var title = MakeLabel("这一桌守完了", 24, new Color(0.42f, 0.3f, 0.2f));
        title.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(title);

        settleGrade = MakeLabel("", 84, new Color(0.55f, 0.38f, 0.14f));
        settleGrade.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(settleGrade);

        settleBody = MakeLabel("", 20, new Color(0.25f, 0.18f, 0.12f));
        settleBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(settleBody);

        // 自由挑战 / 今日饭局：结算页可直接再坐一桌，不用退菜单
        if (Endless || DailyMode)
        {
            var rematch = new Button { Text = "再坐一桌", FocusMode = FocusModeEnum.None };
            rematch.AddThemeFontSizeOverride("font_size", 21);
            rematch.Pressed += () =>
            {
                WantRematch = true;
                OnMainPressed();
            };
            box.AddChild(rematch);
        }

        var btn = new Button { Text = "收好卡册，回到饭桌", FocusMode = FocusModeEnum.None };
        btn.AddThemeFontSizeOverride("font_size", 21);
        btn.Pressed += OnMainPressed;
        box.AddChild(btn);
    }

    private void ShowSettlement()
    {
        int grade = Grade();
        settleGrade.Text = GradeName(grade);
        settleGrade.AddThemeColorOverride("font_color", grade switch
        {
            0 => new Color(0.72f, 0.5f, 0.1f),
            1 => new Color(0.25f, 0.4f, 0.62f),
            _ => new Color(0.45f, 0.42f, 0.38f),
        });

        var names = new List<string>();
        foreach (var card in cfg.Cards)
            if (cardsUsed.Contains(card.Id))
                names.Add(card.Name);

        string rewards = Endless ? "自由挑战战报 · 最佳评级会记进存档" : "Moment 票根 · 冷场卡册";
        if (!Endless && grade <= 1)
            rewards += "\nMoment 合照（背包和手机相册里各一份）";
        if (!Endless && grade == 0)
            rewards += "\n金卡 · 她先笑了一下";

        var sc = NumericData.Data.Score;
        int total = FinalScore();
        int battleGrowth = NumericData.BattleAward(grade);
        var stageNow = NumericData.StageOf(playerGrowth);
        settleBody.Text =
            $"分数 {total} · 气氛 {atmosphere} / {maxAtmosphere}" +
            (bossDown ? " · 冷场王打散了" : " · 冷场王没打散，也不记输") +
            $"\n得分构成：伤害 {damageDealt}×{sc.DamageWeight} · 击破 {killCount}×{sc.KillWeight} · 守波 {wavesCleared}×{sc.WaveClearWeight} · 气氛 {atmosphere}×{sc.AtmosphereWeight}" + (bossDown ? $" · 冷场王 +{sc.BossWeight}" : "") +
            "\n伤害公式：（攻击＋驻场成长－敌防）× 气氛系数 × 连击系数，她先笑一下暴击 ×1.8" +
            $"\n\n收进卡册 {names.Count} / {cfg.Cards.Count} 张：{string.Join("、", names)}" +
            $"\n\n带走：{rewards}" +
            (Endless
                ? $"\n这一场守住了 {wavesCleared} 波 · 成长按最佳评级补差额（重复挑战不刷分）"
                : $"\n成长 +{battleGrowth}（当前阶段《{stageNow.Title}》· 成长值 {playerGrowth}）");
        settlePanel.Visible = true;
        Punch(settleGrade, 1.25f);
        Sfx(grade == 0 ? AudioManager.SfxPartyPopper : AudioManager.SfxConfirm, -10f);
    }

    private void BuildTutorial()
    {
        tutorialPanel = MakeOverlay(out var box);
        var title = MakeLabel("冷场保卫战", 30, new Color(0.22f, 0.16f, 0.1f));
        title.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(title);

        var body = MakeLabel(
            "1 · 先看这一波冷场在哪一路。\n" +
            "2 · 点一张手牌，再点格子放下：前排挡，后排攒暖场。\n" +
            "3 · 点「开始这一波」，你的牌会自己打；每波结束再选一张行动卡。\n" +
            "4 · 气氛打空也不算输。五波走完，按分数评 S / A / B。",
            20, new Color(0.25f, 0.18f, 0.12f));
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(body);

        var btn = new Button { Text = "知道了，开始布阵", FocusMode = FocusModeEnum.None };
        btn.AddThemeFontSizeOverride("font_size", 21);
        btn.Pressed += () =>
        {
            tutorialPanel.Visible = false;
            GameManager.Instance?.RecordChoice("ch18_cold_taught", 1);
            Sfx(AudioManager.SfxConfirmSoft);
        };
        box.AddChild(btn);
    }

    private void ShowTutorialIfNeeded()
    {
        var gm = GameManager.Instance;
        if (gm != null && gm.ChoiceHistory.ContainsKey("ch18_cold_taught"))
            return;
        tutorialPanel.Visible = true;
    }

    // ==================== 动效与音效 ====================

    private void Punch(Control control, float scale = 1.12f)
    {
        if (control == null || !GodotObject.IsInstanceValid(control))
            return;
        control.PivotOffset = control.Size * 0.5f;
        control.Scale = Vector2.One * scale;
        var tween = CreateTween();
        tween.TweenProperty(control, "scale", Vector2.One, 0.28f)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    private void Flash(Control control, Color color)
    {
        if (control == null || !GodotObject.IsInstanceValid(control))
            return;
        control.Modulate = color;
        var tween = CreateTween();
        tween.TweenProperty(control, "modulate", Colors.White, 0.4f);
    }

    private void Sfx(string path, float volumeDb = -14f, float pitch = 1f)
    {
        AudioManager.Instance?.PlaySfx(path, volumeDb, 0.05f, pitch);
    }

    private HBoxContainer MakeCardRow()
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 9);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        return row;
    }

    private HBoxContainer MakeSlotRow(Button[] slots, int rowKind)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 10);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        for (int i = 0; i < 3; i++)
        {
            int lane = i;
            var btn = new Button
            {
                CustomMinimumSize = new Vector2(230, 76),
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            btn.AddThemeFontSizeOverride("font_size", 16);
            if (rowKind >= 0)
            {
                int rk = rowKind;
                btn.Pressed += () => OnSlotPressed(rk, lane);
                var icon = new TextureRect
                {
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                    MouseFilter = MouseFilterEnum.Ignore,
                    Visible = false,
                };
                icon.SetAnchorsPreset(LayoutPreset.CenterLeft);
                icon.OffsetLeft = 8; icon.OffsetTop = -28; icon.OffsetRight = 64; icon.OffsetBottom = 28;
                btn.AddChild(icon);
                if (rowKind == 0) frontIcons[lane] = icon; else backIcons[lane] = icon;
            }
            else
            {
                btn.Disabled = true;
            }
            slots[i] = btn;
            row.AddChild(btn);
        }
        return row;
    }

    // ==================== 牌组 ====================

    private void BuildDeck()
    {
        var byId = new Dictionary<string, CardDef>();
        foreach (var c in cfg.Cards)
            byId[c.Id] = c;
        // 起手保底三张：一件旧物、一张拾取、一张能挡的
        foreach (var id in new[] { "kazoo", "hot_cup", "window" })
            if (byId.TryGetValue(id, out var g))
                hand.Add(g);
        var rest = new List<CardDef>();
        foreach (var c in cfg.Cards)
            if (!hand.Contains(c))
                rest.Add(c);
        Shuffle(rest);
        deck.AddRange(rest);
        DrawCards(1);
        // 成长反哺（《开始懂》起）：开局多抽一张——数值线第一次在牌桌上有手感
        if (NumericData.StageIndex(playerGrowth) >= 2)
            DrawCards(1);
    }

    private void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.RandiRange(0, i);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private void DrawCards(int count)
    {
        while (count-- > 0 && deck.Count > 0)
        {
            // 抽牌保底：连抽 PityFrontDraws 次没摸到能站前面的牌，下一张从牌库里优先给
            int idx = 0;
            if (drawsSinceFront >= Math.Max(1, NumericData.Data.Economy.PityFrontDraws))
            {
                int frontIdx = deck.FindIndex(c => c.Row == "front" || c.Row == "any");
                if (frontIdx > 0)
                    idx = frontIdx;
            }
            var card = deck[idx];
            deck.RemoveAt(idx);
            hand.Add(card);
            drawsSinceFront = card.Row == "back" ? drawsSinceFront + 1 : 0;
        }
    }

    // ==================== 布阵 ====================

    private void OnSlotPressed(int rowKind, int lane)
    {
        if (phase != Phase.Deploy)
            return;
        var slots = rowKind == 0 ? front : back;
        string rowName = rowKind == 0 ? "front" : "back";

        if (selected < 0)
        {
            // 收回重摆
            if (slots[lane] != null)
            {
                var inst = slots[lane];
                slots[lane] = null;
                hand.Add(inst.Def);
                warmth += inst.Def.Cost;
                Log($"收回「{inst.Def.Name}」，重新摆。");
                Sfx(AudioManager.SfxCardFly, -16f, 1.1f);
                Refresh();
            }
            return;
        }

        if (selected >= hand.Count)
            return;
        var card = hand[selected];
        if (card.Row != "any" && card.Row != rowName)
        {
            Log($"「{card.Name}」只能放在{(card.Row == "front" ? "前排" : "后排")}。");
            Refresh();
            return;
        }
        if (slots[lane] != null)
        {
            Log("这一格有人了。先点它收回来，或者换一格。");
            Refresh();
            return;
        }
        if (warmth < card.Cost)
        {
            Log($"暖场不够：放「{card.Name}」要 {card.Cost}，现在只有 {warmth}。后排产暖场，下一波会补。");
            Refresh();
            return;
        }

        warmth -= card.Cost;
        hand.RemoveAt(selected);
        selected = -1;
        slots[lane] = new CardInst { Def = card, Hp = card.Hp };
        if (!cardsUsed.Contains(card.Id))
            cardsUsed.Add(card.Id);
        Log($"放下「{card.Name}」（{card.SourceName}）。{card.Text}");
        if (card.OnPlace == "heal2")
        {
            atmosphere = Math.Min(maxAtmosphere, atmosphere + 2);
            Log("气氛 +2。");
        }
        else if (card.OnPlace == "buffAtkAll")
        {
            nextAtkBuff = true;
            Log("歌单转起来了。下一波攻击 +1。");
        }
        else if (card.OnPlace == "draw")
        {
            DrawCards(1);
            Log("又抽了一张牌。");
            Sfx(AudioManager.SfxCardFly);
        }
        Refresh();
        Sfx(AudioManager.SfxItemPlace, -12f);
        Punch(slots == front ? frontSlots[lane] : backSlots[lane]);
        Flash(slots == front ? frontSlots[lane] : backSlots[lane], new Color(1.5f, 1.3f, 0.8f));
    }

    private void OnMainPressed()
    {
        if (phase == Phase.Done)
        {
            if (finishedSent)
                return;
            finishedSent = true;
            int finishGrade = Grade();
            // 上一局战报：菜单「玩法」抽屉可回看（不区分剧情/自由）
            GameManager.Instance?.RecordChoice("cold_last_grade", finishGrade);
            GameManager.Instance?.RecordChoice("cold_last_waves", wavesCleared);
            Finished?.Invoke(new Result
            {
                Grade = finishGrade,
                Score = FinalScore(),
                Atmosphere = atmosphere,
                BossDown = bossDown,
                Waves = wavesCleared,
                Easy = EasyMode,
                Daily = DailyMode,
                CardsUsed = new List<string>(cardsUsed),
            });
            return;
        }
        if (phase != Phase.Deploy)
            return;
        StartWave();
    }

    // ==================== 自动战斗 ====================

    private void SpawnWavePreview()
    {
        for (int i = 0; i < 3; i++)
            enemies[i] = null;
        var waveDef = WaveFor(wave);
        if (waveDef == null)
            return;
        // 敌人数值由波次曲线生成：HP/攻击随波次长，防御每两波 +1，体型(kind)只调倍率。
        var ec = NumericData.Data.EnemyCurve;
        foreach (var e in waveDef.Enemies)
        {
            float mul = e.Kind switch
            {
                "mini" => ec.MiniMul,
                "heavy" => ec.HeavyMul,
                "boss" => ec.BossMul,
                "rusher" => ec.RusherMul,
                _ => ec.NormalMul,
            };
            int hp = Math.Max(1, Mathf.RoundToInt((ec.HpBase + ec.HpPerWave * (wave - 1)) * mul));
            float atkF = ec.AtkBase + ec.AtkPerWave * (wave - 1);
            if (e.Kind == "mini")
                atkF *= ec.MiniAtkMul;
            else if (e.Kind == "rusher")
                atkF *= ec.RusherAtkMul; // 催场客：血薄手快，专挑后排下手
            int atk = Math.Max(1, Mathf.RoundToInt(atkF));
            if (EasyMode)
            {
                hp = Math.Max(1, Mathf.RoundToInt(hp * 0.75f));
                atk = Math.Max(1, Mathf.RoundToInt(atk * 0.8f));
            }
            int guard = Mathf.FloorToInt(ec.GuardPerWave * (wave - 1)) + (e.Kind == "boss" ? ec.BossGuardAdd : 0);
            enemies[e.Lane] = new EnemyInst { Name = e.Name, Kind = e.Kind, Atk = atk, Guard = guard, Hp = hp, Max = hp };
        }
    }

    private void StartWave()
    {
        var def = WaveFor(wave);
        if (def == null)
            return;
        atkBuffWave = nextAtkBuff; nextAtkBuff = false;
        shieldWave = nextShield; nextShield = false;
        comboAtkWave = comboCritWave = false;
        combosThisWave.Clear();
        CheckCombos(); // 连携套餐：两张对的牌同桌，这一波就多一层味道
        for (int i = 0; i < 3; i++)
        {
            if (enemies[i] == null)
                continue;
            enemies[i].Hp = Math.Max(1, enemies[i].Hp - nextEnemyHpCut);
            enemies[i].Max = enemies[i].Hp;
        }
        nextEnemyHpCut = 0;
        phase = Phase.Auto;
        Log($"第 {wave} 波 · {def.Title}。{def.Intro}");
        Sfx(AudioManager.SfxCardFly, -14f, 0.95f);
        Refresh();
        // 冷场入场：每一路冒头时弹一下，Boss 更沉
        for (int i = 0; i < 3; i++)
            if (enemies[i] != null)
                Punch(enemySlots[i], enemies[i].Name == "冷场王" ? 1.3f : 1.15f);
        _ = RunWave();
    }

    private async Task RunWave()
    {
        try
        {
            int maxTicks = Math.Max(1, cfg.MaxTicksPerWave);
            for (int tick = 1; tick <= maxTicks; tick++)
            {
                if (!IsInsideTree() || phase != Phase.Auto)
                    return;
                await Pause(0.7f);
                if (!IsInsideTree() || phase != Phase.Auto)
                    return;

                // 放置产出：后排 Gen 攒暖场池，4 点回 1 气氛
                int gen = 0;
                foreach (var inst in back)
                    if (inst != null) gen += inst.Def.Gen;
                bool genHealed = false;
                if (gen > 0)
                {
                    int per = Math.Max(1, NumericData.Data.Economy.WarmthPerAtmosphere);
                    warmthPool += gen;
                    int heal = warmthPool / per;
                    if (heal > 0)
                    {
                        warmthPool -= heal * per;
                        atmosphere = Math.Min(maxAtmosphere, atmosphere + heal);
                        genHealed = true;
                        Log($"后排产暖场 +{gen}，气氛回了 {heal}。");
                    }
                }

                // 我的牌先打（前排再后排，同路优先）。伤害分四层：
                // 基础层 max(1, 攻击+驻场成长+行动加成-敌防) × 气氛系数 × 连击系数，暴击再乘一层。
                var f = NumericData.Data.Formula;
                float atmoFactor = atmosphere >= f.AtmosphereHigh ? f.AtmosphereHighFactor
                    : atmosphere >= f.AtmosphereMid ? f.AtmosphereMidFactor : f.AtmosphereLowFactor;
                float comboFactor = Math.Min(f.ComboCap, 1f + comboStreak * f.ComboStep);
                bool tickHit = false;
                var hitLanes = new List<int>();
                var killedLanes = new List<int>();
                for (int lane = 0; lane < 3; lane++)
                {
                    var enemy = enemies[lane];
                    if (enemy == null)
                        continue;
                    foreach (var inst in new[] { front[lane], back[lane] })
                    {
                        if (inst == null || enemy.Hp <= 0)
                            continue;
                        int baseDmg = Math.Max(f.MinDamage, inst.AtkNow + (atkBuffWave || comboAtkWave ? 1 : 0) - enemy.Guard);
                        bool crit = rng.Randf() < f.CritChance + critChanceBonus + (comboCritWave ? 0.25f : 0f);
                        int dmg = Math.Max(f.MinDamage, Mathf.RoundToInt(baseDmg * atmoFactor * comboFactor * (crit ? f.CritFactor : 1f)));
                        int real = Math.Min(dmg, enemy.Hp);
                        enemy.Hp -= real;
                        damageDealt += real;
                        tickHit = true;
                        FloatText(enemySlots[lane], $"-{real}",
                            crit ? new Color(1f, 0.8f, 0.3f) : new Color(1f, 0.55f, 0.5f),
                            crit ? 30 : 22);
                        if (crit)
                        {
                            Log($"「{inst.Def.Name}」：她先笑了一下——暴击 {real}。");
                            FloatText(enemySlots[lane], "她先笑了一下", new Color(1f, 0.8f, 0.3f), 20);
                            Punch(enemySlots[lane], 1.18f);
                        }
                        if (!hitLanes.Contains(lane))
                            hitLanes.Add(lane);
                        if (enemy.Hp <= 0)
                        {
                            killCount++;
                            if (enemy.Name == "冷场王")
                                bossDown = true;
                            killedLanes.Add(lane);
                            Log($"「{inst.Def.Name}」打散了「{enemy.Name}」。");
                            enemies[lane] = null;
                            break;
                        }
                    }
                }
                comboStreak = tickHit ? comboStreak + 1 : 0;
                Refresh();
                if (genHealed)
                {
                    Flash(warmthLabel, new Color(1.5f, 1.35f, 0.8f));
                    Punch(warmthLabel, 1.18f);
                    Sfx(AudioManager.SfxConfirmSoft, -18f, 1.25f);
                }
                foreach (int lane in hitLanes)
                {
                    Flash(enemySlots[lane], new Color(1.6f, 0.75f, 0.7f));
                    if (killedLanes.Contains(lane))
                        Punch(enemySlots[lane], 1.22f);
                }
                if (hitLanes.Count > 0)
                    Sfx(AudioManager.SfxMetalTap, -16f, killedLanes.Count > 0 ? 0.9f : 1.05f);

                // 冷场反击：先打前排，没有前排打后排，再没有打气氛。
                // 例外是催场客：它专挑后排下手——后排不再是绝对安全的地方
                var hurtButtons = new List<Button>();
                bool atmosphereHurt = false;
                for (int lane = 0; lane < 3; lane++)
                {
                    var enemy = enemies[lane];
                    if (enemy == null || enemy.Hp <= 0)
                        continue;
                    CardInst target = null;
                    bool targetBack = false;
                    if (enemy.Kind == "rusher" && back[lane] != null)
                    {
                        target = back[lane];
                        targetBack = true;
                    }
                    else if (front[lane] != null)
                    {
                        target = front[lane];
                    }
                    else if (back[lane] != null)
                    {
                        target = back[lane];
                        targetBack = true;
                    }
                    if (target != null)
                    {
                        hurtButtons.Add(targetBack ? backSlots[lane] : frontSlots[lane]);
                        target.Hp -= enemy.Atk;
                        if (target.Hp <= 0)
                        {
                            Log($"「{target.Def.Name}」被「{enemy.Name}」打散了。");
                            OnCardDeath(target);
                            if (targetBack) back[lane] = null; else front[lane] = null;
                        }
                    }
                    else
                    {
                        int dmg = shieldWave ? (enemy.Atk + 1) / 2 : enemy.Atk;
                        atmosphere = Math.Max(0, atmosphere - dmg);
                        atmosphereHurt = true;
                        FloatText(atmosphereLabel, $"-{dmg}", new Color(1f, 0.5f, 0.45f), 24);
                        Log($"「{enemy.Name}」扑到桌子上，气氛 -{dmg}。");
                    }
                }
                Refresh();
                foreach (var btn in hurtButtons)
                    Flash(btn, new Color(1.6f, 0.7f, 0.65f));
                if (hurtButtons.Count > 0)
                    Sfx(AudioManager.SfxMetalTap, -18f, 0.8f);
                if (atmosphereHurt)
                {
                    Flash(atmosphereLabel, new Color(1.6f, 0.7f, 0.65f));
                    Punch(atmosphereLabel, 1.15f);
                    Sfx(AudioManager.SfxTick, -14f, 0.7f);
                    ShakeBoard(); // 冷场扑上桌那一下，整块牌桌跟着震——伤害要"砸"在眼睛上
                }

                if (AllEnemiesGone())
                    break;
            }

            if (!IsInsideTree())
                return;
            EndWave();
        }
        catch (Exception)
        {
            // 切场景时计时器可能落空，战斗面板已经不在了，不用报错
        }
    }

    private bool AllEnemiesGone()
    {
        foreach (var e in enemies)
            if (e != null && e.Hp > 0)
                return false;
        return true;
    }

    private void EndWave()
    {
        bool cleared = AllEnemiesGone();
        if (cleared)
        {
            wavesCleared++;
            Log($"第 {wave} 波守住了。");
            Sfx(AudioManager.SfxConfirm, -12f);
        }
        else
        {
            int left = 0;
            for (int i = 0; i < 3; i++)
                if (enemies[i] != null)
                {
                    left += shieldWave ? (enemies[i].Atk + 1) / 2 : enemies[i].Atk;
                    enemies[i] = null;
                }
            atmosphere = Math.Max(0, atmosphere - left);
            Log($"菜上来了，没打完的冷场散了。气氛 -{left}，不记输。");
        }
        atkBuffWave = shieldWave = false;

        // 还有没有下一波：剧情模式五波收摊；自由挑战打到气氛见底或上限为止
        bool moreWaves = Endless
            ? wave < EndlessCap && atmosphere > 0
            : wave < cfg.Waves.Count;

        // 驻场成长：活过这一波的牌升一级（生命上限 +2 并回 2，每两级攻击 +1，在伤害公式里生效）
        bool grew = false;
        for (int rowKind = 0; rowKind < 2; rowKind++)
        {
            var arr = rowKind == 0 ? front : back;
            var slots = rowKind == 0 ? frontSlots : backSlots;
            for (int lane = 0; lane < 3; lane++)
            {
                var inst = arr[lane];
                if (inst == null)
                    continue;
                inst.Level++;
                inst.Hp = Math.Min(inst.MaxHp, inst.Hp + 2);
                grew = true;
                if (moreWaves)
                    FloatText(slots[lane], $"Lv{inst.Level}", new Color(0.55f, 0.75f, 0.45f), 20);
            }
        }
        if (grew && moreWaves)
            Log("桌上的牌都熟了一点：等级 +1。");

        if (!moreWaves)
        {
            phase = Phase.Done;
            Log(Endless
                ? atmosphere <= 0
                    ? $"气氛见底了，这一桌守到第 {wave} 波。评级 {GradeName(Grade())}。"
                    : $"返场也打完了，一共 {wave} 波。评级 {GradeName(Grade())}。"
                : $"五波走完。评级 {GradeName(Grade())}。已收进卡册 {cardsUsed.Count} 张牌。");
            mainButton.Text = Endless ? "收好战报" : "收好卡册，回到饭桌";
            Refresh();
            ShowSettlement();
            return;
        }

        phase = Phase.Intermission;
        DrawCards(1);
        ShowActionChoices();
        Log("选一张行动卡，再布下一波的阵。");
        Refresh();
    }

    /// <summary>中途收摊：按已经守住的波数和当前分数直接评级结算（自动战斗循环看见 Done 会自己停）</summary>
    private void FinishEarly()
    {
        if (phase == Phase.Done)
            return;
        phase = Phase.Done;
        Log($"提前收摊。守住了 {wavesCleared} 波，评级 {GradeName(Grade())}。");
        mainButton.Text = Endless ? "收好战报" : "收好卡册，回到饭桌";
        Refresh();
        ShowSettlement();
    }

    // ==================== 波次间行动卡 ====================

    private List<ActionDef> actionChoices = new();

    private void ShowActionChoices()
    {
        actionChoices.Clear();
        var pool = new List<ActionDef>(cfg.Actions);
        Shuffle(pool);
        for (int i = 0; i < Math.Min(3, pool.Count); i++)
            actionChoices.Add(pool[i]);
        actionRow.Visible = true;
    }

    private void OnActionPressed(ActionDef action)
    {
        if (phase != Phase.Intermission)
            return;
        Sfx(AudioManager.SfxConfirmSoft, -12f);
        switch (action.Effect)
        {
            case "heal4":
                atmosphere = Math.Min(maxAtmosphere, atmosphere + 4);
                Log($"「{action.Name}」：气氛 +4。");
                break;
            case "atkBuff":
                nextAtkBuff = true;
                Log($"「{action.Name}」：下一波攻击 +1。");
                break;
            case "energy3":
                warmth += 3;
                Log($"「{action.Name}」：暖场 +3。");
                break;
            case "shield":
                nextShield = true;
                Log($"「{action.Name}」：下一波气氛受伤减半。");
                break;
            case "healCards2":
                foreach (var inst in front) if (inst != null) inst.Hp = Math.Min(inst.MaxHp, inst.Hp + 2);
                foreach (var inst in back) if (inst != null) inst.Hp = Math.Min(inst.MaxHp, inst.Hp + 2);
                Log($"「{action.Name}」：你的牌都回了 2 点。");
                break;
            case "weaken":
                nextEnemyHpCut = 3;
                Log($"「{action.Name}」：下一波敌人生命 -3。");
                break;
            default:
                Log($"「{action.Name}」。");
                break;
        }
        actionChoices.Clear();
        actionRow.Visible = false;
        wave++;
        warmth += cfg.WaveWarmth + BoardGen();
        SpawnWavePreview();
        phase = Phase.Deploy;
        var nextDef = WaveFor(wave);
        if (nextDef != null)
            Log($"下一波 · {nextDef.Title}。先看三路，再布阵。");
        Refresh();
    }

    private int BoardGen()
    {
        int gen = 0;
        foreach (var inst in back)
            if (inst != null) gen += inst.Def.Gen;
        return gen;
    }

    // ==================== 评级 ====================

    // 评分模型（权重在 numeric.json）：伤害×1 + 击破×10 + 守波×20 + 剩余气氛×4 + 冷场王 50
    private int FinalScore()
    {
        var s = NumericData.Data.Score;
        return damageDealt * s.DamageWeight
             + killCount * s.KillWeight
             + wavesCleared * s.WaveClearWeight
             + atmosphere * s.AtmosphereWeight
             + (bossDown ? s.BossWeight : 0);
    }

    private int Grade()
    {
        var s = NumericData.Data.Score;
        int total = FinalScore();
        if (total >= s.GradeSScore && atmosphere >= s.GradeSAtmosphere && (!s.GradeSRequiresBoss || bossDown))
            return 0;
        if (total >= s.GradeAScore)
            return 1;
        return 2;
    }

    private static string GradeName(int g) => g switch { 0 => "S", 1 => "A", _ => "B" };

    // ==================== 刷新 ====================

    private void Refresh()
    {
        if (titleLabel == null)
            return;
        // 布阵阶段把这一波的威胁量摆在明面上：总攻、总命、最高防御，方便对着布
        string threat = "";
        if (phase == Phase.Deploy)
        {
            int atkSum = 0, hpSum = 0, guardMax = 0;
            foreach (var e in enemies)
                if (e != null)
                {
                    atkSum += e.Atk;
                    hpSum += e.Max;
                    guardMax = Math.Max(guardMax, e.Guard);
                }
            if (hpSum > 0)
                threat = $" · 冷场总攻 {atkSum} / 总命 {hpSum}" + (guardMax > 0 ? $" / 最高防 {guardMax}" : "");
        }
        waveLabel.Text = Endless
            ? phase == Phase.Done ? "挑战结束" : $"第 {wave} 波 · 自由挑战{threat}"
            : phase == Phase.Done ? "五波打完" : $"第 {wave} / {cfg.Waves.Count} 波{threat}";
        atmosphereLabel.Text = atmosphere <= 7
            ? $"气氛 {atmosphere} / {maxAtmosphere}（桌子快凉了）"
            : $"气氛 {atmosphere} / {maxAtmosphere}";
        // 气氛告急：数字变警示红，玩家一眼知道该收着打了
        atmosphereLabel.AddThemeColorOverride("font_color",
            atmosphere <= 7 ? new Color(0.78f, 0.16f, 0.12f) : new Color(0.55f, 0.25f, 0.2f));
        warmthLabel.Text = $"暖场 {warmth}";
        scoreLabel.Text = comboStreak >= 1
            ? $"分数 {FinalScore()} · 连拍 {comboStreak}（伤害 ×{Math.Min(NumericData.Data.Formula.ComboCap, 1f + comboStreak * NumericData.Data.Formula.ComboStep):0.00}）"
            : $"分数 {FinalScore()}";
        collectLabel.Text = $"卡册 {cardsUsed.Count} / {cfg.Cards.Count}";

        for (int i = 0; i < 3; i++)
        {
            PaintEnemy(enemySlots[i], enemies[i]);
            PaintSlot(frontSlots[i], frontIcons[i], front[i], "前排 · 空");
            PaintSlot(backSlots[i], backIcons[i], back[i], "后排 · 空");
            frontSlots[i].Disabled = phase != Phase.Deploy;
            backSlots[i].Disabled = phase != Phase.Deploy;
        }

        statusLabel.Text = string.Join("\n", logLines);

        foreach (var child in handRow.GetChildren())
            child.QueueFree();
        if (phase == Phase.Deploy || phase == Phase.Intermission)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                int index = i;
                var card = hand[i];
                var btn = new Button
                {
                    CustomMinimumSize = new Vector2(148, 118),
                    FocusMode = FocusModeEnum.None,
                    Disabled = phase != Phase.Deploy,
                };
                StyleCardButton(btn, SourceColor(card.Source), selected == index);
                var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                col.OffsetLeft = 8; col.OffsetRight = -8; col.OffsetTop = 6; col.OffsetBottom = -6;
                col.AddThemeConstantOverride("separation", 2);
                btn.AddChild(col);
                var tex = LoadCardIcon(card);
                if (tex != null)
                {
                    var pic = new TextureRect
                    {
                        Texture = tex,
                        CustomMinimumSize = new Vector2(0, 52),
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                        MouseFilter = MouseFilterEnum.Ignore,
                    };
                    col.AddChild(pic);
                }
                var nameLabel = MakeLabel($"{card.Name} · 费{card.Cost}", 15, new Color(0.2f, 0.14f, 0.1f));
                nameLabel.HorizontalAlignment = HorizontalAlignment.Center;
                col.AddChild(nameLabel);
                var statLabel = MakeLabel($"{card.SourceName} 攻{card.Atk} 命{card.Hp} 暖{card.Gen}", 13, new Color(0.35f, 0.26f, 0.18f));
                statLabel.HorizontalAlignment = HorizontalAlignment.Center;
                col.AddChild(statLabel);
                // 连携预告：场上/手牌里能和谁成套，悬停时写进状态栏
                string comboHint = ComboHintFor(card.Id);
                if (!string.IsNullOrEmpty(comboHint))
                {
                    btn.MouseEntered += () =>
                    {
                        if (phase == Phase.Deploy)
                            statusLabel.Text = comboHint;
                    };
                }
                btn.Pressed += () =>
                {
                    if (phase != Phase.Deploy)
                        return;
                    selected = index;
                    Sfx(AudioManager.SfxClick, -16f);
                    string rowName = card.Row == "front" ? "前排" : card.Row == "back" ? "后排" : "任意排";
                    Log($"拿着「{card.Name}」（{rowName}）。{card.Text}");
                    if (!string.IsNullOrEmpty(comboHint))
                        Log(comboHint);
                    Refresh();
                };
                handRow.AddChild(btn);
            }
        }

        foreach (var child in actionRow.GetChildren())
            child.QueueFree();
        if (phase == Phase.Intermission)
        {
            foreach (var action in actionChoices)
            {
                var a = action;
                var btn = new Button
                {
                    Text = $"{a.Name}\n{a.Text}",
                    CustomMinimumSize = new Vector2(220, 72),
                    FocusMode = FocusModeEnum.None,
                };
                btn.AddThemeFontSizeOverride("font_size", 15);
                StyleCardButton(btn, new Color(0.72f, 0.55f, 0.62f), false);
                btn.Pressed += () => OnActionPressed(a);
                actionRow.AddChild(btn);
            }
        }

        if (quitButton != null)
            quitButton.Visible = phase != Phase.Done;
        if (speedButton != null)
        {
            speedButton.Visible = phase != Phase.Done;
            speedButton.Text = speedMul >= 2f ? "战斗速度 2×（点回 1×）" : "战斗速度 1×（点开 2×）";
        }
        if (recallButton != null)
        {
            bool anyPlaced = false;
            foreach (var slots in new[] { front, back })
                foreach (var inst in slots)
                    if (inst != null) anyPlaced = true;
            recallButton.Visible = phase == Phase.Deploy && anyPlaced;
        }
        if (difficultyButton != null)
        {
            // 难度只在自由桌（挑战/每日）开打前能换，剧情桌不掺和
            difficultyButton.Visible = (Endless || DailyMode) && wave == 1 && phase == Phase.Deploy;
            difficultyButton.Text = EasyMode ? "难度：轻松（点回标准）" : "难度：标准（点切轻松）";
        }
        mainButton.Disabled = phase == Phase.Auto || phase == Phase.Intermission;
        if (phase == Phase.Deploy)
            mainButton.Text = $"开始第 {wave} 波";
        else if (phase == Phase.Auto)
            mainButton.Text = "打着呢……";
        else if (phase == Phase.Intermission)
            mainButton.Text = "先选一张行动卡";
        else if (phase == Phase.Done)
            mainButton.Text = "收好卡册，回到饭桌";
    }

    private Tween shakeTween;

    /// <summary>牌桌微震：几帧小幅随机位移再归位（只在气氛挨打时用，滥用就廉价了）</summary>
    private void ShakeBoard()
    {
        if (GameSettings.Instance?.ReduceMotion == true)
            return; // 减弱动效开着：桌子稳稳的，不震
        shakeTween?.Kill();
        Position = Vector2.Zero;
        shakeTween = CreateTween();
        for (int i = 0; i < 5; i++)
            shakeTween.TweenProperty(this, "position",
                new Vector2(rng.RandfRange(-7f, 7f), rng.RandfRange(-5f, 5f)), 0.045f);
        shakeTween.TweenProperty(this, "position", Vector2.Zero, 0.06f);
    }

    /// <summary>伤害飘字：从目标头上浮起来再淡掉，暴击用金色大字。同屏最多 12 个，多了先收最老的。</summary>
    private readonly System.Collections.Generic.List<Label> floatLabels = new();

    private void FloatText(Control anchor, string text, Color color, int size = 22)
    {
        if (anchor == null || !IsInsideTree())
            return;
        while (floatLabels.Count >= 12)
        {
            var old = floatLabels[0];
            floatLabels.RemoveAt(0);
            if (GodotObject.IsInstanceValid(old))
                old.QueueFree();
        }
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore, ZIndex = 50 };
        floatLabels.Add(label);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.45f));
        label.AddThemeConstantOverride("shadow_offset_x", 2);
        label.AddThemeConstantOverride("shadow_offset_y", 2);
        AddChild(label);
        var rect = anchor.GetGlobalRect();
        var inv = GetGlobalTransform().AffineInverse();
        label.Position = inv * new Vector2(rect.Position.X + rect.Size.X / 2f - 24f, rect.Position.Y - 10f);
        float startY = label.Position.Y;
        var tw = label.CreateTween().SetParallel();
        tw.TweenProperty(label, "position:y", startY - 48f, 0.85f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(label, "modulate:a", 0f, 0.85f).SetDelay(0.15f);
        tw.Chain().TweenCallback(Callable.From(() =>
        {
            floatLabels.Remove(label);
            if (GodotObject.IsInstanceValid(label))
                label.QueueFree();
        }));
    }

    private void PaintEnemy(Button btn, EnemyInst e)
    {
        if (e == null)
        {
            btn.Text = "—";
            StyleCardButton(btn, new Color(0.82f, 0.8f, 0.76f), false);
            return;
        }
        // 布阵期标威胁：催场客点名后排；Boss 点名要守气氛
        string threat = "";
        if (phase == Phase.Deploy)
        {
            if (e.Kind == "rusher")
                threat = "\n⚠ 先打后排";
            else if (e.Kind == "boss")
                threat = "\n⚠ 冷场王";
            else if (e.Kind == "heavy")
                threat = "\n厚血";
        }
        string body = e.Guard > 0
            ? $"{e.Name}\n攻 {e.Atk}   防 {e.Guard}   命 {e.Hp}/{e.Max}"
            : $"{e.Name}\n攻 {e.Atk}   命 {e.Hp}/{e.Max}";
        btn.Text = body + threat;
        StyleCardButton(btn, e.Kind == "boss" || e.Name == "冷场王"
            ? new Color(0.35f, 0.32f, 0.45f)
            : e.Kind == "rusher" ? new Color(0.62f, 0.40f, 0.38f)
            : new Color(0.55f, 0.52f, 0.62f), false);
        btn.AddThemeColorOverride("font_color", Colors.White);
        btn.AddThemeColorOverride("font_disabled_color", Colors.White);
    }

    /// <summary>手牌悬停/点选时：告诉你这张牌和谁能连携（场上已有的优先提示）</summary>
    private string ComboHintFor(string cardId)
    {
        if (cfg.Combos == null || cfg.Combos.Count == 0)
            return "";
        var onBoard = new HashSet<string>();
        foreach (var inst in front)
            if (inst != null) onBoard.Add(inst.Def.Id);
        foreach (var inst in back)
            if (inst != null) onBoard.Add(inst.Def.Id);
        var inHand = new HashSet<string>();
        foreach (var c in hand)
            inHand.Add(c.Id);

        string NameOf(string id)
        {
            foreach (var c in cfg.Cards)
                if (c.Id == id) return c.Name;
            return id;
        }

        var ready = new List<string>();
        var almost = new List<string>();
        foreach (var combo in cfg.Combos)
        {
            string other = combo.A == cardId ? combo.B : combo.B == cardId ? combo.A : null;
            if (other == null)
                continue;
            if (onBoard.Contains(other))
                ready.Add($"连携就绪「{combo.Name}」· 桌上已有{NameOf(other)}");
            else if (inHand.Contains(other) || onBoard.Contains(cardId))
                almost.Add($"可连携「{combo.Name}」· 再放{NameOf(other)}");
            else
                almost.Add($"可连携「{combo.Name}」· 配{NameOf(other)}");
        }
        if (ready.Count > 0)
            return string.Join("；", ready);
        if (almost.Count > 0)
            return almost[0];
        return "";
    }

    private void PaintSlot(Button btn, TextureRect icon, CardInst inst, string emptyText)
    {
        if (inst == null)
        {
            btn.Text = emptyText;
            if (icon != null) icon.Visible = false;
            StyleCardButton(btn, new Color(0.9f, 0.86f, 0.78f), false);
            return;
        }
        btn.Text = $"      {inst.Def.Name} Lv{inst.Level}\n      攻 {inst.AtkNow}   命 {inst.Hp}/{inst.MaxHp}   暖 {inst.Def.Gen}";
        if (icon != null)
        {
            icon.Texture = LoadCardIcon(inst.Def);
            icon.Visible = icon.Texture != null;
        }
        StyleCardButton(btn, SourceColor(inst.Def.Source), false);
    }

    private static Color SourceColor(string source) => source switch
    {
        "memory" => new Color(0.86f, 0.76f, 0.6f),
        "pickup" => new Color(0.68f, 0.78f, 0.62f),
        "menu" => new Color(0.9f, 0.8f, 0.52f),
        _ => new Color(0.78f, 0.72f, 0.8f),
    };

    private static void StyleCardButton(Button btn, Color bg, bool selected)
    {
        var style = new StyleBoxFlat { BgColor = selected ? new Color(0.96f, 0.82f, 0.5f) : bg };
        style.SetCornerRadiusAll(10);
        if (selected)
        {
            style.BorderColor = new Color(0.5f, 0.34f, 0.16f);
            style.BorderWidthLeft = 3; style.BorderWidthTop = 3; style.BorderWidthRight = 3; style.BorderWidthBottom = 3;
        }
        btn.AddThemeStyleboxOverride("normal", style);
        btn.AddThemeStyleboxOverride("hover", style);
        btn.AddThemeStyleboxOverride("pressed", style);
        btn.AddThemeStyleboxOverride("disabled", style);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        var ink = new Color(0.2f, 0.14f, 0.1f);
        btn.AddThemeColorOverride("font_color", ink);
        btn.AddThemeColorOverride("font_disabled_color", ink);
    }

    private void Log(string line)
    {
        logLines.Add(line);
        while (logLines.Count > 3)
            logLines.RemoveAt(0);
        if (statusLabel != null)
            statusLabel.Text = string.Join("\n", logLines);
    }

    private float speedMul = 1f; // 战斗倍速（1×/2×，老玩家赶时间用）
    private int baseMaxAtmosphere; // 气氛上限基准（轻松难度 +6 是借的，切回来要还）
    private bool comboAtkWave, comboCritWave; // 本波连携加成（开波时由 CheckCombos 点亮）
    private readonly HashSet<string> combosThisWave = new();
    private Button difficultyButton;

    private async Task Pause(float seconds)
    {
        await ToSignal(GetTree().CreateTimer(seconds / speedMul), SceneTreeTimer.SignalName.Timeout);
    }

    /// <summary>一键收回全部已放的牌（布阵阶段，暖场全额退回，重新摆）</summary>
    private void RecallAll()
    {
        if (phase != Phase.Deploy)
            return;
        int n = 0;
        foreach (var slots in new[] { front, back })
            for (int lane = 0; lane < 3; lane++)
                if (slots[lane] != null)
                {
                    hand.Add(slots[lane].Def);
                    warmth += slots[lane].Def.Cost;
                    slots[lane] = null;
                    n++;
                }
        if (n == 0)
            return;
        selected = -1;
        Log($"把 {n} 张牌都收回来了，重新摆。");
        Sfx(AudioManager.SfxCardFly, -16f, 1.1f);
        Refresh();
    }

    /// <summary>牌被打散时的钩子：没拆的礼物会在这个时候自己拆开</summary>
    private void OnCardDeath(CardInst inst)
    {
        if (inst?.Def?.OnDeath == "giftOpen")
        {
            warmth += 2;
            DrawCards(1);
            Log($"「{inst.Def.Name}」拆开了：暖场 +2，又抽了一张牌。");
            Sfx(AudioManager.SfxItemPlace, -12f, 1.15f);
        }
    }

    /// <summary>
    /// 连携套餐检查（每波开打时）：两张对的牌都在桌上，这一波触发一次。
    /// 布阵从"摆数值"变成"凑味道"——卡册里写了配方，桌上见效。
    /// </summary>
    private void CheckCombos()
    {
        if (cfg.Combos == null || cfg.Combos.Count == 0)
            return;
        var onBoard = new HashSet<string>();
        foreach (var inst in front)
            if (inst != null) onBoard.Add(inst.Def.Id);
        foreach (var inst in back)
            if (inst != null) onBoard.Add(inst.Def.Id);

        foreach (var combo in cfg.Combos)
        {
            string key = combo.A + "+" + combo.B;
            if (combosThisWave.Contains(key) || !onBoard.Contains(combo.A) || !onBoard.Contains(combo.B))
                continue;
            combosThisWave.Add(key);
            switch (combo.Effect)
            {
                case "atkWave":
                    comboAtkWave = true;
                    break;
                case "critWave":
                    comboCritWave = true;
                    break;
                case "healCards2":
                    foreach (var inst in front) if (inst != null) inst.Hp = Math.Min(inst.MaxHp, inst.Hp + 2);
                    foreach (var inst in back) if (inst != null) inst.Hp = Math.Min(inst.MaxHp, inst.Hp + 2);
                    break;
                case "atmo3":
                    atmosphere = Math.Min(maxAtmosphere, atmosphere + 3);
                    break;
                case "warmth3":
                    warmth += 3;
                    break;
                case "draw1":
                    DrawCards(1);
                    break;
            }
            Log($"连携「{combo.Name}」——{combo.Text}");
            FloatText(warmthLabel, combo.Name, new Color(1f, 0.85f, 0.45f), 24);
            Sfx(AudioManager.SfxConfirmSoft, -14f, 1.3f);
            // 连携图鉴：第一次打出就入账（Journey / 成就「六味成席」认它）
            string catalogKey = "ch18_combo_" + combo.A + "+" + combo.B;
            if (GameManager.Instance != null && !GameManager.Instance.HasChoice(catalogKey))
            {
                GameManager.Instance.RecordChoice(catalogKey, 1);
                DialogueManager.Instance?.ShowMetaToast($"连携入册 · {combo.Name}", combo.Text);
            }
        }
    }

    /// <summary>连携图鉴表：Journey / 成就共用，不在别处再抄一份。</summary>
    public static List<ComboDef> ComboCatalog()
    {
        var file = DataStore.LoadJson<ColdFile>("res://data/cards/ch18_cold.json");
        return file?.Combos ?? new List<ComboDef>();
    }

    /// <summary>难度切换（只在自由挑战/今日饭局的第一波布阵时可点）：切完重摆本波预览</summary>
    private void ToggleDifficulty()
    {
        EasyMode = !EasyMode;
        if (EasyMode)
        {
            maxAtmosphere = baseMaxAtmosphere + 6;
            atmosphere += 6;
            Log("轻松一点：气氛更足，对面的冷场也收着劲。最佳评级会和标准分开记。");
        }
        else
        {
            maxAtmosphere = baseMaxAtmosphere;
            atmosphere = Math.Min(atmosphere, maxAtmosphere);
            Log("回到标准难度。");
        }
        SpawnWavePreview();
        Refresh();
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static Label MakeCaption(string text)
    {
        var label = MakeLabel(text, 16, new Color(0.45f, 0.36f, 0.26f));
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return label;
    }
}

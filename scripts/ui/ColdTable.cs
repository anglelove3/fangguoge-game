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
        public bool Practice;             // 练习局（不发剧情奖）
        public string DailyRuleId = "";
        public string DailyGoalId = "";
        public bool DailyGoalMet;
        public string DailyGoalProgress = "";
        public int Ticks;
        public int CardsLost;
        public int WarmthSpent;
        public int EfficiencyScore;
        public List<string> InterruptIds = new();
        public List<string> CardsUsed = new();
    }

    /// <summary>自由挑战模式：五波打完不收摊，冷场一波波返场，直到气氛见底或打满上限</summary>
    public bool Endless;

    /// <summary>轻松难度：敌人更软、气氛上限 +6。只在自由挑战/今日饭局里可切，剧情桌恒为标准</summary>
    public bool EasyMode;

    /// <summary>今日饭局：按日期定种子的固定局（五波），同一天打开多少次都是同一副牌序</summary>
    public bool DailyMode;
    public ulong DailySeed;

    /// <summary>练习局：不推进约会、不发成长/数值；只练手与补卡册</summary>
    public bool PracticeMode;

    /// <summary>结算页点了「练一桌 / 再练一桌」：父节点收账后重开练习局</summary>
    public bool WantPractice { get; private set; }

    private const int EndlessCap = 12;

    /// <summary>开局常驻的 9 张基础牌；其余按剧情/评级/连携解锁</summary>
    private static readonly HashSet<string> BaseCardIds = new()
    {
        "kazoo", "earphone", "hot_cup", "ticket", "beads", "window", "moon", "glass", "soup",
    };

    private enum DailyRuleKind { LowCost, BackBoost, RusherDay, ThickFront, WarmStart, CritDay, LeanDeck }
    private enum DailyGoalKind { Atmosphere12, InterruptThree, NoCardDeaths, Warmth10, TriggerCombo, Fast20, BossPoise }
    private DailyRuleKind dailyRule;
    private DailyGoalKind dailyGoal;
    private string dailyRuleName = "";
    private string dailyRuleDesc = "";
    private string dailyGoalName = "";
    private string dailyGoalDesc = "";
    private bool dailyBackBoost;
    private bool dailyLowCost;
    private bool dailyThickFront;
    private bool dailyLeanDeck;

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
        var list = file.Cards ?? new List<CardDef>();
        foreach (var extra in EconomyData.ShopCards)
        {
            if (extra == null || string.IsNullOrEmpty(extra.Id))
                continue;
            if (list.Exists(c => c.Id == extra.Id))
                continue;
            list.Add(extra);
        }
        return list;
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

    public class InterruptDef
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
        public List<InterruptDef> Interrupts { get; set; } = new();
        public List<WaveDef> Waves { get; set; } = new();
        public List<ComboDef> Combos { get; set; } = new();
    }

    private sealed class CardInst
    {
        public CardDef Def;
        public int Hp;
        public int BonusHp; // 今日规则等临时加血（算进 MaxHp）
        public int Level = 1; // 驻场成长：每活过一波 +1 级
        public int MaxHp => Def.Hp + BonusHp + (Level - 1) * 2;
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

    private enum Phase { Deploy, Auto, Interrupt, Intermission, Done }

    private ColdFile cfg = new();
    private readonly List<CardDef> deck = new();
    private readonly List<CardDef> hand = new();
    private readonly CardInst[] front = new CardInst[3];
    private readonly CardInst[] back = new CardInst[3];
    private readonly EnemyInst[] enemies = new EnemyInst[3];
    private readonly List<string> cardsUsed = new();
    private readonly List<string> interruptIds = new();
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
    private bool interruptUsedThisWave;
    private bool interruptCueShownThisWave;
    private bool interruptBackShieldThisTick;
    private int interruptNextHitReduction;
    private TaskCompletionSource<bool> interruptAwait;

    // 数值策划线：伤害分项、连击、抽牌保底、成长换算（口径在 data/numeric/numeric.json）
    private int damageDealt, killCount, wavesCleared, comboStreak, drawsSinceFront, playerGrowth;
    private int totalTicks, cardsLost, warmthSpent;
    private bool comboTriggered;
    private float critChanceBonus;

    private Label titleLabel, waveLabel, atmosphereLabel, warmthLabel, scoreLabel, collectLabel;
    private Label statusLabel;
    private Label interruptCue;
    private Label waveBanner;
    private Tween waveBannerTween;
    private Label handCaption;
    private Label dailyHudLabel;
    private readonly Button[] enemySlots = new Button[3];
    private readonly Button[] frontSlots = new Button[3];
    private readonly Button[] backSlots = new Button[3];
    private readonly ProgressBar[] enemyBars = new ProgressBar[3];
    private readonly ProgressBar[] frontBars = new ProgressBar[3];
    private readonly ProgressBar[] backBars = new ProgressBar[3];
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
    private Label settleGrade, settleBody, settleDetail, settleFormula;
    private Button settleDetailButton;
    private Label growthStripLabel;
    private Label showcaseCue;
    private ColdWatchers watchers;
    private string priorBgm = "";
    private const string CombatBgm = AudioManager.BgmCombat;

    public override void _Ready()
    {
        // 今日饭局用日期种子：同一天第几次打开，牌序都一样；平时随机
        if (DailyMode)
            rng.Seed = DailySeed;
        else
            rng.Randomize();
        cfg = DataStore.LoadJson<ColdFile>("res://data/cards/ch18_cold.json") ?? new ColdFile();
        cfg.Cards ??= new List<CardDef>();
        foreach (var extra in EconomyData.ShopCards)
        {
            if (extra == null || string.IsNullOrEmpty(extra.Id))
                continue;
            if (cfg.Cards.Exists(c => c.Id == extra.Id))
                continue;
            cfg.Cards.Add(extra);
        }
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
        if (DailyMode)
        {
            ApplyDailyRule();
            ApplyDailyGoal();
        }
        BuildUi();
        BuildDeck();
        SpawnWavePreview();
        if (PracticeMode)
            Log("练习桌。练完可以继续约会，成长和剧情奖只算第一次。");
        else
            Log("她把一叠牌摊在桌上。冷场从玻璃那边过来，先守住这一桌。");
        if (!string.IsNullOrEmpty(dailyRuleName))
            Log($"今日规则「{dailyRuleName}」——{dailyRuleDesc}");
        if (!string.IsNullOrEmpty(dailyGoalName))
            Log($"今日旁契「{dailyGoalName}」——{dailyGoalDesc}");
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
        PlayCombatBgm();
    }

    private void PlayCombatBgm()
    {
        var audio = AudioManager.Instance;
        if (audio == null)
            return;
        priorBgm = audio.CurrentBgmPath;
        if (priorBgm == CombatBgm)
            priorBgm = AudioManager.BgmSunTheme;
        audio.PlayBgm(CombatBgm, -18f, 0.8f);
    }

    private void RestoreChapterBgm()
    {
        var audio = AudioManager.Instance;
        if (audio == null || string.IsNullOrEmpty(priorBgm))
            return;
        if (GetParent() != null)
        {
            foreach (var child in GetParent().GetChildren())
                if (child != this && child is ColdTable)
                    return;
        }
        audio.PlayBgm(priorBgm, -16f, 1.1f);
        priorBgm = "";
    }

    private void ApplyDailyRule()
    {
        dailyRule = (DailyRuleKind)(DailySeed % 7);
        switch (dailyRule)
        {
            case DailyRuleKind.LowCost:
                dailyLowCost = true;
                dailyRuleName = "低费日";
                dailyRuleDesc = "每张牌费用至少少 1（最低 1）。";
                break;
            case DailyRuleKind.BackBoost:
                dailyBackBoost = true;
                dailyRuleName = "后排加温";
                dailyRuleDesc = "后排产暖场 +1。";
                break;
            case DailyRuleKind.RusherDay:
                dailyRuleName = "催场客日";
                dailyRuleDesc = "每一波多一位催场客，专打后排。";
                break;
            case DailyRuleKind.ThickFront:
                dailyThickFront = true;
                dailyRuleName = "前排加厚";
                dailyRuleDesc = "前排生命 +2。";
                break;
            case DailyRuleKind.WarmStart:
                warmth += 3;
                dailyRuleName = "开局暖场";
                dailyRuleDesc = "开局额外暖场 +3。";
                break;
            case DailyRuleKind.CritDay:
                critChanceBonus += 0.10f;
                dailyRuleName = "先笑日";
                dailyRuleDesc = "暴击率再 +10%。";
                break;
            default:
                dailyLeanDeck = true;
                dailyRuleName = "精简牌库";
                dailyRuleDesc = "今天只用 10 张已解锁的牌。";
                break;
        }
    }

    private void ApplyDailyGoal()
    {
        dailyGoal = (DailyGoalKind)((DailySeed / 7) % 7);
        switch (dailyGoal)
        {
            case DailyGoalKind.Atmosphere12:
                dailyGoalName = "留点余温";
                dailyGoalDesc = "收桌时气氛至少 12。";
                break;
            case DailyGoalKind.InterruptThree:
                dailyGoalName = "接住三句";
                dailyGoalDesc = "整桌至少插话 3 次。";
                break;
            case DailyGoalKind.NoCardDeaths:
                dailyGoalName = "都别落下";
                dailyGoalDesc = "没有牌被打散。";
                break;
            case DailyGoalKind.Warmth10:
                dailyGoalName = "省着暖";
                dailyGoalDesc = "暖场花费不超过 10。";
                break;
            case DailyGoalKind.TriggerCombo:
                dailyGoalName = "凑成一句";
                dailyGoalDesc = "触发至少一次连携。";
                break;
            case DailyGoalKind.Fast20:
                dailyGoalName = "趁热说完";
                dailyGoalDesc = "20 拍内守完五波。";
                break;
            default:
                dailyGoalName = "稳稳散席";
                dailyGoalDesc = "打散冷场王，并留下至少 10 点气氛。";
                break;
        }
    }

    /// <summary>这张牌是否已进成长卡池（基础 9 张恒开；其余看解锁账）</summary>
    public static bool CardUnlocked(string id)
    {
        if (string.IsNullOrEmpty(id) || BaseCardIds.Contains(id))
            return true;
        var gm = GameManager.Instance;
        if (gm == null)
            return true;
        // 小卖部牌只认购买账，不被老档「冷场全开」一并放行
        if (EconomyData.IsShopCard(id))
            return Economy.OwnsCard(id) || gm.HasChoice($"ch18_unlock_{id}");
        if (gm.HasChoice($"ch18_unlock_{id}") || gm.HasChoice($"ch18_card_{id}"))
            return true;
        // 老档：打过约会冷场的，默认全开，避免突然缩池
        if (gm.HasChoice("ch18_cold") && !gm.HasChoice("ch18_pool_v14"))
            return true;
        return false;
    }

    /// <summary>新牌入池：当场纸卡；已解锁则安静跳过</summary>
    public static void UnlockCard(string id, string toastBody = "")
    {
        if (string.IsNullOrEmpty(id) || BaseCardIds.Contains(id))
            return;
        var gm = GameManager.Instance;
        if (gm == null || gm.HasChoice($"ch18_unlock_{id}"))
            return;
        gm.RecordChoice($"ch18_unlock_{id}", 1);
        string name = id;
        foreach (var c in CardCatalog())
            if (c.Id == id) { name = c.Name; break; }
        GameManager.RaiseMetaToast($"冷场新牌 · {name}",
            string.IsNullOrEmpty(toastBody) ? "下次开桌，它会进牌库。" : toastBody);
    }

    /// <summary>按本局成绩解锁成长卡；首通约会冷场后记迁移旗，老档全开</summary>
    public static void UnlockProgressFromResult(Result result, bool storyFirstClear)
    {
        var gm = GameManager.Instance;
        if (gm == null || result == null)
            return;
        if (storyFirstClear && !gm.HasChoice("ch18_pool_v14"))
            gm.RecordChoice("ch18_pool_v14", 1);
        // 轻松局只练手感，不发成长卡
        if (result.Easy)
            return;

        UnlockCard("water", "守完一桌，服务员就来添水了。");
        UnlockCard("receipt_pad", "计分纸摊开，谁输谁赢都写。");
        if (result.Grade <= 1)
            UnlockCard("dessert_menu", "A 以上才舍得翻甜点单。");
        if (result.Waves >= 3 || result.Grade <= 1)
            UnlockCard("seat", "给还没来的人留着座位。");
        if (result.Grade == 0 || gm.HasChoice("ch18_combo_kazoo+moon") || gm.HasChoice("ch18_combo_kazoo+playlist"))
            UnlockCard("playlist", "她的歌单转起来了。");
        if (result.Grade == 0)
            UnlockCard("gift", "S 级才拆开的礼物。");
    }

    // ==================== 搭建 ====================

    private void BuildUi()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        // 最底层纸底：窗口比例变化 / 贴图缺失时也不露桌面
        var paper = new ColorRect
        {
            Color = new Color(0.96f, 0.93f, 0.88f, 1f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(paper);

        // 约会街景垫在桌下：桌面盖住纸面，四周仍能看见那一晚。
        var date = new TextureRect
        {
            Texture = ResourceLoader.Exists("res://assets/art/backgrounds/ch18_date_v3.jpg")
                ? GD.Load<Texture2D>("res://assets/art/backgrounds/ch18_date_v3.jpg")
                : null,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        date.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(date);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.28f }, MouseFilter = MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var board = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        board.AddThemeStyleboxOverride("panel", PaperUi.TableBoard());
        board.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // 略收左右外沿，给三路卡槽横向呼吸；桌角旁观者仍叠在外侧
        board.OffsetLeft = 14; board.OffsetTop = 18; board.OffsetRight = -14; board.OffsetBottom = -18;
        AddChild(board);

        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddThemeConstantOverride("margin_right", 18);
        margin.AddThemeConstantOverride("margin_top", 14);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        board.AddChild(margin);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        margin.AddChild(col);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 22);
        col.AddChild(PaperUi.MakePlayEyebrow("纸笺局 · 饭桌"));
        titleLabel = MakeLabel("冷场保卫战", 28, PaperUi.Ink);
        waveLabel = MakeLabel("", 21, PaperUi.InkSoft);
        atmosphereLabel = MakeLabel("", 21, new Color(0.55f, 0.25f, 0.2f));
        warmthLabel = MakeLabel("", 21, new Color(0.25f, 0.35f, 0.5f));
        scoreLabel = MakeLabel("", 21, new Color(0.35f, 0.28f, 0.14f));
        collectLabel = MakeLabel("", 19, PaperUi.Muted);
        head.AddChild(titleLabel);
        head.AddChild(waveLabel);
        head.AddChild(atmosphereLabel);
        head.AddChild(warmthLabel);
        head.AddChild(scoreLabel);
        var sp = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        head.AddChild(sp);
        interruptCue = MakeLabel("可以说一句", 19, PaperUi.Accent);
        interruptCue.Visible = false;
        head.AddChild(interruptCue);

        waveBanner = MakeLabel("", 28, new Color(0.42f, 0.24f, 0.12f));
        waveBanner.HorizontalAlignment = HorizontalAlignment.Center;
        waveBanner.Visible = false;
        waveBanner.ZIndex = 40;
        waveBanner.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(waveBanner);
        head.AddChild(collectLabel);
        col.AddChild(head);

        var dailyStrip = new PanelContainer
        {
            Visible = DailyMode,
            CustomMinimumSize = new Vector2(0, 34),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var dailyPaper = PaperUi.Panel(new Color(0.90f, 0.82f, 0.68f, 0.48f), 8, 1, 0);
        dailyPaper.ContentMarginLeft = 14;
        dailyPaper.ContentMarginRight = 14;
        dailyPaper.ContentMarginTop = 5;
        dailyPaper.ContentMarginBottom = 5;
        dailyStrip.AddThemeStyleboxOverride("panel", dailyPaper);
        dailyHudLabel = MakeLabel("", 16, PaperUi.InkSoft);
        dailyHudLabel.HorizontalAlignment = HorizontalAlignment.Center;
        dailyHudLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        dailyStrip.AddChild(dailyHudLabel);
        col.AddChild(dailyStrip);

        // 作品集演示才常驻成长条；正式饭桌默认藏起来，公式进结算「怎么算的」
        growthStripLabel = MakeLabel("", 16, PaperUi.InkSoft);
        growthStripLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        growthStripLabel.HorizontalAlignment = HorizontalAlignment.Center;
        growthStripLabel.Visible = false;
        col.AddChild(growthStripLabel);

        showcaseCue = MakeLabel("", 18, PaperUi.Accent);
        showcaseCue.HorizontalAlignment = HorizontalAlignment.Center;
        showcaseCue.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(showcaseCue);

        col.AddChild(MakeCaption("冷场（三路）"));
        col.AddChild(MakeSlotRow(enemySlots, -1));
        col.AddChild(MakeSlotRow(frontSlots, 0));
        col.AddChild(MakeCaption("前排 · 挡"));
        col.AddChild(MakeSlotRow(backSlots, 1));
        col.AddChild(MakeCaption("后排 · 产暖场"));

        // 1A：战报收成细条，只挤最近两行
        var logStrip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var logPaper = PaperUi.Panel(new Color(0.96f, 0.92f, 0.84f, 0.55f), 8, 1, 0);
        logPaper.ContentMarginLeft = 12;
        logPaper.ContentMarginRight = 12;
        logPaper.ContentMarginTop = 4;
        logPaper.ContentMarginBottom = 4;
        logStrip.AddThemeStyleboxOverride("panel", logPaper);
        statusLabel = MakeLabel("", 16, PaperUi.InkSoft);
        statusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        statusLabel.CustomMinimumSize = new Vector2(0, GameSettings.ScaledFont(34));
        logStrip.AddChild(statusLabel);
        col.AddChild(logStrip);

        handCaption = MakeCaption("手牌（先点牌，再点格子；点已放的牌可收回重摆）");
        col.AddChild(handCaption);
        handRow = MakeCardRow();
        col.AddChild(handRow);

        actionRow = MakeCardRow();
        actionRow.Visible = false;
        col.AddChild(actionRow);

        mainButton = new Button
        {
            Text = "开始这一波",
            CustomMinimumSize = new Vector2(320, 50),
        };
        PaperUi.StylePrimaryButton(mainButton, 21);
        mainButton.Pressed += OnMainPressed;
        var hold = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        hold.AddChild(mainButton);
        col.AddChild(hold);

        // 中途收摊：与纸笺局「先这样」对齐；按已守波数评级结算（先弹确认，别误触）
        quitButton = new Button { Text = "先这样 · 收摊结算" };
        PaperUi.StyleGhostButton(quitButton, 17);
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

        speedButton = new Button();
        PaperUi.StyleGhostButton(speedButton, 17);
        speedButton.Pressed += () =>
        {
            speedMul = speedMul >= 2f ? 1f : 2f;
            Refresh();
        };
        toolRow.AddChild(speedButton);

        recallButton = new Button { Text = "收回全部牌" };
        PaperUi.StyleGhostButton(recallButton, 17);
        recallButton.Pressed += RecallAll;
        toolRow.AddChild(recallButton);

        difficultyButton = new Button();
        PaperUi.StyleGhostButton(difficultyButton, 17);
        difficultyButton.Pressed += ToggleDifficulty;
        toolRow.AddChild(difficultyButton);

        // 桌边旁观者：全树 Ignore，Z 低于飘字/结算；视觉贴角不挡手牌与返回菜单
        watchers = new ColdWatchers { Name = "ColdWatchers", MouseFilter = MouseFilterEnum.Ignore, ZIndex = 8 };
        watchers.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(watchers);

        BuildSettlement();
        BuildTutorial();
        if (waveBanner != null)
            MoveChild(waveBanner, GetChildCount() - 1);
    }

    // ==================== 结算与教学浮层 ====================

    private Control MakeOverlay(out VBoxContainer box)
    {
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Stop, Visible = false };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(560, 0) };
        var style = PaperUi.Panel(radius: 18, border: 2, shadow: 16);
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
        var title = MakeLabel("这一桌守完了", 24, PaperUi.InkSoft);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(title);

        settleGrade = MakeLabel("", 84, PaperUi.Accent);
        settleGrade.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(settleGrade);

        settleBody = MakeLabel("", 20, PaperUi.Ink);
        settleBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(settleBody);

        // 公式/权重默认不铺桌面；点「怎么算的」再展开（作品集演示仍可一眼看）
        settleFormula = MakeLabel("", 17, PaperUi.Muted);
        settleFormula.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        settleFormula.HorizontalAlignment = HorizontalAlignment.Center;
        settleFormula.Visible = false;
        box.AddChild(settleFormula);

        settleDetail = MakeLabel("", 18, PaperUi.InkSoft);
        settleDetail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        settleDetail.Visible = false;
        box.AddChild(settleDetail);

        settleDetailButton = new Button { Text = "看这一局怎么算的" };
        PaperUi.StyleGhostButton(settleDetailButton, 19);
        settleDetailButton.Pressed += ToggleSettleDetail;
        box.AddChild(settleDetailButton);

        // 自由挑战 / 今日饭局：结算页可直接再坐一桌，不用退菜单
        if (Endless || DailyMode)
        {
            var rematch = new Button { Text = "再坐一桌" };
            PaperUi.StylePrimaryButton(rematch, 21);
            rematch.Pressed += () =>
            {
                WantRematch = true;
                OnMainPressed();
            };
            box.AddChild(rematch);
        }
        else
        {
            // 剧情桌 / 练习桌：趁热再战，不推进约会
            var practice = new Button
            {
                Text = PracticeMode ? "再练一桌" : "练一桌（不推进约会）",
            };
            PaperUi.StylePrimaryButton(practice, 21);
            practice.Pressed += () =>
            {
                WantPractice = true;
                OnMainPressed();
            };
            box.AddChild(practice);
        }

        var btn = new Button
        {
            Text = PracticeMode ? "练完了，继续约会"
                : Endless || DailyMode ? "收好卡册，回到饭桌"
                : "收好卡册，继续约会",
        };
        PaperUi.StylePrimaryButton(btn, 21);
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
        var stageNow = NumericData.StageOf(GameManager.Instance?.Growth ?? playerGrowth);
        var next = NumericData.NextStage(GameManager.Instance?.Growth ?? playerGrowth);
        string reaction = grade switch
        {
            0 => "她先笑了一下。这桌守住了。",
            1 => "冷场没把这晚拿走。她还在对面。",
            _ => "桌面凉了一截，人还坐着。下次可以更早接话。",
        };
        string growthLine = PracticeMode
            ? "成长 · 练习桌不发剧情成长奖（卡册仍可进）"
            : Endless
                ? "成长按最佳评级补差额，重复挑战不刷分。"
                : next == null
                    ? $"成长 +{battleGrowth} · 《{stageNow.Title}》"
                    : $"成长 +{battleGrowth} · 距《{next.Title}》还差 {Math.Max(0, next.Min - (GameManager.Instance?.Growth ?? playerGrowth))} 点";
        string diffLine = EasyMode ? "本局难度 · 轻松（最佳评级与标准分开记）" : "本局难度 · 标准";
        // B3：剧情桌 / 练习桌 / 自由 / 今日——结算页写清改了什么、没改什么
        // C2：正式不刷；练习/自由/今日保留可刷口（卡册·连携·旁契·成长差额）
        string ledgerLine = PracticeMode
            ? "本局分账 · 练习桌：不推进约会、不发剧情成长；可刷卡册/连携"
            : DailyMode
                ? (EasyMode
                    ? "本局分账 · 今日饭局·轻松：不计契约；换标准可刷旁契"
                    : "本局分账 · 今日饭局·标准：可重赴刷旁契；不推进约会剧情")
                : Endless
                    ? (EasyMode
                        ? "本局分账 · 自由·轻松：最佳评级分记；不发成长"
                        : "本局分账 · 自由·标准：可刷更好评级补成长差额；不推进约会")
                    : "本局分账 · 剧情桌：评级·卡册·成长·好感只发正式账一次（不可刷）";
        string sNeed =
            $"S 条件 · 分≥{sc.GradeSScore} · 气氛≥{sc.GradeSAtmosphere}" +
            (sc.GradeSRequiresBoss ? " · 须打散冷场王" : "");
        // 默认：反应 + 分账 + 带走；气氛/成长细节进「怎么算的」
        settleBody.Text =
            reaction +
            $"\n{ledgerLine}" +
            $"\n带走：{rewards.Replace("\n", " · ")}";
        if (DailyMode)
            settleBody.Text += $"\n今日旁契 {(DailyGoalMetNow() ? "接住了" : "还差一点")}";
        if (GameSettings.Instance?.ShowcaseHints == true)
        {
            settleBody.Text =
                reaction +
                $"\n{ledgerLine}" +
                $"\n{diffLine}" +
                $"\n气氛 {atmosphere} / {maxAtmosphere}" +
                (bossDown ? " · 冷场王打散了" : "") +
                (comboTriggered ? " · 本局触发过连携" : "") +
                $"\n带走：{rewards.Replace("\n", " · ")}" +
                $"\n{growthLine}" +
                $"\n{sNeed}";
            if (DailyMode)
                settleBody.Text += $"\n今日旁契 {(DailyGoalMetNow() ? "接住了" : "还差一点")}";
        }

        int warmthBonus = NumericData.CombatWarmthBonus(playerGrowth);
        float critBonus = NumericData.CombatCritBonus(playerGrowth);
        string formulaBlock =
            "伤害公式：（攻＋驻场成长－敌防）×气氛系数×连击 · 暴击×1.8" +
            $"\n成长反哺《{stageNow.Title}》：暖场+{warmthBonus} · 暴击+{critBonus:P0}" +
            $"\n评分权重：伤×{sc.DamageWeight} · 击破×{sc.KillWeight} · 守波×{sc.WaveClearWeight} · 气氛×{sc.AtmosphereWeight}" +
            $"\n{sNeed}";
        bool showcase = GameSettings.Instance?.ShowcaseHints == true;
        // C1：正式局点「怎么算的」也能展开公式；作品集演示常驻
        if (settleFormula != null)
        {
            settleFormula.Text = formulaBlock;
            settleFormula.Visible = showcase;
        }

        string dailyLines = DailyMode
            ? $"\n今日规矩「{dailyRuleName}」· {dailyRuleDesc}" +
              $"\n今日旁契「{dailyGoalName}」· {(DailyGoalMetNow() ? "✓ 已达成" : "未达成")}（{DailyGoalProgress()}）"
            : "";
        string efficiencyLines = Endless
            ? $"\n效率 {EfficiencyScore()} · {totalTicks} 拍 · 打散 {cardsLost} 张牌 · 暖场花费 {warmthSpent}"
            : "";
        settleDetail.Text =
            $"{ledgerLine}" +
            $"\n{diffLine}" +
            $"\n气氛 {atmosphere} / {maxAtmosphere}" +
            (bossDown ? " · 冷场王打散了" : "") +
            (comboTriggered ? " · 本局触发过连携" : "") +
            $"\n{growthLine}" +
            $"\n\n{formulaBlock}" +
            $"\n\n分数 {total}" +
            $"\n得分构成：伤害 {damageDealt}×{sc.DamageWeight} · 击破 {killCount}×{sc.KillWeight} · 守波 {wavesCleared}×{sc.WaveClearWeight} · 气氛 {atmosphere}×{sc.AtmosphereWeight}" +
            (bossDown ? $" · 冷场王 +{sc.BossWeight}" : "") +
            "\n伤害：（攻击＋驻场成长－敌防）× 气氛系数 × 连击系数，她先笑一下暴击 ×1.8" +
            $"\n收进卡册 {names.Count} / {cfg.Cards.Count} 张：{string.Join("、", names)}" +
            dailyLines + efficiencyLines;
        settleDetail.Visible = false;
        if (settleDetailButton != null)
            settleDetailButton.Text = "看这一局怎么算的";
        settlePanel.Visible = true;
        Punch(settleGrade, 1.25f);
        if (collectLabel != null)
            Punch(collectLabel, 1.12f);
        // 卡册旁白只在作品集演示常驻；默认结算两行已够，桌下再叠一句会抢焦
        if (showcase)
        {
            SetShowcaseCue(names.Count > 0
                ? $"卡册收纳 · 本局带进 {names.Count} 张：{string.Join("、", names)}"
                : "卡册收纳 · 这一局没有新牌入册");
        }
        Sfx(grade == 0 ? AudioManager.SfxPartyPopper : AudioManager.SfxConfirm, -10f);
    }

    private void ToggleSettleDetail()
    {
        if (settleDetail == null)
            return;
        settleDetail.Visible = !settleDetail.Visible;
        // C1：展开详情时同步亮公式条（作品集演示本就常驻，不因收起而关）
        if (settleFormula != null && GameSettings.Instance?.ShowcaseHints != true)
            settleFormula.Visible = settleDetail.Visible;
        if (settleDetailButton != null)
            settleDetailButton.Text = settleDetail.Visible ? "收起这一局的算法" : "看这一局怎么算的";
        Sfx(AudioManager.SfxConfirmSoft, -14f);
    }

    private void BuildTutorial()
    {
        tutorialPanel = MakeOverlay(out var box);
        var title = MakeLabel("冷场保卫战", 30, PaperUi.Ink);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(title);

        var scTut = NumericData.Data.Score;
        var body = MakeLabel(
            "1 · 先看这一波冷场在哪一路。\n" +
            "2 · 点一张手牌，再点格子放下：前排挡，后排攒暖场。\n" +
            "3 · 点「开始这一波」，牌会自己打。\n" +
            "4 · 插话令：每波一次——撑气氛 / 护后排减伤 / 或先听着；催场客专打后排，护后排更管用。\n" +
            "5 · 两张对味的牌同桌会亮连携（开波即触发）。\n" +
            $"6 · 气氛打空也不算输。S 要分≥{scTut.GradeSScore}、气氛≥{scTut.GradeSAtmosphere}" +
            (scTut.GradeSRequiresBoss ? "，还须打散冷场王" : "") + "；否则按 A / B。",
            20, PaperUi.Ink);
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(body);

        var btn = new Button { Text = "知道了，开始布阵" };
        PaperUi.StylePrimaryButton(btn, 21);
        btn.Pressed += () =>
        {
            tutorialPanel.Visible = false;
            GameManager.Instance?.RecordChoice("ch18_cold_taught", 1);
            // 首局布阵一句：旗标要到 StartWave 再写，否则下一拍 Refresh 会立刻收掉
            SetShowcaseCue("前排挡这一路，后排产暖场。摆好再开始第 1 波。");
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

    private void ApplyCardLift(Control wrap, bool selectedNow, bool hover)
    {
        if (wrap == null || !GodotObject.IsInstanceValid(wrap))
            return;
        wrap.PivotOffset = (wrap.Size.X > 1f ? wrap.Size : wrap.CustomMinimumSize) * 0.5f;
        float lift = selectedNow ? 1.08f : hover ? 1.05f : 1f;
        float y = selectedNow ? -10f : hover ? -6f : 0f;
        if (GameSettings.Instance?.ReduceMotion == true)
        {
            wrap.Scale = Vector2.One * (selectedNow ? 1.03f : 1f);
            wrap.Position = new Vector2(wrap.Position.X, y);
            return;
        }
        var tw = wrap.CreateTween().SetParallel();
        tw.TweenProperty(wrap, "scale", Vector2.One * lift, 0.12f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(wrap, "position:y", y, 0.12f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
    }

    private void ShowWaveBanner(string text)
    {
        if (waveBanner == null)
            return;
        waveBanner.Text = text;
        waveBanner.Visible = true;
        waveBanner.Modulate = new Color(1, 1, 1, 0);
        waveBanner.AnchorLeft = 0.5f;
        waveBanner.AnchorRight = 0.5f;
        waveBanner.AnchorTop = 0.18f;
        waveBanner.AnchorBottom = 0.18f;
        waveBanner.OffsetLeft = -280;
        waveBanner.OffsetRight = 280;
        waveBanner.OffsetTop = -8;
        waveBanner.OffsetBottom = 40;
        waveBannerTween?.Kill();
        waveBannerTween = CreateTween();
        waveBannerTween.TweenProperty(waveBanner, "modulate:a", 1f, 0.18f);
        waveBannerTween.TweenInterval(0.85f);
        waveBannerTween.TweenProperty(waveBanner, "modulate:a", 0f, 0.28f);
        waveBannerTween.TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(waveBanner))
                waveBanner.Visible = false;
        }));
        if (waveLabel != null)
            Punch(waveLabel, 1.12f);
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
        var row = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        row.AddThemeConstantOverride("separation", 12);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        for (int i = 0; i < 3; i++)
        {
            int lane = i;
            var btn = new Button
            {
                CustomMinimumSize = new Vector2(268, 92),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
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

            // 2A：槽底细命条（敌方威胁色 / 我方暖纸）
            var bar = new ProgressBar
            {
                MinValue = 0,
                MaxValue = 1,
                Value = 0,
                ShowPercentage = false,
                MouseFilter = MouseFilterEnum.Ignore,
                Visible = false,
            };
            bar.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
            bar.OffsetLeft = 12;
            bar.OffsetRight = -12;
            bar.OffsetTop = -11;
            bar.OffsetBottom = -4;
            PaperUi.StyleHpBar(bar, threat: rowKind < 0);
            btn.AddChild(bar);
            if (rowKind < 0) enemyBars[lane] = bar;
            else if (rowKind == 0) frontBars[lane] = bar;
            else backBars[lane] = bar;

            slots[i] = btn;
            row.AddChild(btn);
        }
        return row;
    }

    // ==================== 牌组 ====================

    private void BuildDeck()
    {
        var pool = new List<CardDef>();
        foreach (var c in cfg.Cards)
            if (CardUnlocked(c.Id))
                pool.Add(c);
        if (pool.Count == 0)
            pool.AddRange(cfg.Cards);

        if (dailyLeanDeck && pool.Count > 10)
        {
            Shuffle(pool);
            pool = pool.GetRange(0, 10);
        }

        var byId = new Dictionary<string, CardDef>();
        foreach (var c in pool)
            byId[c.Id] = c;
        // 起手保底三张：一件旧物、一张拾取、一张能挡的（若已解锁）
        foreach (var id in new[] { "kazoo", "hot_cup", "window" })
            if (byId.TryGetValue(id, out var g))
                hand.Add(g);
        var rest = new List<CardDef>();
        foreach (var c in pool)
            if (!hand.Contains(c))
                rest.Add(c);
        Shuffle(rest);
        deck.AddRange(rest);
        DrawCards(1);
        // 成长反哺（《开始懂》起）：开局多抽一张——数值线第一次在牌桌上有手感
        if (NumericData.StageIndex(playerGrowth) >= 2)
            DrawCards(1);
    }

    private int EffectiveCost(CardDef def)
    {
        int cost = Math.Max(1, def?.Cost ?? 1);
        if (dailyLowCost)
            cost = Math.Max(1, cost - 1);
        return cost;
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
                int refund = EffectiveCost(inst.Def);
                warmth += refund;
                warmthSpent = Math.Max(0, warmthSpent - refund);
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
        int cost = EffectiveCost(card);
        if (warmth < cost)
        {
            Log($"暖场不够：放「{card.Name}」要 {cost}，现在只有 {warmth}。后排产暖场，下一波会补。");
            Refresh();
            return;
        }

        warmth -= cost;
        warmthSpent += cost;
        hand.RemoveAt(selected);
        selected = -1;
        int bonus = dailyThickFront && rowName == "front" ? 2 : 0;
        slots[lane] = new CardInst { Def = card, BonusHp = bonus, Hp = card.Hp + bonus };
        if (!cardsUsed.Contains(card.Id))
            cardsUsed.Add(card.Id);
        // 手牌长说明：首枚落子后再收短，避免教学浮层底下就被烧旗
        if (GameManager.Instance != null && !GameManager.Instance.HasChoice("ch18_hand_taught"))
            GameManager.Instance.RecordChoice("ch18_hand_taught", 1);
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
                Practice = PracticeMode,
                DailyRuleId = DailyMode ? DailyRuleIdOf(dailyRule) : "",
                DailyGoalId = DailyMode ? DailyGoalIdOf(dailyGoal) : "",
                DailyGoalMet = DailyMode && DailyGoalMetNow(),
                DailyGoalProgress = DailyMode ? DailyGoalProgress() : "",
                Ticks = totalTicks,
                CardsLost = cardsLost,
                WarmthSpent = warmthSpent,
                EfficiencyScore = Endless ? EfficiencyScore() : 0,
                InterruptIds = new List<string>(interruptIds),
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
        // 今日规则：催场客日——空车道塞一位催场客
        if (DailyMode && dailyRule == DailyRuleKind.RusherDay)
        {
            for (int lane = 0; lane < 3; lane++)
            {
                if (enemies[lane] != null)
                    continue;
                float mul = ec.RusherMul;
                int hp = Math.Max(1, Mathf.RoundToInt((ec.HpBase + ec.HpPerWave * (wave - 1)) * mul));
                int atk = Math.Max(1, Mathf.RoundToInt((ec.AtkBase + ec.AtkPerWave * (wave - 1)) * ec.RusherAtkMul));
                if (EasyMode)
                {
                    hp = Math.Max(1, Mathf.RoundToInt(hp * 0.75f));
                    atk = Math.Max(1, Mathf.RoundToInt(atk * 0.8f));
                }
                enemies[lane] = new EnemyInst { Name = "催场客", Kind = "rusher", Atk = atk, Guard = 0, Hp = hp, Max = hp };
                break;
            }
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
        interruptUsedThisWave = false;
        interruptCueShownThisWave = false;
        interruptBackShieldThisTick = false;
        interruptNextHitReduction = 0;
        interruptAwait = null;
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
        interruptCue.Text = $"第 {wave} 波 · 留一句话的位置";
        Log($"第 {wave} 波 · {def.Title}。{def.Intro}");
        ShowWaveBanner($"第 {wave} 波 · {def.Title}");
        // 首波开打：收掉「布阵一次」旁白，后续波留给连携提示
        if (wave == 1)
            GameManager.Instance?.RecordChoice("ch18_deploy_taught", 1);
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
                totalTicks++;

                // 放置产出：后排 Gen 攒暖场池，4 点回 1 气氛
                int gen = 0;
                foreach (var inst in back)
                    if (inst != null) gen += inst.Def.Gen + (dailyBackBoost ? 1 : 0);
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
                        FloatText(enemySlots[lane], crit ? $"-{real}  ×1.8" : $"-{real}",
                            crit ? new Color(1f, 0.8f, 0.3f) : new Color(1f, 0.55f, 0.5f),
                            crit ? 30 : 22);
                        PulseHpBar(enemyBars[lane]);
                        if (crit)
                        {
                            Log($"「{inst.Def.Name}」：她先笑了一下——暴击 {real}。");
                            FloatText(enemySlots[lane], "她先笑了一下", new Color(1f, 0.8f, 0.3f), 22);
                            Flash(enemySlots[lane], new Color(1.55f, 1.28f, 0.55f));
                            Punch(enemySlots[lane], 1.22f);
                            if (warmthLabel != null)
                                Flash(warmthLabel, new Color(1.45f, 1.28f, 0.72f));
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
                if (comboStreak >= 3 && comboStreak % 2 == 1 && atmosphereLabel != null)
                    FloatText(atmosphereLabel, $"连击 ×{comboFactor:0.00}", new Color(0.95f, 0.72f, 0.34f), 18);
                if (hitLanes.Count > 0)
                    Sfx(AudioManager.SfxMetalTap, -16f, killedLanes.Count > 0 ? 0.9f : 1.05f);

                // 丁 · 冷场插话令：每波一次，正好落在我方出手与冷场反击之间。
                if (!interruptUsedThisWave && !AllEnemiesGone())
                {
                    if (!interruptCueShownThisWave)
                    {
                        interruptCueShownThisWave = true;
                        interruptCue.Text = $"第 {wave} 波 · 话到嘴边了";
                        Log("先看清桌上的冷场，再接一句。");
                        Refresh();
                        Punch(interruptCue, 1.16f);
                        Flash(interruptCue, new Color(1.42f, 1.18f, 0.78f));
                        await Pause(0.55f);
                    }
                    if (!AllEnemiesGone())
                        await OfferInterrupt();
                    if (!IsInsideTree() || phase != Phase.Auto)
                        return;
                }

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
                        int dmg = enemy.Atk;
                        if (interruptNextHitReduction > 0)
                        {
                            int cut = Math.Min(dmg, interruptNextHitReduction);
                            dmg -= cut;
                            interruptNextHitReduction = 0;
                            Log($"那句插话接住了这一下，伤害 -{cut}。");
                        }
                        if (targetBack && interruptBackShieldThisTick)
                            dmg = (dmg + 1) / 2;
                        target.Hp -= dmg;
                        // D1：催场打后排时桌面反馈更响
                        if (enemy.Kind == "rusher" && targetBack && backSlots[lane] != null)
                        {
                            FloatText(backSlots[lane], "催场→后排", new Color(0.82f, 0.32f, 0.22f), 18);
                            Punch(backSlots[lane], 1.12f);
                        }
                        if (target.Hp <= 0)
                        {
                            Log($"「{target.Def.Name}」被「{enemy.Name}」打散了。");
                            OnCardDeath(target);
                            if (targetBack) back[lane] = null; else front[lane] = null;
                        }
                    }
                    else
                    {
                        int dmg = enemy.Atk;
                        if (interruptNextHitReduction > 0)
                        {
                            int cut = Math.Min(dmg, interruptNextHitReduction);
                            dmg -= cut;
                            interruptNextHitReduction = 0;
                            Log($"那句插话接住了这一下，伤害 -{cut}。");
                        }
                        if (shieldWave)
                            dmg = (dmg + 1) / 2;
                        atmosphere = Math.Max(0, atmosphere - dmg);
                        atmosphereHurt = true;
                        FloatText(atmosphereLabel, $"-{dmg}", new Color(1f, 0.5f, 0.45f), 24);
                        Log($"「{enemy.Name}」扑到桌子上，气氛 -{dmg}。");
                    }
                }
                interruptBackShieldThisTick = false;
                Refresh();
                foreach (var btn in hurtButtons)
                {
                    Flash(btn, new Color(1.6f, 0.7f, 0.65f));
                    PulseHpBarOn(btn);
                }
                if (hurtButtons.Count > 0)
                    Sfx(AudioManager.SfxMetalTap, -18f, 0.8f);
                if (atmosphereHurt)
                {
                    Flash(atmosphereLabel, new Color(1.6f, 0.7f, 0.65f));
                    Punch(atmosphereLabel, 1.15f);
                    Sfx(AudioManager.SfxTick, -14f, 0.7f);
                    ShakeBoard(); // 冷场扑上桌那一下，整块牌桌跟着震——伤害要"砸"在眼睛上
                    watchers?.PulseHit();
                }

                if (AllEnemiesGone())
                    break;
            }

            if (!IsInsideTree())
                return;
            EndWave();
        }
        catch (Exception ex)
        {
            // 切场景时计时器可能落空；其它异常要打出来，别让玩家卡在 Auto 黑箱里
            if (!IsInsideTree())
                return;
            GD.PrintErr($"[冷场] 波次异常：{ex.GetType().Name}: {ex.Message}");
            try { EndWave(); }
            catch { phase = Phase.Done; }
        }
    }

    private bool AllEnemiesGone()
    {
        foreach (var e in enemies)
            if (e != null && e.Hp > 0)
                return false;
        return true;
    }

    private readonly List<InterruptDef> interruptChoices = new();

    private async Task OfferInterrupt()
    {
        if (phase != Phase.Auto || interruptUsedThisWave || AllEnemiesGone())
            return;

        interruptChoices.Clear();
        var pool = new List<InterruptDef>(cfg.Interrupts ?? new List<InterruptDef>());
        if (pool.Count == 0)
        {
            pool.Add(new InterruptDef { Id = "warm_line", Name = "撑一下气氛", Text = "气氛 +2", Effect = "atmo2" });
            pool.Add(new InterruptDef { Id = "cover_back", Name = "护住后排", Text = "这一拍后排少挨一点", Effect = "backShieldTick" });
            pool.Add(new InterruptDef { Id = "name_it", Name = "点破尴尬", Text = "下一次反击伤害 -2", Effect = "reduceNextHit2" });
        }
        Shuffle(pool);
        for (int i = 0; i < Math.Min(3, pool.Count); i++)
            interruptChoices.Add(pool[i]);

        phase = Phase.Interrupt;
        interruptAwait = new TaskCompletionSource<bool>();
        interruptCue.Text = "选一句接住这一拍";
        Log("话到嘴边了。点亮的那几句里选一句，也可以先听着。");
        // 旗标挪到真正接话/先听着之后写，好让本拍 Refresh 仍能亮首局插话旁白
        var gmTeach = GameManager.Instance;
        if (gmTeach != null && !gmTeach.HasChoice("ch18_interrupt_taught"))
        {
            DialogueManager.Instance?.ShowMetaToast(
                "插话令",
                "战斗中途可以接一句——撑气氛、护后排，或先听着。每波只有一次。");
        }
        Refresh();
        if (interruptCue != null)
        {
            Punch(interruptCue, 1.18f);
            Flash(interruptCue, new Color(1.45f, 1.18f, 0.75f));
        }
        if (actionRow != null)
            Punch(actionRow, 1.04f);
        watchers?.PulseListen();

        var pending = interruptAwait;
        try
        {
            await pending.Task;
        }
        catch (OperationCanceledException)
        {
            // 提前收摊或离开场景：等待到这里就轻轻停下。
        }
        finally
        {
            if (ReferenceEquals(interruptAwait, pending))
                interruptAwait = null;
        }
        // 让插话闪光停一拍，再接敌人反击
        await Pause(0.3f);
    }

    private void OnInterruptPressed(InterruptDef interrupt)
    {
        if (phase != Phase.Interrupt || interrupt == null)
            return;

        interruptUsedThisWave = true;
        interruptIds.Add(interrupt.Id);
        if (GameManager.Instance != null && !GameManager.Instance.HasChoice("ch18_interrupt_taught"))
            GameManager.Instance.RecordChoice("ch18_interrupt_taught", 1);
        switch (interrupt.Effect)
        {
            case "atmo2":
                atmosphere = Math.Min(maxAtmosphere, atmosphere + 2);
                Log($"「{interrupt.Name}」——气氛 +2。");
                break;
            case "backShieldTick":
                interruptBackShieldThisTick = true;
                Log($"「{interrupt.Name}」——这一拍，后排有人照应。");
                break;
            case "reduceNextHit2":
                interruptNextHitReduction = Math.Max(interruptNextHitReduction, 2);
                Log($"「{interrupt.Name}」——下一次反击伤害 -2。");
                break;
            case "healCards1":
                foreach (var inst in front) if (inst != null) inst.Hp = Math.Min(inst.MaxHp, inst.Hp + 1);
                foreach (var inst in back) if (inst != null) inst.Hp = Math.Min(inst.MaxHp, inst.Hp + 1);
                Log($"「{interrupt.Name}」——桌上的牌都缓回 1 点。");
                break;
            default:
                Log($"「{interrupt.Name}」——话落下了。");
                break;
        }
        // 4A：选中瞬间短闪光 + 桌边旁白飘字
        if (actionRow != null)
        {
            Flash(actionRow, new Color(1.35f, 1.18f, 0.72f));
            Punch(actionRow, 1.05f);
            FloatText(actionRow, $"「{interrupt.Name}」", new Color(0.72f, 0.42f, 0.18f), 20);
        }
        watchers?.PulseListen();
        SetShowcaseCue($"插话 · 「{interrupt.Name}」——桌上气氛跟着偏了一点。");
        // 桌角 FloatText 已反馈；MetaToast 仅作品集演示再弹，减噪音
        if (GameSettings.Instance?.ShowcaseHints == true)
            DialogueManager.Instance?.ShowMetaToast("插话", $"「{interrupt.Name}」落下去。对面听进去了。");
        FlashInterruptEffect(interrupt.Effect);
        CloseInterrupt();
        Sfx(AudioManager.SfxConfirmSoft, -15f, 1.1f);
    }

    private void FlashInterruptEffect(string effect)
    {
        switch (effect)
        {
            case "atmo2":
                FloatText(atmosphereLabel, "气氛 +2", new Color(0.95f, 0.72f, 0.34f), 21);
                Flash(atmosphereLabel, new Color(1.45f, 1.28f, 0.78f));
                Punch(atmosphereLabel, 1.14f);
                break;
            case "backShieldTick":
                for (int lane = 0; lane < back.Length; lane++)
                    if (back[lane] != null)
                        Flash(backSlots[lane], new Color(0.78f, 1.12f, 1.45f));
                break;
            case "reduceNextHit2":
                for (int lane = 0; lane < enemies.Length; lane++)
                    if (enemies[lane] != null)
                        Flash(enemySlots[lane], new Color(0.82f, 1.05f, 1.42f));
                break;
            case "healCards1":
                for (int lane = 0; lane < front.Length; lane++)
                {
                    if (front[lane] != null)
                    {
                        Flash(frontSlots[lane], new Color(0.82f, 1.35f, 0.90f));
                        PulseHpBar(frontBars[lane]);
                    }
                    if (back[lane] != null)
                    {
                        Flash(backSlots[lane], new Color(0.82f, 1.35f, 0.90f));
                        PulseHpBar(backBars[lane]);
                    }
                }
                break;
        }
    }

    private void SkipInterrupt()
    {
        if (phase != Phase.Interrupt)
            return;
        if (actionRow != null)
        {
            Flash(actionRow, new Color(1.08f, 1.05f, 0.95f));
            FloatText(actionRow, "先听着", PaperUi.Muted, 18);
        }
        interruptUsedThisWave = true;
        if (GameManager.Instance != null && !GameManager.Instance.HasChoice("ch18_interrupt_taught"))
            GameManager.Instance.RecordChoice("ch18_interrupt_taught", 1);
        Log("先听着。这一波就听到这儿。");
        CloseInterrupt();
        Sfx(AudioManager.SfxClick, -18f);
    }

    private void CloseInterrupt()
    {
        interruptChoices.Clear();
        actionRow.Visible = false;
        phase = Phase.Auto;
        Refresh();
        interruptAwait?.TrySetResult(true);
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
        interruptBackShieldThisTick = false;
        interruptNextHitReduction = 0;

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
        ShowWaveBanner(cleared ? $"第 {wave} 波守住了" : $"第 {wave} 波散了 · 气氛还在");
        Refresh();
    }

    /// <summary>中途收摊：按已经守住的波数和当前分数直接评级结算（自动战斗循环看见 Done 会自己停）</summary>
    private void FinishEarly()
    {
        if (phase == Phase.Done)
            return;
        phase = Phase.Done;
        interruptAwait?.TrySetCanceled();
        interruptAwait = null;
        interruptChoices.Clear();
        if (actionRow != null)
            actionRow.Visible = false;
        Log($"提前收摊。守住了 {wavesCleared} 波，评级 {GradeName(Grade())}。");
        mainButton.Text = Endless ? "收好战报" : "收好卡册，回到饭桌";
        Refresh();
        ShowSettlement();
    }

    public override void _ExitTree()
    {
        interruptAwait?.TrySetCanceled();
        interruptAwait = null;
        RestoreChapterBgm();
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
            if (inst != null) gen += inst.Def.Gen + (dailyBackBoost ? 1 : 0);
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

    private bool DailyGoalMetNow()
    {
        if (DailyMode && wavesCleared < 5)
            return false;
        return dailyGoal switch
        {
            DailyGoalKind.Atmosphere12 => atmosphere >= 12,
            DailyGoalKind.InterruptThree => interruptIds.Count >= 3,
            DailyGoalKind.NoCardDeaths => cardsLost == 0,
            DailyGoalKind.Warmth10 => warmthSpent <= 10,
            DailyGoalKind.TriggerCombo => comboTriggered,
            DailyGoalKind.Fast20 => totalTicks <= 20,
            _ => bossDown && atmosphere >= 10,
        };
    }

    private static string DailyRuleIdOf(DailyRuleKind rule) => rule switch
    {
        DailyRuleKind.LowCost => "low_cost",
        DailyRuleKind.BackBoost => "back_boost",
        DailyRuleKind.RusherDay => "rusher_day",
        DailyRuleKind.ThickFront => "thick_front",
        DailyRuleKind.WarmStart => "warm_start",
        DailyRuleKind.CritDay => "crit_day",
        _ => "lean_deck",
    };

    private static string DailyGoalIdOf(DailyGoalKind goal) => goal switch
    {
        DailyGoalKind.Atmosphere12 => "atmosphere_12",
        DailyGoalKind.InterruptThree => "interrupt_3",
        DailyGoalKind.NoCardDeaths => "no_card_deaths",
        DailyGoalKind.Warmth10 => "warmth_10",
        DailyGoalKind.TriggerCombo => "trigger_combo",
        DailyGoalKind.Fast20 => "finish_20_ticks",
        _ => "boss_poise",
    };

    private string DailyGoalProgress()
    {
        string progress = dailyGoal switch
        {
            DailyGoalKind.Atmosphere12 => $"气氛 {atmosphere} / 12",
            DailyGoalKind.InterruptThree => $"已接 {interruptIds.Count} / 3 句",
            DailyGoalKind.NoCardDeaths => cardsLost == 0 ? "还没有牌掉队" : $"已有 {cardsLost} 张牌被打散",
            DailyGoalKind.Warmth10 => $"已花 {warmthSpent} / 10 暖场",
            DailyGoalKind.TriggerCombo => comboTriggered ? "连携已经接上" : "还没凑成连携",
            DailyGoalKind.Fast20 => $"用了 {totalTicks} / 20 拍",
            _ => $"冷场王{(bossDown ? "已散" : "还在")} · 气氛 {atmosphere} / 10",
        };
        return DailyMode && wavesCleared < 5
            ? $"守住 {wavesCleared} / 5 波 · {progress}"
            : progress;
    }

    private int EfficiencyScore()
    {
        return Math.Max(0,
            wavesCleared * 120
            + atmosphere * 4
            + (bossDown ? 50 : 0)
            - totalTicks * 3
            - cardsLost * 25
            - warmthSpent * 2);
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
        // 5A：气氛数字旁挂温标，不再单独贴片
        string vibe = ColdWatchers.VibeWord(atmosphere, maxAtmosphere);
        atmosphereLabel.Text = atmosphere <= 7
            ? $"气氛 {atmosphere} / {maxAtmosphere} · {vibe}"
            : $"气氛 {atmosphere} / {maxAtmosphere} · {vibe}";
        atmosphereLabel.AddThemeColorOverride("font_color",
            atmosphere <= 7
                ? new Color(0.78f, 0.16f, 0.12f)
                : ColdWatchers.VibeColor(atmosphere, maxAtmosphere));
        warmthLabel.Text = $"暖场 {warmth}";
        var scHud = NumericData.Data.Score;
        string sHud = phase == Phase.Done
            ? ""
            : $" · S：分≥{scHud.GradeSScore}/气≥{scHud.GradeSAtmosphere}" +
              (scHud.GradeSRequiresBoss ? (bossDown ? "/王✓" : "/须打王") : "");
        scoreLabel.Text = comboStreak >= 1
            ? $"分数 {FinalScore()} · 连拍 {comboStreak}（伤害 ×{Math.Min(NumericData.Data.Formula.ComboCap, 1f + comboStreak * NumericData.Data.Formula.ComboStep):0.00}）{sHud}"
            : $"分数 {FinalScore()}{sHud}";
        collectLabel.Text = $"卡册 {cardsUsed.Count} / {cfg.Cards.Count}";
        // 布阵时：差一张就能凑的连携预告（上镜「组合技可读」）
        if (phase == Phase.Deploy)
            HintNearCombos();
        if (dailyHudLabel != null && DailyMode)
        {
            string done = phase == Phase.Done && DailyGoalMetNow() ? "✓ " : "";
            dailyHudLabel.Text =
                $"今日规则「{dailyRuleName}」· {dailyRuleDesc}　｜　今日旁契「{dailyGoalName}」· {dailyGoalDesc} · {done}{DailyGoalProgress()}";
        }

        watchers?.Sync(
            atmosphere,
            maxAtmosphere,
            interruptActive: phase == Phase.Interrupt || (interruptCue != null && interruptCue.Visible),
            comboLit: comboTriggered || comboAtkWave || comboCritWave,
            justHit: false);

        for (int i = 0; i < 3; i++)
        {
            PaintEnemy(enemySlots[i], enemyBars[i], enemies[i]);
            PaintSlot(frontSlots[i], frontIcons[i], frontBars[i], front[i], "前排 · 座位");
            PaintSlot(backSlots[i], backIcons[i], backBars[i], back[i], "后排 · 座位");
            PaintLaneThreat(i);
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
                var wrap = new Control
                {
                    CustomMinimumSize = new Vector2(156, 176),
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                var btn = new Button
                {
                    CustomMinimumSize = new Vector2(156, 168),
                    FocusMode = FocusModeEnum.None,
                    Disabled = phase != Phase.Deploy,
                };
                btn.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                wrap.AddChild(btn);
                StyleCardButton(btn, SourceColor(card.Source), selected == index);
                ApplyCardLift(wrap, selected == index, hover: false);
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
                        CustomMinimumSize = new Vector2(0, 92),
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                        MouseFilter = MouseFilterEnum.Ignore,
                    };
                    col.AddChild(pic);
                }
                var nameLabel = MakeLabel($"{card.Name} · 费{EffectiveCost(card)}", 15, new Color(0.2f, 0.14f, 0.1f));
                nameLabel.HorizontalAlignment = HorizontalAlignment.Center;
                col.AddChild(nameLabel);
                var statLabel = MakeLabel($"攻{card.Atk}  命{card.Hp}  暖{card.Gen}", 13, new Color(0.35f, 0.26f, 0.18f));
                statLabel.HorizontalAlignment = HorizontalAlignment.Center;
                col.AddChild(statLabel);
                btn.TooltipText = string.IsNullOrEmpty(card.Text) ? card.Name : $"{card.Name}\n{card.Text}";
                // 连携预告与完整说明：悬停/焦点时展开
                string comboHint = ComboHintFor(card.Id);
                btn.MouseEntered += () =>
                {
                    if (phase != Phase.Deploy)
                        return;
                    ApplyCardLift(wrap, selected == index, hover: true);
                    statusLabel.Text = string.IsNullOrEmpty(comboHint)
                        ? card.Text
                        : $"{card.Text}  {comboHint}";
                };
                btn.MouseExited += () => ApplyCardLift(wrap, selected == index, hover: false);
                btn.FocusEntered += () =>
                {
                    if (phase == Phase.Deploy)
                        statusLabel.Text = card.Text;
                };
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
                handRow.AddChild(wrap);
            }
        }

        foreach (var child in actionRow.GetChildren())
            child.QueueFree();
        actionRow.Visible = phase == Phase.Intermission || phase == Phase.Interrupt;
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
                StyleCardButton(btn, new Color(0.90f, 0.80f, 0.72f), false);
                btn.Pressed += () => OnActionPressed(a);
                actionRow.AddChild(btn);
            }
        }
        else if (phase == Phase.Interrupt)
        {
            foreach (var interrupt in interruptChoices)
            {
                var choice = interrupt;
                var btn = new Button
                {
                    Text = $"{choice.Name}\n{choice.Text}",
                    CustomMinimumSize = new Vector2(228, 88),
                    FocusMode = FocusModeEnum.None,
                };
                PaperUi.StyleInterruptButton(btn, skip: false);
                btn.Pressed += () => OnInterruptPressed(choice);
                actionRow.AddChild(btn);
            }
            var skip = new Button
            {
                Text = "先听着\n这波不接话",
                CustomMinimumSize = new Vector2(188, 88),
                FocusMode = FocusModeEnum.None,
            };
            PaperUi.StyleInterruptButton(skip, skip: true);
            skip.Pressed += SkipInterrupt;
            actionRow.AddChild(skip);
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
            // 自由桌 / 练习桌开打前可换；剧情桌不掺和（练习桌方便录演示）
            difficultyButton.Visible = (Endless || DailyMode || PracticeMode) && wave == 1 && phase == Phase.Deploy;
            difficultyButton.Text = EasyMode
                ? "难度：轻松 · 最佳分记 · 不计契约/成长（点回标准）"
                : "难度：标准 · 可刷最佳/旁契（点切轻松）";
        }
        if (growthStripLabel != null)
        {
            // C2：成长反哺对照条常驻——战前一眼看见阶段有用
            var stage = NumericData.StageOf(playerGrowth);
            int wb = NumericData.CombatWarmthBonus(playerGrowth);
            float cb = NumericData.CombatCritBonus(playerGrowth);
            growthStripLabel.Visible = true;
            growthStripLabel.Text =
                $"成长《{stage.Title}》→ 战斗：暖场 +{wb} · 暴击 +{cb:P0}" +
                (NumericData.StageIndex(playerGrowth) >= 2 ? " · 开局多抽 1" : "");
        }
        if (handCaption != null)
        {
            // 长说明只靠首枚落子（或作品集演示）收短，不在 Refresh 里提前烧旗
            bool longHand = GameSettings.Instance?.ShowcaseHints == true
                || GameManager.Instance?.HasChoice("ch18_hand_taught") != true;
            handCaption.Text = phase == Phase.Interrupt
                ? (longHand ? "插话（点亮的一句接住这一拍；先听着也行）" : "插话 · 选一句，或先听着")
                : phase == Phase.Intermission
                    ? (longHand ? "行动卡（三选一，定下一波节奏）" : "行动卡 · 三选一")
                    : (longHand
                        ? "手牌（先点牌，再点格子；点已放的牌可收回重摆）"
                        : "手牌 · 先点牌，再点格子");
        }
        if (interruptCue != null)
        {
            interruptCue.Visible = (phase == Phase.Auto && !interruptUsedThisWave && !AllEnemiesGone())
                || phase == Phase.Interrupt;
            interruptCue.Text = phase == Phase.Interrupt ? "选一句接住这一拍" : "可以说一句";
            interruptCue.AddThemeFontSizeOverride("font_size",
                GameSettings.ScaledFont(phase == Phase.Interrupt ? 20 : 18));
            interruptCue.AddThemeColorOverride("font_color",
                phase == Phase.Interrupt
                    ? new Color(0.72f, 0.38f, 0.16f)
                    : PaperUi.Accent);
        }
        mainButton.Disabled = phase == Phase.Auto || phase == Phase.Interrupt || phase == Phase.Intermission;
        bool showcase = GameSettings.Instance?.ShowcaseHints == true;
        if (phase == Phase.Deploy)
        {
            mainButton.Text = $"开始第 {wave} 波";
            // 首局布阵旁白一次；之后留给「连携差一张」，作品集演示才每波重挂
            bool firstDeploy = wave == 1
                && GameManager.Instance?.HasChoice("ch18_deploy_taught") != true;
            if (showcase || firstDeploy)
            {
                bool hasRusher = false;
                foreach (var e in enemies)
                    if (e != null && e.Kind == "rusher")
                    {
                        hasRusher = true;
                        break;
                    }
                SetShowcaseCue(hasRusher
                    ? $"布阵 · 催场客专打后排——后排别空着，或插话护后排。（第 {wave} 波）"
                    : $"布阵 · 前排挡冷场，后排产暖场。看清三路再落子。（第 {wave} 波）");
            }
        }
        else if (phase == Phase.Auto)
            mainButton.Text = "打着呢……";
        else if (phase == Phase.Interrupt)
        {
            mainButton.Text = "选上面一句 · 本钮先不用";
            bool firstInterrupt = GameManager.Instance?.HasChoice("ch18_interrupt_taught") != true;
            if (showcase || firstInterrupt)
                SetShowcaseCue("插话令 · 每波一次：撑气氛 / 护后排减伤（克催场）/ 或先听着。");
        }
        else if (phase == Phase.Intermission)
        {
            mainButton.Text = "先选一张行动卡";
            if (showcase)
                SetShowcaseCue("波间行动 · 三选一，定下一波节奏。");
        }
        else if (phase == Phase.Done)
            mainButton.Text = "收好卡册，回到饭桌";
    }

    /// <summary>上镜短旁白：布阵 / 插话 / 连携时一句，方便口播。</summary>
    private void SetShowcaseCue(string text)
    {
        if (showcaseCue == null)
            return;
        showcaseCue.Text = text ?? "";
        showcaseCue.Visible = !string.IsNullOrEmpty(text);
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

    private void PaintEnemy(Button btn, ProgressBar bar, EnemyInst e)
    {
        if (e == null)
        {
            btn.Text = "—";
            PaperUi.StyleEmptySlot(btn);
            if (bar != null) bar.Visible = false;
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
        StyleCardButton(btn, PaperUi.EnemyFill(e.Kind, e.Name), false);
        if (e.Kind == "rusher" || e.Kind == "boss" || e.Name == "冷场王")
        {
            btn.AddThemeColorOverride("font_color", PaperUi.Ink);
            btn.AddThemeColorOverride("font_disabled_color", PaperUi.InkSoft);
        }
        if (bar != null)
        {
            bar.Visible = true;
            bar.MaxValue = Math.Max(1, e.Max);
            bar.Value = Math.Clamp(e.Hp, 0, e.Max);
            PaperUi.StyleHpBar(bar, threat: true);
        }
    }

    /// <summary>A2：命条平时淡，受击/回血时闪一下。</summary>
    private void PulseHpBar(ProgressBar bar)
    {
        if (bar == null || !GodotObject.IsInstanceValid(bar) || !bar.Visible)
            return;
        if (GameSettings.Instance?.ReduceMotion == true)
        {
            bar.Modulate = new Color(1f, 1f, 1f, 0.55f);
            return;
        }
        bar.Modulate = new Color(1.35f, 1.12f, 0.88f, 1f);
        var tw = CreateTween();
        tw.TweenProperty(bar, "modulate", new Color(1f, 1f, 1f, 0.55f), 0.38f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
    }

    private void PulseHpBarOn(Button slot)
    {
        if (slot == null)
            return;
        foreach (var child in slot.GetChildren())
            if (child is ProgressBar bar)
                PulseHpBar(bar);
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

    private void PaintSlot(Button btn, TextureRect icon, ProgressBar bar, CardInst inst, string emptyText)
    {
        if (inst == null)
        {
            btn.Text = emptyText;
            if (icon != null) icon.Visible = false;
            if (bar != null) bar.Visible = false;
            PaperUi.StyleEmptySlot(btn);
            return;
        }
        btn.Text = $"{inst.Def.Name}  Lv{inst.Level}\n攻{inst.AtkNow}  命{inst.Hp}/{inst.MaxHp}  暖{inst.Def.Gen}";
        btn.TooltipText = string.IsNullOrEmpty(inst.Def.Text) ? inst.Def.Name : $"{inst.Def.Name}\n{inst.Def.Text}";
        if (icon != null)
        {
            icon.Texture = LoadCardIcon(inst.Def);
            icon.Visible = icon.Texture != null;
        }
        StyleCardButton(btn, SourceColor(inst.Def.Source), false);
        if (bar != null)
        {
            bar.Visible = true;
            bar.MaxValue = Math.Max(1, inst.MaxHp);
            bar.Value = Math.Clamp(inst.Hp, 0, inst.MaxHp);
            PaperUi.StyleHpBar(bar, threat: false);
        }
    }

    private void PaintLaneThreat(int lane)
    {
        if (phase != Phase.Deploy)
            return;
        var e = enemies[lane];
        if (e == null)
            return;
        if (e.Kind == "rusher")
        {
            backSlots[lane].Text += back[lane] == null ? "\n⚠ 催场会先打这里" : "\n⚠ 这一路先护后排";
            StyleCardButton(backSlots[lane], PaperUi.SlotThreat, false);
        }
        else if (e.Kind == "boss")
        {
            frontSlots[lane].Text += "\n⚠ 先守这一路气氛";
        }
        else if (e.Kind == "heavy" && front[lane] == null)
        {
            frontSlots[lane].Text = "前排 · 座位\n⚠ 厚血，最好有人挡";
            StyleCardButton(frontSlots[lane], PaperUi.SlotThreat, false);
        }
    }

    private static Color SourceColor(string source) => PaperUi.SourceFill(source);

    private static void StyleCardButton(Button btn, Color bg, bool selected)
        => PaperUi.StyleCardButton(btn, bg, selected);

    private void Log(string line)
    {
        logLines.Add(line);
        while (logLines.Count > 2)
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
        float left = Math.Max(0.01f, seconds / speedMul);
        // 收摊确认框打开时战斗停住，避免对话框底下还在挨打
        while (left > 0f)
        {
            if (!IsInsideTree())
                return;
            while (ConfirmHost.Instance?.IsActive == true)
            {
                if (!IsInsideTree())
                    return;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            float step = Math.Min(left, 0.05f);
            await ToSignal(GetTree().CreateTimer(step), SceneTreeTimer.SignalName.Timeout);
            left -= step;
        }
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
                    int refund = EffectiveCost(slots[lane].Def);
                    warmth += refund;
                    warmthSpent = Math.Max(0, warmthSpent - refund);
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
        cardsLost++;
        if (inst?.Def?.OnDeath == "giftOpen")
        {
            warmth += 2;
            DrawCards(1);
            Log($"「{inst.Def.Name}」拆开了：暖场 +2，又抽了一张牌。");
            Sfx(AudioManager.SfxItemPlace, -12f, 1.15f);
        }
    }

    /// <summary>布阵预告：桌上已有连携的一半时，旁白提示还差哪张。</summary>
    private void HintNearCombos()
    {
        if (cfg.Combos == null || cfg.Combos.Count == 0 || showcaseCue == null)
            return;
        var onBoard = new HashSet<string>();
        foreach (var inst in front)
            if (inst != null) onBoard.Add(inst.Def.Id);
        foreach (var inst in back)
            if (inst != null) onBoard.Add(inst.Def.Id);
        if (onBoard.Count == 0)
            return;

        foreach (var combo in cfg.Combos)
        {
            bool hasA = onBoard.Contains(combo.A);
            bool hasB = onBoard.Contains(combo.B);
            if (hasA && hasB)
            {
                SetShowcaseCue($"连携就绪 · {combo.Name}——开波即触发：{combo.Text}");
                return;
            }
            if (hasA ^ hasB)
            {
                string needId = hasA ? combo.B : combo.A;
                string needName = needId;
                foreach (var c in cfg.Cards)
                    if (c.Id == needId) { needName = c.Name; break; }
                SetShowcaseCue($"连携差一张 · {combo.Name}：再放下「{needName}」");
                return;
            }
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
            comboTriggered = true;
            watchers?.PulseCombo();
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
                    if (warmthLabel != null)
                    {
                        FloatText(warmthLabel, "暖场 +3", new Color(0.95f, 0.78f, 0.38f), 22);
                        Flash(warmthLabel, new Color(1.5f, 1.32f, 0.72f));
                        Punch(warmthLabel, 1.16f);
                    }
                    break;
                case "draw1":
                    DrawCards(1);
                    break;
            }
            Log($"连携「{combo.Name}」——{combo.Text}");
            SetShowcaseCue($"连携 · {combo.Name}——{combo.Text}");
            FloatText(warmthLabel, $"连携·{combo.Name}", new Color(1f, 0.85f, 0.45f), 30);
            if (titleLabel != null)
            {
                FloatText(titleLabel, combo.Name, new Color(0.85f, 0.55f, 0.18f), 26);
                Punch(titleLabel, 1.08f);
            }
            if (atmosphereLabel != null)
                Flash(atmosphereLabel, new Color(1.4f, 1.2f, 0.7f));
            if (GameSettings.Instance?.ShowcaseHints == true)
                DialogueManager.Instance?.ShowMetaToast("连携", $"{combo.Name}——{combo.Text}");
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

    /// <summary>难度切换（自由/每日/练习桌第一波布阵可点）：切完重摆本波预览</summary>
    private void ToggleDifficulty()
    {
        EasyMode = !EasyMode;
        SetShowcaseCue(EasyMode
            ? "难度 · 轻松：气氛更足，对面收着劲；最佳评级与标准分开记。"
            : "难度 · 标准：正式口径，评分与成长按主线规则走。");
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
        // 传入的 size 一律当设计字号；已 Scaled 的调用再缩一次也无妨（设置档位通常 ≤1.2）
        label.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static Label MakeCaption(string text)
    {
        var label = MakeLabel(text, 16, PaperUi.Muted);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return label;
    }
}

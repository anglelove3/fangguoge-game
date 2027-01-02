using Godot;
using System;
using System.Linq;
using System.Text.Json;

/// <summary>
/// 游戏全局管理器（自动加载单例）
/// 负责：场景切换、游戏状态、存档读档、章节进度
///
/// 【Day 2 知识点 - C# 单例模式】
/// 这个类在 project.godot 中注册为"自动加载"，
/// 意味着游戏一启动它就存在，而且全局只有一个实例。
/// 任何场景都可以通过 GameManager.Instance 访问它。
/// </summary>
public partial class GameManager : Node
{
    // ========== 单例访问 ==========
    // 静态变量 Instance 指向唯一实例，任何地方都能访问
    public static GameManager Instance { get; private set; }

    // ========== 游戏属性 ==========
    //
    // 【第十一轮：为什么起点从 0 改成 50】
    // 原来好感度/勇气值从 0 开始往上加，结果两个问题：
    //   1) 选"减勇气 -3"这种选项时，数值早就在 0 了，扣了等于没扣，玩家感觉不到代价；
    //   2) 三个选项里总有一个"哪头都不亏"的标准答案（试玩反馈 A4）。
    // 现在从 50（一个普通人的中点）出发，每个选择都有得有失，档位判定（50/70）也立刻有意义。
    public const int StatStart = 50;

    public int Affection { get; private set; } = StatStart;   // 好感度（0-100）
    public int Courage { get; private set; } = StatStart;     // 勇气值（0-100）

    /// <summary>成长值（数值策划线）：打完章节与冷场战斗累积，分阶段（口径在 data/numeric/numeric.json）。老存档没有这个字段 → 0，从当前进度开始积，不补发。</summary>
    public int Growth { get; private set; } = 0;

    // ---------- 一期养成（精力 / 现女阶段 / 前女两本账 / 社交薄好感）----------
    /// <summary>当日精力；-1 表示尚未按日初始化。</summary>
    public int Energy { get; private set; } = -1;
    public string CultivateEnergyDay { get; private set; } = "";
    public int JieCultivateStage { get; set; }
    public int ExShort { get; set; }
    public int ExLong { get; set; }
    public string DailyTaskDay { get; private set; } = "";
    public System.Collections.Generic.List<string> DailyTaskIds { get; private set; } = new();
    private readonly System.Collections.Generic.Dictionary<string, int> socialAff = new();
    private readonly System.Collections.Generic.HashSet<string> cultivateDone = new();
    private readonly System.Collections.Generic.Dictionary<string, int> cultivateSkills = new();

    /// <summary>当前成长阶段序号与称号</summary>
    public int GrowthStage => NumericData.StageIndex(Growth);
    public string GrowthStageTitle => NumericData.StageOf(Growth).Title;

    // 当前章节编号（0=序章，1-17=各章，18=插在十三和十四之间的约会）
    public int CurrentChapter { get; set; } = 0;

    /// <summary>
    /// 标记剧情进度：CurrentChapter 照常跟到当前章（手机内容按它防剧透），
    /// 但「玩到过最远哪一章」单独记 FurthestChapter，只进不退。
    /// 【实机复现过的软锁】以前继续面板直接拿 CurrentChapter 当解锁上限：
    /// 玩到后段的人重看一遍序章，进章时把 CurrentChapter 写成 0 并落盘，
    /// 回主菜单继续游戏就只剩序章能选，等于被锁在开头。
    /// 约会章 18 在故事顺序里位于 13 与 14 之间，不能按数字大小比，用 Rank 折算。
    /// </summary>
    public void MarkProgress(int chapter)
    {
        if (ChapterProgress != null && ChapterProgress.chapter != chapter)
        {
            ChapterProgress = null;
            ResumePending = false;
        }
        CurrentChapter = chapter;
        FurthestChapter = FurtherChapter(FurthestChapter, chapter);
    }

    public ChapterProgressSave CaptureChapterProgress()
    {
        if (!ChapterSceneReady
            && ChapterProgress != null
            && ChapterProgress.chapter == CurrentChapter)
            return ChapterProgress;

        var dm = DialogueManager.Instance;
        // 读档后续玩还没接到那一句时，进章自动存档不能把 sequence/line 抹成章首。
        if (dm?.ResumeArmed == true
            && ChapterProgress != null
            && ChapterProgress.chapter == CurrentChapter
            && (!string.IsNullOrEmpty(ChapterProgress.sequenceId)
                || !string.IsNullOrEmpty(ChapterProgress.choiceGroupId)))
            return ChapterProgress;

        var progress = new ChapterProgressSave
        {
            chapter = CurrentChapter,
            phase = ActiveChapter?.CapturePhase() ?? ChapterProgress?.phase ?? 0,
            sequenceId = dm?.CurrentSequenceId ?? "",
            lineIndex = dm?.CurrentLineIndex ?? 0,
            choiceGroupId = dm?.CurrentChoiceGroupId ?? "",
            flags = ActiveChapter?.CaptureFlags() ?? ChapterProgress?.flags,
        };
        ChapterProgress = progress.HasAny ? progress : null;
        return ChapterProgress;
    }

    public bool TryConsumeResume(int chapter, out ChapterProgressSave progress)
    {
        progress = null;
        if (!ResumePending || ChapterProgress == null || ChapterProgress.chapter != chapter)
            return false;
        progress = ChapterProgress;
        ResumePending = false;
        return progress.HasAny;
    }

    public void ClearChapterProgress()
    {
        ChapterProgress = null;
        ResumePending = false;
    }

    /// <summary>玩到过的最远章节（继续面板的解锁上限；只进不退，老存档按 currentChapter 补）</summary>
    public int FurthestChapter { get; private set; } = 0;

    /// <summary>按实际故事顺序取更远的一章；数字更大不一定更靠后（21 仍在 17 之前）。</summary>
    private static int FurtherChapter(int first, int second)
    {
        int firstRank = ChapterJump.StoryRank(first);
        int secondRank = ChapterJump.StoryRank(second);
        if (secondRank < 0)
            return first;
        return firstRank < 0 || secondRank > firstRank ? second : first;
    }

    /// <summary>
    /// 手机内容的解锁上限。它跟「走到过哪里」走，不跟当前重看的章节倒退；
    /// 旅行篇走完再到第十七章时，数字 17 也不会把 19~21 章的内容藏回去。
    /// 约会章仍停在第十三章的故事时间，避免提前露出第十四章之后的消息。
    /// </summary>
    public int StoryChapter
    {
        get
        {
            if (CurrentChapter == ChapterJump.DateChapter)
                return 13;
            if (FurthestChapter >= 99)
                return 21;
            if (FurthestChapter == 17 && HasAnyTravelProgress())
                return 21;
            if (FurthestChapter == ChapterJump.DateChapter)
                return 13;
            return FurthestChapter;
        }
    }

    /// <summary>
    /// 是否通关过（第三轮反馈 13）：二周目入口（跳过序章 / 章节选择）只对通关过的玩家开放。
    /// 老存档按"章节号 99"补齐；新周目一开始仍然是 false，所以新玩家看不到那两项。
    /// </summary>
    public bool Cleared { get; set; } = false;

    // 隐藏物品收集（清单在 data/hidden_items.json，总数由清单决定）
    public int HiddenItemsFound { get; private set; } = 0;

    /// <summary>本 DEMO 隐藏物品总数（读自 data/hidden_items.json）</summary>
    public static int TotalHiddenItems => DataStore.HiddenItemTotal;

    // 已经拿到手的隐藏物品 id（防止同一个东西被重复点数）
    private readonly System.Collections.Generic.HashSet<string> hiddenItemIds = new();

    // 玩家做过的选择记录（用于回看和结局判定）
    private System.Collections.Generic.Dictionary<string, int> choiceHistory = new();

    // 已经触发过的"手机活起来"动态事件 id（第十二轮；存档保留，重玩同一章不会重复收到）
    private readonly System.Collections.Generic.List<string> liveEvents = new();

    // 已经"进去看过"的系统页面（第十五轮：订阅号/微信运动这类写死角标，看过就消，存档保留）
    private readonly System.Collections.Generic.HashSet<string> seenPages = new();

    // 已经读过的对白行（已读跳过用；键 = 章节|说话人|正文。跨周目保留——读过就是读过）
    private readonly System.Collections.Generic.HashSet<string> seenLines = new();

    // 本轮游玩时长：playBase 是上次存档落盘的累计，playSession 是这次开机以来的增量
    private double playBase;
    private double playSession;
    public double TotalPlaySeconds => playBase + playSession;

    public override void _Process(double delta) => playSession += delta;

    /// <summary>时长展示：不到一分钟 / N 分钟 / N 小时 M 分</summary>
    public static string FormatPlayTime(double seconds)
    {
        long totalMin = (long)(seconds / 60);
        if (totalMin < 1)
            return "不到一分钟";
        long h = totalMin / 60, m = totalMin % 60;
        return h > 0 ? $"{h} 小时 {m} 分" : $"{m} 分钟";
    }

    // 已解锁的成就 id（跨周目保留：新开一局，成就墙不清空）
    private readonly System.Collections.Generic.HashSet<string> achievements = new();

    // 试过的选项（跨周目保留，键形如 "ch05_goodnight#2"）：「还没走过」角标的账本
    private readonly System.Collections.Generic.HashSet<string> triedChoices = new();

    /// <summary>这个选项在任何周目里点过没有</summary>
    public bool HasTriedChoice(string choiceId, int optionIndex) => triedChoices.Contains($"{choiceId}#{optionIndex}");

    /// <summary>这一题在任何周目里答过没有（答过、且某一项没点过，才挂「还没走过」）</summary>
    public bool HasAnsweredChoice(string choiceId)
    {
        string prefix = choiceId + "#";
        foreach (var key in triedChoices)
            if (key.StartsWith(prefix))
                return true;
        return false;
    }

    /// <summary>元系统提示（成就解锁 / 抉择重写）：GameManager 只发信号，DialogueManager 的浮层负责显示</summary>
    public static event System.Action<string, string> MetaToast;
    /// <summary>选择入账后广播（章目标 HUD 等订阅刷新）。</summary>
    public static event System.Action<string, int> ChoiceRecorded;

    /// <summary>发一条元系统提示（标题 + 一句正文）</summary>
    public static void RaiseMetaToast(string title, string body) => MetaToast?.Invoke(title, body);

    /// <summary>抉择重演目标（不进存档）：从结算回顾页点进来时设置，进对应章节后已读跳过自动打开</summary>
    public static string ReplayTargetChoice = "";
    /// <summary>重演目标所在的对白文件 id（如 ch14）</summary>
    public static string ReplayTargetChapterId = "";

    // 背包里的物品 id（第十五轮：手机 + 剧情物品 + 隐藏物品；存档保留）
    private readonly System.Collections.Generic.HashSet<string> inventory = new();

    // 背包里"已经看过"的物品 id（第十五轮：背包按钮上的小红点用；打开一次背包就全算看过）
    private readonly System.Collections.Generic.HashSet<string> bagSeen = new();

    // 人物关系账（第十七轮：谁加了好友、备注叫什么、关系到哪一步、关键节点发生在哪一章）。
    // 键 = data/characters.json 里的角色 id（jie / jiegen…），不是显示名——所以改名字不会弄丢进度。
    private readonly System.Collections.Generic.Dictionary<string, RelationshipState> relationships = new();

    // 微信里被置顶的联系人 id（第十八轮第十章：长按会话 → 置顶聊天；存档保留）
    private readonly System.Collections.Generic.HashSet<string> pinnedContacts = new();

    // 已经"用掉"的物品 id（第十八轮第十章：礼花筒拉响之后，背包里的描述要换成用过的说法）
    private readonly System.Collections.Generic.HashSet<string> usedItems = new();

    /// <summary>做过的选择条数（调试面板显示用）</summary>
    public int ChoiceCount => choiceHistory.Count;

    /// <summary>只读的选择记录（结束页"选择回顾"用）</summary>
    public System.Collections.Generic.IReadOnlyDictionary<string, int> ChoiceHistory => choiceHistory;

    // v6：旧章节顺序里停在第十七章、且尚未踏上旅行的存档，续接到旅行篇第十九章
    private const int SaveVersion = 6;

    /// <summary>章内进度（phase / 对白行）。老档没有 → 从章首重开，行为与从前一致。</summary>
    public ChapterProgressSave ChapterProgress { get; private set; }

    /// <summary>读档后这一章要按进度续上；章场景消费一次后清掉。</summary>
    public bool ResumePending { get; private set; }

    /// <summary>当前章场景是否已经跑完 _Ready。未就绪时存档不得用空 phase 覆盖读档进度。</summary>
    public bool ChapterSceneReady { get; set; }

    public ChapterBase ActiveChapter { get; set; }

    /// <summary>
    /// 第二十二轮：分手章插入（新 ch05《晚安》），全库编号 +1 的那一版。
    /// v3 及以前的存档：章节号与带章号前缀的记录 id 都要平移，判据绑在这个常量上。
    /// </summary>
    private const int ChapterShiftVersion = 4;

    // 数值口径迁移只发生在"从 v1（0 起点）升到 v2（50 起点）"这一步。
    // 单独留一个常量，是因为升到 v3 时如果还写 version < SaveVersion，
    // 老玩家的好感/勇气会被再加一次 50 —— 这个坑必须跟版本升级解绑。
    private const int StatShiftVersion = 2;

    // 存档文件路径
    private const string SavePath = "user://savegame.json";

    // 开始新游戏前，旧存档会被备份到这里（试玩反馈 A1：不能一键抹掉进度）
    private const string PrevSavePath = "user://savegame_prev.json";

    // ========== Godot 生命周期 ==========

    /// <summary>
    /// _Ready() 相当于"构造函数"——节点第一次进入场景树时调用一次
    /// 【Day 2 知识点 - Godot 生命周期】
    /// _Ready → _Process(每帧) → _ExitTree(离开时)
    /// </summary>
    public override void _Ready()
    {
        // 设置单例引用
        Instance = this;

        GD.Print("===== 放过哥游戏启动 =====");
        GD.Print("GameManager 已就绪");
    }

    // ========== 场景切换 ==========

    /// <summary>
    /// 切换到指定场景，同时更新章节编号（直接切换，无过渡）
    /// </summary>
    public void ChangeScene(string scenePath, int chapterIndex = -1)
    {
        if (chapterIndex >= 0)
        {
            MarkProgress(chapterIndex);
        }

        GD.Print($"[场景切换] 章节 {CurrentChapter} → {scenePath}");
        DialogueManager.Instance?.Stop();
        GetTree().ChangeSceneToFile(scenePath);
    }

    /// <summary>
    /// 带淡入淡出过渡效果的场景切换
    /// </summary>
    public void ChangeSceneWithTransition(string scenePath, int chapterIndex = -1)
    {
        if (chapterIndex >= 0)
        {
            MarkProgress(chapterIndex);
        }

        GD.Print($"[场景切换(带过渡)] 章节 {CurrentChapter} → {scenePath}");
        DialogueManager.Instance?.Stop();
        TransitionManager.FadeToScene(scenePath);
    }

    /// <summary>
    /// 返回主菜单（重置章节编号）
    ///
    /// 2026-10-19：原来是直接 ChangeSceneToFile——硬切，画面"啪"一下跳走。
    /// 现在跟切章走同一套过渡，顺便吃上预载（主菜单已在缓存里就是瞬间）。
    /// </summary>
    public void ReturnToMainMenu()
    {
        GD.Print("[场景切换] → 主菜单");
        CurrentChapter = 0;
        TransitionManager.FadeToScene("res://scenes/main_menu/main_menu.tscn");
    }

    // ========== 属性修改 ==========

    /// <summary>
    /// 增加好感度（传负数则减少），自动限制在 0-100 范围
    /// </summary>
    public void AddAffection(int value)
    {
        Affection = Mathf.Clamp(Affection + value, 0, 100);
        GD.Print($"[好感度] {Affection} ({(value >= 0 ? "+" : "")}{value})");
    }

    /// <summary>
    /// 增加勇气值（传负数则减少），自动限制在 0-100 范围
    /// </summary>
    public void AddCourage(int value)
    {
        Courage = Mathf.Clamp(Courage + value, 0, 100);
        GD.Print($"[勇气值] {Courage} ({(value >= 0 ? "+" : "")}{value})");
    }

    public void SetEnergy(int value, string day)
    {
        Energy = Mathf.Clamp(value, 0, 99);
        CultivateEnergyDay = day ?? "";
    }

    public void SetDailyTasks(string day, System.Collections.Generic.List<string> ids)
    {
        DailyTaskDay = day ?? "";
        DailyTaskIds = ids != null
            ? new System.Collections.Generic.List<string>(ids)
            : new System.Collections.Generic.List<string>();
    }

    public int GetSocialAff(string id) =>
        string.IsNullOrEmpty(id) ? 0 : (socialAff.TryGetValue(id, out int v) ? v : 0);

    public void SetSocialAff(string id, int value)
    {
        if (string.IsNullOrEmpty(id))
            return;
        socialAff[id] = Mathf.Clamp(value, 0, 100);
    }

    public System.Collections.Generic.IReadOnlyDictionary<string, int> SocialAffMap => socialAff;

    public bool HasCultivateDone(string id) =>
        !string.IsNullOrEmpty(id) && cultivateDone.Contains(id);

    public void MarkCultivateDone(string id)
    {
        if (!string.IsNullOrEmpty(id))
            cultivateDone.Add(id);
    }

    public int GetCultivateSkill(string id) =>
        string.IsNullOrEmpty(id) ? 0 : (cultivateSkills.TryGetValue(id, out int v) ? v : 0);

    public void SetCultivateSkill(string id, int value)
    {
        if (string.IsNullOrEmpty(id))
            return;
        cultivateSkills[id] = Mathf.Clamp(value, 0, 9);
    }

    /// <summary>增加成长值（只涨不跌；调用方自己落档或随后 RecordChoice 带走）</summary>
    public void AddGrowth(int value)
    {
        if (value <= 0)
            return;
        int before = NumericData.StageIndex(Growth);
        Growth += value;
        int after = NumericData.StageIndex(Growth);
        GD.Print($"[成长值] {Growth} (+{value}) · 阶段《{NumericData.StageOf(Growth).Title}》");
        if (after > before)
        {
            var stage = NumericData.StageOf(Growth);
            GD.Print($"[成长值] 阶段提升：《{stage.Title}》");
            // 晋级纸卡：当场看见抬头 + perk，不只写后台账
            RaiseMetaToast($"成长 · 《{stage.Title}》", stage.Perk);
        }
        Achievements.Check(this);
    }

    /// <summary>
    /// 找到一个隐藏物品（按 id 记账：同一个东西重复点不会重复计数）
    /// </summary>
    /// <param name="itemId">物品 id，对应 data/hidden_items.json 里的 items[].id</param>
    public void FoundHiddenItem(string itemId = "")
    {
        if (!string.IsNullOrEmpty(itemId) && !hiddenItemIds.Add(itemId))
        {
            GD.Print($"[隐藏物品] {itemId} 已经拿过了，不重复计数");
            return;
        }

        HiddenItemsFound = Mathf.Min(HiddenItemsFound + 1, TotalHiddenItems);
        // 第十五轮：隐藏物品同时进背包展示（拾取弹窗、物品详情都在背包里看）
        if (!string.IsNullOrEmpty(itemId))
            AddItem(itemId);
        Achievements.Check(this);
        GD.Print($"[隐藏物品] {HiddenItemsFound}/{TotalHiddenItems}：{DataStore.HiddenItemName(itemId)}");
    }

    /// <summary>
    /// 这件隐藏物品已经被拿走了吗？（第二十轮 F1：拿走之后，场景里的贴片要跟着消失）
    /// </summary>
    public bool HasHiddenItem(string itemId) =>
        !string.IsNullOrEmpty(itemId) && hiddenItemIds.Contains(itemId);

    /// <summary>只改内存里的选择账，不立刻落档。自由活动日同步数值时用，避免连写八次存档。</summary>
    public void RememberChoice(string choiceId, int optionIndex)
    {
        if (string.IsNullOrEmpty(choiceId))
            return;
        choiceHistory[choiceId] = optionIndex;
    }

    /// <summary>
    /// 记录玩家的选择（用于结局判定和回看）
    /// </summary>
    /// <param name="choiceId">选择的唯一标识，如 "ch01_order_food"</param>
    /// <param name="optionIndex">选择了第几个选项（0, 1, 2...）</param>
    public void RecordChoice(string choiceId, int optionIndex)
    {
        int remembersBefore = DemoAppPage.CountUnlockedRemembers();
        choiceHistory[choiceId] = optionIndex;
        triedChoices.Add($"{choiceId}#{optionIndex}"); // 跨周目的"试过"账（不清）
        // 一按就落档：第九章有六幕，玩家在第二幕选完就强退的话，
        // 结束页的「选择回顾」不该把这一步当成没发生过。
        // （顺手把同一刻的数值/关系一起带走了——存档是整份写的。）
        SaveGame();
        Achievements.Check(this);
        MaybeToastNewRemember(remembersBefore);
        ChoiceRecorded?.Invoke(choiceId, optionIndex);
        GD.Print($"[选择记录] {choiceId} = 选项{optionIndex}");
    }

    /// <summary>「她记得」新解锁当场纸卡（与成就同渠），避免只靠桌面红点被错过。</summary>
    private void MaybeToastNewRemember(int before)
    {
        int after = DemoAppPage.CountUnlockedRemembers();
        if (after <= before)
            return;
        var file = DataStore.LoadJson<RemembersToastFile>("res://data/text/she_remembers.json");
        if (file?.Entries == null)
            return;
        string title = null;
        string body = null;
        int unlocked = 0;
        foreach (var e in file.Entries)
        {
            int picked = string.IsNullOrEmpty(e.Choice) ? -1 : GetChoice(e.Choice);
            bool open = picked >= 0 && (e.Value == -1 || (e.Value == -2 && picked != 99) || picked == e.Value);
            if (!open)
                continue;
            unlocked++;
            if (unlocked > before)
            {
                title = e.Title;
                body = e.Text;
            }
        }
        if (!string.IsNullOrEmpty(title))
            RaiseMetaToast($"她记得 · {title}", string.IsNullOrEmpty(body) ? "她把这件事收下了。" : body);
    }

    private class RemembersToastFile
    {
        public System.Collections.Generic.List<RemembersToastEntry> Entries { get; set; } = new();
    }

    private class RemembersToastEntry
    {
        public string Title { get; set; } = "";
        public string Text { get; set; } = "";
        public string Choice { get; set; } = "";
        public int Value { get; set; } = -1;
    }

    // ========== 已读对白（已读跳过） ==========

    /// <summary>这句对白以前读过吗</summary>
    public bool IsLineSeen(string lineKey) => !string.IsNullOrEmpty(lineKey) && seenLines.Contains(lineKey);

    /// <summary>记下"这句读过了"（不单独落盘，跟着下一次 SaveGame 一起走）</summary>
    public void MarkLineSeen(string lineKey)
    {
        if (!string.IsNullOrEmpty(lineKey))
            seenLines.Add(lineKey);
    }

    // ========== 成就 ==========

    /// <summary>这个成就解锁了吗</summary>
    public bool HasAchievement(string id) => !string.IsNullOrEmpty(id) && achievements.Contains(id);

    /// <summary>已解锁成就数</summary>
    public int AchievementCount => achievements.Count;

    /// <summary>解锁成就：第一次解锁才落盘 + 弹提示；重复调用安静跳过</summary>
    public void UnlockAchievement(string id, string name, string desc)
    {
        if (string.IsNullOrEmpty(id) || !achievements.Add(id))
            return;
        SaveGame();
        RaiseMetaToast($"成就 · {name}", desc);
        GD.Print($"[成就] 解锁：{name}");
    }

    /// <summary>静默补记成就（读档时按现有进度补齐，不弹提示）</summary>
    public void GrantAchievementSilent(string id)
    {
        if (!string.IsNullOrEmpty(id))
            achievements.Add(id);
    }

    /// <summary>这个选择（或门控钥匙）记录过吗？聊天消息的 gateChoice 渲染过滤用它。</summary>
    public bool HasChoice(string choiceId) =>
        !string.IsNullOrEmpty(choiceId) && choiceHistory.ContainsKey(choiceId);

    /// <summary>取某个选择记录的选项序号；没选过返回 -1（备忘录三态、结局判定要读它）</summary>
    public int GetChoice(string choiceId) =>
        !string.IsNullOrEmpty(choiceId) && choiceHistory.TryGetValue(choiceId, out int idx) ? idx : -1;

    /// <summary>
    /// 是否已经留下任何旅行篇进度。既用于旧档续接，也用于第十七章后的手机内容门控。
    /// </summary>
    public bool HasAnyTravelProgress()
    {
        foreach (var key in choiceHistory.Keys)
        {
            if (key.StartsWith("travel_gesture_")
                || key.StartsWith("travel_pace_")
                || key.StartsWith("travel_journal_")
                || key.StartsWith("shared_pause_")
                || key.StartsWith("travel_scrapbook_")
                || key.StartsWith("he_note_")
                || key.StartsWith("ch19_seat")
                || key.StartsWith("ch21_shell"))
                return true;
        }
        return HasChoice("ch20_photo")
            || inventory.Contains("train_tickets")
            || inventory.Contains("shell_pair");
    }

    /// <summary>
    /// 章节号平移（第二十二轮编号手术的存档迁移用）：
    /// "ch05_xxx" 及以后的章前缀 +1，"ch03" 及以前不动，无前缀的原样返回。
    /// </summary>
    private static string ShiftChapterId(string id)
    {
        if (string.IsNullOrEmpty(id))
            return id;
        var m = System.Text.RegularExpressions.Regex.Match(id, @"^ch(\d{2})(_.*)?$");
        if (!m.Success || int.Parse(m.Groups[1].Value) < 4)
            return id;
        return $"ch{int.Parse(m.Groups[1].Value) + 1:00}{m.Groups[2].Value}";
    }

    // ========== 手机动态事件（第十二轮） ==========

    /// <summary>这个动态事件是不是已经触发过？（重玩章节不重复收到）</summary>
    public bool HasLiveEvent(string eventId) => !string.IsNullOrEmpty(eventId) && liveEvents.Contains(eventId);

    /// <summary>已触发过的动态事件 id 清单（只读；手机打开时用来"补投递"）</summary>
    public System.Collections.Generic.IReadOnlyList<string> TriggeredLiveEvents => liveEvents;

    /// <summary>记下一条已经送达的动态事件（会进存档）</summary>
    public void RecordLiveEvent(string eventId)
    {
        if (!string.IsNullOrEmpty(eventId) && !liveEvents.Contains(eventId))
        {
            liveEvents.Add(eventId);
            SaveGame(); // 送达就落档，强退也不丢红点状态
            GD.Print($"[动态事件] 已记录：{eventId}");
        }
    }

    // ========== 微信置顶（第十八轮第十章） ==========

    /// <summary>这个联系人被置顶了吗？（会话列表排序用）</summary>
    public bool IsPinned(string contactId) =>
        !string.IsNullOrEmpty(contactId) && pinnedContacts.Contains(contactId);

    // ========== 手机电量（第二十轮 F4） ==========
    //
    // 电量是"故事时间的影子"：每进一章，按剧情走过的时间掉一档；
    // 剧情里有明确充电机会的章（第六章清早宿舍、第十章开学季、第十一章骑行前
    // 江洁那句"充电别糊弄"）直接回满。
    // 第九章定 20% —— 分手当夜反复手滑看手机，低电量红色+提示一起上，
    // 焦虑感是设计好的。

    /// <summary>手机当前电量（0-100；状态栏/锁屏都读它）</summary>
    public int PhoneBattery { get; private set; } = 100;

    /// <summary>红色低电量阈值（状态栏图标变红）</summary>
    public const int BatteryLowThreshold = 25;

    /// <summary>每章开始的目标电量；100 = 剧情充电点（第二十二轮编号 +1 后的键位）</summary>
    private static readonly System.Collections.Generic.Dictionary<int, int> ChapterBattery = new()
    {
        { 0, 100 }, { 1, 100 }, { 2, 88 }, { 3, 74 }, { 4, 60 },
        { 5, 64 }, { 6, 58 }, { 7, 100 }, { 8, 82 }, { 9, 64 },
        { 10, 20 }, { 11, 100 }, { 12, 100 }, { 13, 82 },
        { 14, 100 }, { 15, 60 }, { 16, 100 }, { 18, 76 },
    };

    /// <summary>
    /// 章节推进/载入后同步电量（ChapterBase._Ready 统一调用）。
    /// 目标值和当前一样就不动、不写盘；老存档没有电量字段 → 满电起步，第一次同步后落盘。
    /// </summary>
    public void SyncChapterBattery(int chapter)
    {
        if (!ChapterBattery.TryGetValue(chapter, out int target))
            target = 60; // 未来新章忘配表时的保底：别满电也别没电
        if (PhoneBattery == target)
            return;
        PhoneBattery = Mathf.Clamp(target, 0, 100);
        SaveGame();
        GD.Print($"[电量] 第 {chapter} 章 → {PhoneBattery}%");
    }

    /// <summary>低于红色阈值了吗（状态栏电池变红用）</summary>
    public bool IsBatteryLow => PhoneBattery <= BatteryLowThreshold;

    /// <summary>置顶 / 取消置顶一个联系人（长按菜单用；一动就落档）</summary>
    public void SetPinned(string contactId, bool pinned)
    {
        if (string.IsNullOrEmpty(contactId))
            return;
        bool changed = pinned ? pinnedContacts.Add(contactId) : pinnedContacts.Remove(contactId);
        if (changed)
        {
            SaveGame();
            GD.Print($"[微信] {(pinned ? "置顶" : "取消置顶")}：{contactId}");
        }
    }

    // ========== 物品"已用"标记（第十八轮第十章） ==========

    /// <summary>这件物品用掉了吗？（礼花筒拉响之后，背包描述要换说法）</summary>
    public bool IsUsedItem(string itemId) =>
        !string.IsNullOrEmpty(itemId) && usedItems.Contains(itemId);

    /// <summary>记下一件用掉的物品（礼花筒拉响时调用；一动就落档）</summary>
    public void MarkItemUsed(string itemId)
    {
        if (!string.IsNullOrEmpty(itemId) && usedItems.Add(itemId))
        {
            SaveGame();
            GD.Print($"[背包] 物品已用：{itemId}");
        }
    }

    // ========== 系统页面"看过"标记（第十五轮） ==========
    /// <summary>这个系统页面（订阅号/微信运动…）是不是已经进去看过？（写死角标消掉用）</summary>
    public bool HasSeenPage(string pageId) => !string.IsNullOrEmpty(pageId) && seenPages.Contains(pageId);

    /// <summary>记下"这个系统页面看过了"（会进存档）</summary>
    public void MarkPageSeen(string pageId)
    {
        if (!string.IsNullOrEmpty(pageId) && seenPages.Add(pageId))
        {
            SaveGame(); // 看过就落档，写死角标不会因强退复活
            GD.Print($"[系统页面] 已看过：{pageId}");
        }
    }

    // ========== 背包（第十五轮） ==========

    /// <summary>背包里有没有这件物品</summary>
    public bool HasItem(string itemId) => !string.IsNullOrEmpty(itemId) && inventory.Contains(itemId);

    /// <summary>往背包里放一件物品（重复放无效；会进存档）</summary>
    public void AddItem(string itemId)
    {
        if (!string.IsNullOrEmpty(itemId) && inventory.Add(itemId))
        {
            SaveGame(); // 拿到东西就落档，别等切场景
            Achievements.Check(this);
            if (itemId != "phone")
                AudioManager.Instance?.PlayKeepsakeChime(-15f);
            GD.Print($"[背包] 获得物品：{itemId}");
        }
    }

    /// <summary>背包里的全部物品 id（只读）</summary>
    public System.Collections.Generic.IReadOnlyCollection<string> InventoryItems => inventory;

    /// <summary>背包里有没有"还没看过"的新东西（背包按钮上的小红点用）</summary>
    public bool HasNewBagItems
    {
        get
        {
            foreach (var id in inventory)
                if (!bagSeen.Contains(id))
                    return true;
            return false;
        }
    }

    /// <summary>这件东西在背包里被看过没有（背包格子上的"新"标记用）</summary>
    public bool HasBagSeen(string itemId) => bagSeen.Contains(itemId);

    /// <summary>
    /// 玩家点开过这件东西 → 它的红点消掉（会进存档）。
    /// 第二十四轮 F24：从「打开背包全消」改成逐物品——红点要陪玩家到他真的点开为止。
    /// </summary>
    public void MarkBagSeen(string itemId)
    {
        if (string.IsNullOrEmpty(itemId) || !inventory.Contains(itemId))
            return;
        if (bagSeen.Add(itemId))
            SaveGame();
    }

    // ========== 人物关系（第十七轮） ==========
    //
    // 角色卡（data/characters.json）管"这个人出厂时是谁"，
    // 这里管"玩家和他走到了哪一步"：加没加好友、备注叫什么、关系到哪一档、
    // 身上发生过哪些关键节点。四样都进存档，重开游戏不会忘记。
    //
    // 【为什么用角色 id 而不是名字当键】
    // 名字是给人看的，随时能改（江洁换姓只改文本）；id 是程序内的代号。
    // 拿 id 当键，改名字就不会把玩家的进度弄丢。

    /// <summary>全部人物关系账（只读；调试面板和未来章节用）</summary>
    public System.Collections.Generic.IReadOnlyDictionary<string, RelationshipState> Relationships => relationships;

    /// <summary>
    /// 取一个人的关系账。没有记录时当场建一条空的，关系阶段先用角色卡里的出厂值（stage 字段）。
    /// 注意这里不写存档——只有玩家真的改变了什么才落盘。
    /// </summary>
    public RelationshipState Relationship(string characterId)
    {
        if (string.IsNullOrEmpty(characterId))
            return new RelationshipState();

        if (!relationships.TryGetValue(characterId, out var state))
        {
            state = new RelationshipState
            {
                stage = DataStore.Character(characterId)?.Stage ?? "",
            };
            relationships[characterId] = state;
        }
        return state;
    }

    /// <summary>加过好友没有（没有记录就是没加）</summary>
    public bool IsFriended(string characterId)
    {
        return !string.IsNullOrEmpty(characterId)
            && relationships.TryGetValue(characterId, out var state)
            && state.friended;
    }

    /// <summary>
    /// 加好友。返回 true 表示"这一次是新加的"——重复加不会重复落档，
    /// 但带进来的关键节点照样记账（剧情里"她推了名片"这类事只演一次）。
    /// </summary>
    public bool AddFriend(string characterId, string eventId = "")
    {
        var state = Relationship(characterId);
        bool isNew = !state.friended;
        state.friended = true;
        AddEvent(state, eventId);
        if (isNew)
        {
            SaveGame();
            GD.Print($"[关系] 加好友：{characterId}");
        }
        return isNew;
    }

    /// <summary>玩家给这个人改的备注名；没改过返回空串（调用方自己回落到联系人本名）</summary>
    public string RemarkOf(string characterId)
    {
        return !string.IsNullOrEmpty(characterId) && relationships.TryGetValue(characterId, out var state)
            ? state.remark
            : "";
    }

    /// <summary>改备注：当场落盘，微信的会话列表 / 通讯录 / 聊天页顶栏立刻跟着变</summary>
    public void SetRemark(string characterId, string remark, string eventId = "")
    {
        if (string.IsNullOrEmpty(characterId) || string.IsNullOrEmpty(remark))
            return;

        var state = Relationship(characterId);
        bool remarkChanged = state.remark != remark;
        bool eventNew = AddEvent(state, eventId);
        if (!remarkChanged && !eventNew)
            return; // 备注没变、节点也记过了 → 不重复写盘

        state.remark = remark;
        SaveGame();
        GD.Print($"[关系] 备注：{characterId} → {remark}");
    }

    /// <summary>关系阶段（just_met / friend / dating…）；玩家没推进过时读角色卡的出厂值</summary>
    public string StageOf(string characterId) => Relationship(characterId).stage;

    /// <summary>
    /// 删除联系人（第十九轮第七章《放过自己》的 主线演出 + 玩家长按菜单 共用这一把刀）。
    /// 删了就是删了：会话列表 / 通讯录 / 朋友圈都不再有 ta（微信原话：将同时删除与该联系人的聊天记录）。
    /// 返回 true 表示"这一刀是新捅的"——已经删过再删不会重复落档。
    /// </summary>
    public bool DeleteFriend(string characterId, string eventId = "")
    {
        if (string.IsNullOrEmpty(characterId))
            return false;

        var state = Relationship(characterId);
        bool changed = !state.deleted;
        state.deleted = true;
        state.friended = false; // 删好友顺带把好友关系摘掉（万一以后有"重新加回来"的剧情，账也是对的）
        AddEvent(state, eventId);
        if (changed)
        {
            SaveGame();
            GD.Print($"[关系] 删除联系人：{characterId}");
        }
        return changed;
    }

    /// <summary>这位联系人被删掉了吗？（列表过滤 / 朋友圈过滤 / 剧情判定都用它）</summary>
    public bool IsDeleted(string characterId) =>
        !string.IsNullOrEmpty(characterId)
        && relationships.TryGetValue(characterId, out var state)
        && state.deleted;

    /// <summary>推进关系阶段（结局判定、后续章节的"我们算什么"会用到）</summary>
    public void SetStage(string characterId, string stage)
    {
        if (string.IsNullOrEmpty(characterId) || string.IsNullOrEmpty(stage))
            return;

        var state = Relationship(characterId);
        if (state.stage == stage)
            return;

        state.stage = stage;
        SaveGame();
        GD.Print($"[关系] 阶段：{characterId} → {stage}");
    }

    /// <summary>这个人身上是不是已经记过某个关键节点（第九章之后所有章节都靠它去重）</summary>
    public bool HasRelationshipEvent(string characterId, string eventId)
    {
        return !string.IsNullOrEmpty(characterId) && !string.IsNullOrEmpty(eventId)
            && relationships.TryGetValue(characterId, out var state)
            && state.keyEvents.Contains(eventId);
    }

    /// <summary>记一个关键节点（会落盘）</summary>
    public void RecordRelationshipEvent(string characterId, string eventId)
    {
        if (string.IsNullOrEmpty(characterId) || string.IsNullOrEmpty(eventId))
            return;
        var state = Relationship(characterId);
        if (AddEvent(state, eventId))
            SaveGame();
    }

    /// <summary>只在内存里加节点，返回"是不是新加的"（上面的公开方法各自决定什么时候写盘）</summary>
    private static bool AddEvent(RelationshipState state, string eventId)
    {
        if (string.IsNullOrEmpty(eventId))
            return false;
        return state.keyEvents.Add(eventId);
    }

    /// <summary>
    /// 给自动化测试用的一行快照（GDScript 里 `gm.call("DebugSnapshot")` 就能拿到）。
    /// 【为什么要这个方法】GDScript 直接读 C# 属性时名号不一定对得上，
    /// 回归脚本每次都得猜；猜错就是"断言恒为 false 的假绿"。
    /// 一个方法把所有要检查的状态打包成 JSON，测试只解析字符串，不再猜属性名。
    /// </summary>
    public string DebugSnapshot()
    {
        int friended = 0, remarked = 0;
        foreach (var state in relationships.Values)
        {
            if (state.friended) friended++;
            if (!string.IsNullOrEmpty(state.remark)) remarked++;
        }

        var payload = new
        {
            affection = Affection,
            courage = Courage,
            chapter = CurrentChapter,
            choices = ChoiceCount,
            hiddenItems = HiddenItemsFound,
            friended,
            remarked,
            remarks = relationships
                .Where(pair => !string.IsNullOrEmpty(pair.Value.remark))
                .ToDictionary(pair => pair.Key, pair => pair.Value.remark),
            stages = relationships
                .Where(pair => !string.IsNullOrEmpty(pair.Value.stage))
                .ToDictionary(pair => pair.Key, pair => pair.Value.stage),
        };
        return JsonSerializer.Serialize(payload);
    }

    /// <summary>
    /// 把"早就认识的人"补进关系账（第十七轮）。
    /// 微信列表里本来就在的联系人，本来就是好友——只是以前没有这本账，没记下来。
    /// 补齐之后 IsFriended 对每个人都是诚实的答案，后面的章节可以直接问"他们加过好友了吗"，
    /// 不用在代码里记住"除了江洁之外都算认识"这种话。
    /// 群聊（kind=group）和系统账号（有 icon）不算好友；标了 requiresFriend 的也不补——那是等玩家自己加的。
    /// </summary>
    private void SeedRelationships()
    {
        foreach (var c in WeChatData.RawContacts.Contacts)
        {
            if (string.IsNullOrEmpty(c.Id) || c.RequiresFriend)
                continue;
            if (!string.IsNullOrEmpty(c.Kind) || !string.IsNullOrEmpty(c.Icon))
                continue;
            if (IsDeleted(c.Id))
                continue; // 已经被玩家删掉的人，补账的时候别把好友关系又给补回来（第十九轮）
            Relationship(c.Id).friended = true;
        }
    }

    // ========== 存档系统 ==========

    /// <summary>
    /// 保存游戏进度到文件
    /// 【Day 2 知识点 - C# JSON 序列化】
    /// 把游戏状态转成 JSON 文本，写到文件中
    /// </summary>
    public void SaveGame()
    {
        // 【第三轮反馈 13】章节号 99 = 已经走到结束页，从此算通关过
        if (CurrentChapter >= 99)
            Cleared = true;

        // 创建一个存档数据对象
        var saveData = new SaveData
        {
            version = SaveVersion,
            affection = Affection,
            courage = Courage,
            growth = Growth,
            energy = Energy,
            energyDay = CultivateEnergyDay ?? "",
            jieCultivateStage = JieCultivateStage,
            exShort = ExShort,
            exLong = ExLong,
            dailyTaskDay = DailyTaskDay ?? "",
            dailyTaskIds = new System.Collections.Generic.List<string>(DailyTaskIds),
            socialAff = new System.Collections.Generic.Dictionary<string, int>(socialAff),
            cultivateDone = new System.Collections.Generic.List<string>(cultivateDone),
            cultivateSkills = new System.Collections.Generic.Dictionary<string, int>(cultivateSkills),
            currentChapter = CurrentChapter,
            furthestChapter = FurthestChapter,
            cleared = Cleared,
            hiddenItemsFound = HiddenItemsFound,
            hiddenItemIds = new System.Collections.Generic.List<string>(hiddenItemIds),
            choiceHistory = choiceHistory,
            liveEvents = new System.Collections.Generic.List<string>(liveEvents),
            seenPages = new System.Collections.Generic.List<string>(seenPages),
            inventory = new System.Collections.Generic.List<string>(inventory),
            bagSeen = new System.Collections.Generic.List<string>(bagSeen),
            // 直接把这个字典写出去：RelationshipState 里的字段都是可序列化的简单类型
            relationships = relationships,
            pinnedContacts = new System.Collections.Generic.List<string>(pinnedContacts),
            usedItems = new System.Collections.Generic.List<string>(usedItems),
            phoneBattery = PhoneBattery,
            seenLines = new System.Collections.Generic.List<string>(seenLines),
            achievements = new System.Collections.Generic.List<string>(achievements),
            triedChoices = new System.Collections.Generic.List<string>(triedChoices),
            playSeconds = TotalPlaySeconds,
            momentPublished = new System.Collections.Generic.List<string>(MomentsPage.PublishedGroupIds()),
            momentPosts = MomentsPage.ExportUserPosts(),
            economy = Economy.Export(),
            minigames = SidePlay.Export(),
            takeout = TakeoutLedger.Export(),
            albumUnlocked = MemoryAlbum.Export(),
            narrative = NarrativeLedger.Export(),
            scrapbook = ScrapbookState.Export(),
            musicExtras = MusicExtras.Export(),
            lifeLedger = LifeLedgerData.Export(),
            voiceMemories = VoiceRecorderData.Export(),
            midnightMemos = MidnightMemoData.Export(),
            seasonalWeather = SeasonalWeatherData.Export(),
            cityFreeDay = CityFreeDayState.Export(),
            emotionalEchoes = DelayedEchoes.Export(),
            chapterProgress = CaptureChapterProgress(),
        };

        // 设置 JSON 格式化为可读格式（方便调试）
        var options = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        // 把对象转成 JSON 字符串
        string json = JsonSerializer.Serialize(saveData, options);

        // 原子写入：先写临时文件，写完再换名顶上。
        // 直接写主存档时若断电/强杀在半路，文件就是半截 JSON——下次启动直接判无存档。
        string tmpPath = SavePath + ".tmp";
        using (var file = FileAccess.Open(tmpPath, FileAccess.ModeFlags.Write))
        {
            if (file == null)
            {
                GD.PrintErr("[存档] 保存失败！无法打开临时文件");
                return;
            }
            file.StoreString(json);
        }

        var dir = DirAccess.Open("user://");
        string tmpName = tmpPath.GetFile();
        string mainName = SavePath.GetFile();
        string bakName = mainName + ".bak";
        if (FileAccess.FileExists(SavePath))
            dir?.Rename(mainName, bakName);           // 主档先让位到 .bak
        var err = dir?.Rename(tmpName, mainName);     // 临时文件顶上
        if (err == Error.Ok)
        {
            if (FileAccess.FileExists("user://" + bakName))
                dir?.Remove(bakName);
            GD.Print($"[存档] 游戏已保存到 {SavePath}");
        }
        else
        {
            // 换名失败：把 .bak 挪回来，别把好档弄丢了
            if (FileAccess.FileExists("user://" + bakName))
                dir?.Rename(bakName, mainName);
            GD.PrintErr($"[存档] 保存失败：换名出错 {err}");
        }
    }

    // ==================== 手动存档槽（3 个） ====================
    // 实现走"文件副本"：主存档先落盘，再整份复制进槽里；读槽 = 复制回来再走正常读档。
    // 这样槽位和主线共用同一套序列化/迁移逻辑，永远不会出现两套格式。

    private static string SlotPath(int slot) => $"user://savegame_slot{slot}.json";

    public bool HasSlot(int slot) => FileAccess.FileExists(SlotPath(slot));

    /// <summary>槽里存的是哪一章、什么时候存的（空槽返回 chapter = -1）</summary>
    public (int Chapter, string When) SlotInfo(int slot)
    {
        if (!HasSlot(slot))
            return (-1, "");
        try
        {
            using var file = FileAccess.Open(SlotPath(slot), FileAccess.ModeFlags.Read);
            var data = System.Text.Json.JsonSerializer.Deserialize<SaveData>(file.GetAsText());
            string when = Time.GetDatetimeStringFromUnixTime((long)FileAccess.GetModifiedTime(SlotPath(slot)));
            return (data?.currentChapter ?? -1, when.Replace("T", " ")[..Math.Min(16, when.Length)]);
        }
        catch (Exception)
        {
            return (-1, "");
        }
    }

    /// <summary>把当前进度存进槽（先把内存状态落到主存档，再整份复制）</summary>
    public void SaveToSlot(int slot)
    {
        SaveGame();
        CopySaveFile(SavePath, SlotPath(slot));
        GD.Print($"[存档槽] 已存入槽 {slot}");
    }

    /// <summary>读槽：槽文件复制回主存档，再走正常读档</summary>
    public bool LoadSlot(int slot)
    {
        if (!HasSlot(slot))
            return false;
        CopySaveFile(SlotPath(slot), SavePath);
        return LoadGame();
    }

    private static void CopySaveFile(string from, string to)
    {
        using var src = FileAccess.Open(from, FileAccess.ModeFlags.Read);
        if (src == null)
            return;
        using var dst = FileAccess.Open(to, FileAccess.ModeFlags.Write);
        dst?.StoreString(src.GetAsText());
    }

    /// <summary>
    /// 从文件读取游戏进度
    /// </summary>
    /// <returns>是否成功读取</returns>
    public bool LoadGame()
    {
        // 原子写入的兜底：主档不在但 .bak 在（多半是上次存档换名时进程没了），先把备份挪回来
        if (!FileAccess.FileExists(SavePath) && FileAccess.FileExists(SavePath + ".bak"))
        {
            DirAccess.Open("user://")?.Rename(SavePath.GetFile() + ".bak", SavePath.GetFile());
            GD.Print("[读档] 主存档缺失，已从 .bak 恢复");
        }

        // 检查存档文件是否存在
        if (!FileAccess.FileExists(SavePath))
        {
            GD.Print("[读档] 没有找到存档");
            return false;
        }

        using var file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PrintErr("[读档] 打开存档失败");
            return false;
        }

        string json = file.GetAsText();

        try
        {
            // 把 JSON 字符串还原成 SaveData 对象
            var saveData = JsonSerializer.Deserialize<SaveData>(json);
            if (saveData == null)
            {
                GD.PrintErr("[读档] 存档内容是空的，按无存档处理");
                return false;
            }
            bool recoveredTravelItems = false;

            // 把读到的数据恢复到当前状态
            Affection = saveData.affection;
            Courage = saveData.courage;
            Growth = saveData.growth; // 老存档没有 → 0（新系统从当前进度开始积）
            Energy = saveData.energy; // 老存档没有 → 0，进养成面板会按日回满
            CultivateEnergyDay = saveData.energyDay ?? "";
            JieCultivateStage = saveData.jieCultivateStage;
            ExShort = saveData.exShort;
            ExLong = saveData.exLong;
            DailyTaskDay = saveData.dailyTaskDay ?? "";
            DailyTaskIds = saveData.dailyTaskIds != null
                ? new System.Collections.Generic.List<string>(saveData.dailyTaskIds)
                : new System.Collections.Generic.List<string>();
            socialAff.Clear();
            if (saveData.socialAff != null)
                foreach (var kv in saveData.socialAff)
                    socialAff[kv.Key] = kv.Value;
            cultivateDone.Clear();
            if (saveData.cultivateDone != null)
                foreach (var id in saveData.cultivateDone)
                    if (!string.IsNullOrEmpty(id))
                        cultivateDone.Add(id);
            cultivateSkills.Clear();
            if (saveData.cultivateSkills != null)
                foreach (var kv in saveData.cultivateSkills)
                    cultivateSkills[kv.Key] = kv.Value;
            CurrentChapter = saveData.currentChapter;
            ChapterProgress = saveData.chapterProgress;
            ResumePending = ChapterProgress != null
                && ChapterProgress.chapter == CurrentChapter
                && ChapterProgress.HasAny;
            // 最远进度：老存档没有这个字段（读出 0）→ 按当前章补，解锁上限不能比当前还低
            FurthestChapter = FurtherChapter(saveData.furthestChapter, saveData.currentChapter);
            // 【第三轮反馈 13】通关标记：老存档没有 cleared 字段，但章节号 99 本身就是"通关过"，
            // 按它补一份，免得老玩家二周目入口反而被藏起来。
            Cleared = saveData.cleared || saveData.currentChapter >= 99;
            HiddenItemsFound = saveData.hiddenItemsFound;
            choiceHistory = saveData.choiceHistory ?? new();
            hiddenItemIds.Clear();
            foreach (var id in saveData.hiddenItemIds ?? new())
                hiddenItemIds.Add(id);

            // 动态事件清单（老存档没有这个字段 → 读出 null，按空处理即可，不用升版本）
            liveEvents.Clear();
            foreach (var id in saveData.liveEvents ?? new())
                if (!string.IsNullOrEmpty(id))
                    liveEvents.Add(id);

            // 系统页面"看过"标记 + 背包（第十五轮；老存档同样按空处理）
            seenPages.Clear();
            foreach (var id in saveData.seenPages ?? new())
                if (!string.IsNullOrEmpty(id))
                    seenPages.Add(id);
            inventory.Clear();
            foreach (var id in saveData.inventory ?? new())
                if (!string.IsNullOrEmpty(id))
                    inventory.Add(id);
            // 隐藏物品老档里记在 hiddenItemIds，背包一并收编，别让老玩家"拿到了但背包里没有"
            foreach (var id in hiddenItemIds)
                inventory.Add(id);

            // 旅行桌面补账：旧档可能已经走过对应剧情，却没把纪念物写进背包。
            // 这里直接补进集合，全部恢复完以后只统一 SaveGame 一次，避免读档途中反复写盘。
            void RecoverTravelItem(bool earned, string itemId)
            {
                if (earned && inventory.Add(itemId))
                {
                    recoveredTravelItems = true;
                    GD.Print($"[读档] 旅行纪念物已归位：{itemId}");
                }
            }
            bool choseCh19Seat = HasChoice("ch19_seat")
                || HasChoice("ch19_seat_0") || HasChoice("ch19_seat_1") || HasChoice("ch19_seat_2");
            RecoverTravelItem(choseCh19Seat, "train_tickets");
            RecoverTravelItem(HasChoice("ch20_photo"), "ganjiang_photo");
            int shellChoice = GetChoice("ch21_shell");
            bool keptShells = shellChoice is 0 or 2
                || HasChoice("ch21_shell_0") || HasChoice("ch21_shell_2");
            RecoverTravelItem(keptShells, "shell_pair");

            // 背包"看过"标记（第十五轮；老存档没有这个字段 → 按空处理）
            bagSeen.Clear();
            foreach (var id in saveData.bagSeen ?? new())
                if (!string.IsNullOrEmpty(id))
                    bagSeen.Add(id);

            // 人物关系账（第十七轮；v2 及更早的存档没有这个字段 → 按空处理，
            // 之后谁被剧情改过备注、加过好友，才会重新出现在这本账上）
            relationships.Clear();
            foreach (var pair in saveData.relationships ?? new())
            {
                if (string.IsNullOrEmpty(pair.Key) || pair.Value == null)
                    continue;
                var state = pair.Value;
                if (string.IsNullOrEmpty(state.stage))
                    state.stage = DataStore.Character(pair.Key)?.Stage ?? "";
                if (state.keyEvents == null)
                    state.keyEvents = new System.Collections.Generic.HashSet<string>();
                relationships[pair.Key] = state;
            }
            SeedRelationships(); // 老档里没记下的"早就认识的人"补齐

            // 第十九轮补账：删除系统上线之前，已经玩过《放过自己》（现在是第八章）的旧档，
            // 默认"那晚的酒没白喝"——宝宝已经在回宿舍的路上删掉了。
            // 不补的话，后面的列表里她还挂在上面，就是穿帮。
            // （第二十二轮编号 +1：原第七章《放过自己》现在是第八章，阈值 7 → 8）
            if (CurrentChapter >= 8 && !IsDeleted("baobao"))
            {
                DeleteFriend("baobao", "legacy_ch08_delete");
                GD.Print("[读档] 旧档补账：第八章的删除已默认发生（baobao）");
            }

            // 置顶联系人 + 已用物品（第十八轮；老存档没有这两个字段 → 按空处理，不用升版本）
            pinnedContacts.Clear();
            foreach (var id in saveData.pinnedContacts ?? new())
                if (!string.IsNullOrEmpty(id))
                    pinnedContacts.Add(id);
            usedItems.Clear();
            foreach (var id in saveData.usedItems ?? new())
                if (!string.IsNullOrEmpty(id))
                    usedItems.Add(id);

            // 已读对白 + 已解锁成就（老存档没有这两个字段 → 按空处理；
            // 成就在下面按现有进度静默补齐，老玩家该有的不会缺）
            seenLines.Clear();
            foreach (var id in saveData.seenLines ?? new())
                if (!string.IsNullOrEmpty(id))
                    seenLines.Add(id);
            achievements.Clear();
            foreach (var id in saveData.achievements ?? new())
                if (!string.IsNullOrEmpty(id))
                    achievements.Add(id);
            triedChoices.Clear();
            foreach (var id in saveData.triedChoices ?? new())
                if (!string.IsNullOrEmpty(id))
                    triedChoices.Add(id);
            MomentsPage.ImportPublished(saveData.momentPublished, saveData.momentPosts);
            // 生活费经济账：老存档没有 economy 字段 → 按空账导入，再补开局生活费
            Economy.Import(saveData.economy);
            SidePlay.Import(saveData.minigames);
            TakeoutLedger.Import(saveData.takeout);
            MemoryAlbum.Import(saveData.albumUnlocked);
            NarrativeLedger.Import(saveData.narrative);
            SeasonalWeatherData.Import(saveData.seasonalWeather);
            CityFreeDayState.Import(saveData.cityFreeDay);
            DelayedEchoes.Import(saveData.emotionalEchoes);
            MemoryAlbum.Backfill();
            ScrapbookState.Import(saveData.scrapbook);
            MusicExtras.Import(saveData.musicExtras);
            LifeLedgerData.Import(saveData.lifeLedger);
            VoiceRecorderData.Import(saveData.voiceMemories);
            MidnightMemoData.Import(saveData.midnightMemos);
            Achievements.SyncSilent(this);

            // 本轮游玩时长（老存档没有这个字段 → 0 起算）
            playBase = saveData.playSeconds;
            playSession = 0;

            // 手机电量（第二十轮 F4）：老存档没有这个字段 → 0，紧接着的进章同步会按章节表校正
            PhoneBattery = Mathf.Clamp(saveData.phoneBattery, 0, 100);

            // 手机永远在身上：老存档里没有"手机"这件物品，读档时补进去，
            // 玩家会看到背包红点亮起 —— 正好借小红点告诉他"现在有个背包了"
            inventory.Add("phone");

            // 数值口径迁移：只有 v1（好感/勇气从 0 起步）需要平移到 50 起点口径。
            // 【第十七轮的坑，先记下】这里以前写的是 version < SaveVersion，
            // 版本从 2 升到 3 的那一刻，它会把 v2 老档的好感/勇气再加一次 50 —— 存档直接爆表。
            // 判据必须绑在"哪一版改的数值"上（StatShiftVersion = 2），不能绑当前版本号。
            bool shifted = false;
            if (saveData.version < StatShiftVersion)
            {
                Affection = Mathf.Clamp(Affection + StatStart, 0, 100);
                Courage = Mathf.Clamp(Courage + StatStart, 0, 100);
                GD.Print($"[读档] 检测到 v{saveData.version} 旧存档，数值已平移到 {StatStart} 起点口径");
                shifted = true;
            }

            // ========== 第二十二轮：分手章插入，全库编号 +1（老档迁移） ==========
            // v3 及以前的存档：currentChapter >= 4 的整体 +1（新 ch05《晚安》插在《天平》之后）；
            // 带章号前缀的记录 id（动态事件 / 选择）一起平移，去重和回顾才不会错位。
            // 第三轮 v5：星月章插入（新 ch04）——v4 存档 ch04+ 全体 +1
            if (saveData.version == 4 && CurrentChapter >= 4 && CurrentChapter != 99)
            {
                CurrentChapter += 1;
                GD.Print($"[读档] 章节号平移（星月章插入）：现在第 {CurrentChapter} 章");
                shifted = true;
            }
            if (saveData.version < ChapterShiftVersion)
            {
                if (CurrentChapter >= 4 && CurrentChapter != 99)
                {
                    CurrentChapter += 1;
                    GD.Print($"[读档] 章节号平移（分手章插入）：现在第 {CurrentChapter} 章");
                }
                for (int i = 0; i < liveEvents.Count; i++)
                    liveEvents[i] = ShiftChapterId(liveEvents[i]);
                var shiftedChoices = new System.Collections.Generic.Dictionary<string, int>();
                foreach (var kv in choiceHistory)
                    shiftedChoices[ShiftChapterId(kv.Key)] = kv.Value;
                choiceHistory = shiftedChoices;
                shifted = true;
            }

            // 章节号平移之后，最远进度跟着当前章重新兜底（老档没有独立的最远字段）
            FurthestChapter = FurtherChapter(FurthestChapter, CurrentChapter);

            // v6：旧顺序是 16 → 17 → 19。停在 / 最远到过 17 且一枚旅行痕迹都没有，
            // 说明这是旧档留下的衔接点；从第十九章接上，不把已通关的 99 拉回来。
            if (saveData.version < SaveVersion
                && !HasAnyTravelProgress()
                && (CurrentChapter == 17 || FurthestChapter == 17))
            {
                if (CurrentChapter == 17)
                    CurrentChapter = 19;
                // 旧存档的 17 当时排在旅行篇前，不能沿用新 StoryOrder 里「最终章」的 rank。
                FurthestChapter = FurthestChapter == 17
                    ? 19
                    : FurtherChapter(FurthestChapter, 19);
                shifted = true;
                GD.Print("[读档] 旧档续接：第十七章之后从旅行篇《去南昌》继续");
            }

            // 存档落后于当前格式 → 顺手写回一次，把新字段（关系账）补上，
            // 下次读档就不用再走一遍迁移。
            ResumePending = ChapterProgress != null
                && ChapterProgress.chapter == CurrentChapter
                && ChapterProgress.HasAny;

            if (shifted || recoveredTravelItems || saveData.version < SaveVersion
                || saveData.economy == null || !saveData.economy.walletInited)
                SaveGame();

            SessionStatics.Reset();
            GD.Print("[读档] 存档加载成功！");
            GD.Print($"  章节: {CurrentChapter}, 好感度: {Affection}, 勇气值: {Courage}");
            return true;
        }
        catch (Exception e)
        {
            GD.PrintErr($"[读档] JSON 解析失败: {e.Message}");
            return false;
        }
    }

    /// <summary>
    /// 是否有存档
    /// </summary>
    public bool HasSaveFile()
    {
        return FileAccess.FileExists(SavePath);
    }

    /// <summary>
    /// 开始新游戏：先把旧存档备份成 savegame_prev.json，再清零。
    /// （试玩反馈 A1：原来点一下"开始游戏"，进度就当场没了，连个招呼都不打）
    /// </summary>
    public void BeginNewGame()
    {
        if (HasSaveFile())
        {
            BackupSave();
        }

        // 二周目种子：开新局前若走过后来 / 通关过，记一笔 ng_plus
        // （Reset 会清普通 choice，只留 ending_seen 与两枚强制操作完成钥匙）
        bool wasNg = Cleared;
        for (int i = 1; i <= 4 && !wasNg; i++)
            if (HasChoice($"ending_seen_{i}"))
                wasNg = true;

        ResetGame();
        SessionStatics.Reset();
        if (wasNg)
            RecordChoice("ng_plus", 1);
        SaveGame();
    }

    /// <summary>把当前存档原样复制一份到 savegame_prev.json（复制失败不影响开始新游戏）</summary>
    private void BackupSave()
    {
        using var src = FileAccess.Open(SavePath, FileAccess.ModeFlags.Read);
        if (src == null)
        {
            GD.PrintErr("[存档] 备份失败：读不到旧存档");
            return;
        }

        string json = src.GetAsText();

        using var dst = FileAccess.Open(PrevSavePath, FileAccess.ModeFlags.Write);
        if (dst == null)
        {
            GD.PrintErr($"[存档] 备份失败：{FileAccess.GetOpenError()}");
            return;
        }

        dst.StoreString(json);
        GD.Print("[存档] 旧存档已备份到 savegame_prev.json");
    }

    /// <summary>
    /// 删除存档（重置游戏用）
    /// </summary>
    public void DeleteSave()
    {
        if (FileAccess.FileExists(SavePath))
        {
            using var dir = DirAccess.Open("user://");
            dir?.Remove("savegame.json");
            GD.Print("[存档] 已删除");
        }
    }

    // ========== 结局判定 ==========

    /// <summary>
    /// 根据属性值判定结局类型
    /// </summary>
    public EndingType GetEndingType()
    {
        var e = NumericData.Data.Endings;
        // 隐藏结局：好感仍低于 hiddenAffectionMax，但找齐所有隐藏物品
        if (HiddenItemsFound >= TotalHiddenItems && Affection < e.HiddenAffectionMax)
            return EndingType.NowIUnderstand;

        // 晴天：双线抬到阈值（勇气略宽，敢开口的人更容易走到）
        if (Affection >= e.SunnyAffection && Courage >= e.SunnyCourage)
            return EndingType.SunnyDay;

        // 南风：中位带——没掉下去就算走到
        if (Affection >= e.SouthAffection && Courage >= e.SouthCourage)
            return EndingType.SouthWind;

        // 寄居蟹：至少一边掉出中位
        return EndingType.HermitCrab;
    }

    /// <summary>
    /// 重置所有游戏状态（新游戏用）
    /// </summary>
    public void ResetGame()
    {
        playBase = 0;
        playSession = 0;
        Affection = StatStart;
        Courage = StatStart;
        Growth = 0;
        Energy = -1;
        CultivateEnergyDay = "";
        JieCultivateStage = 0;
        ExShort = 0;
        ExLong = 0;
        DailyTaskDay = "";
        DailyTaskIds.Clear();
        socialAff.Clear();
        cultivateDone.Clear();
        cultivateSkills.Clear();
        CurrentChapter = 0;
        FurthestChapter = 0;
        ChapterProgress = null;
        ResumePending = false;
        ChapterSceneReady = false;
        ActiveChapter = null;
        HiddenItemsFound = 0;
        hiddenItemIds.Clear();
        // 结局图鉴跨周目累计；两处已经完整做过的强制操作也留一枚轻钥匙，
        // 二周目才有资格略过。冷场/台球解锁钥匙也带走，免得通关后再开二周目货架变灰。
        // 其余剧情选择照常清空。
        var carriedChoices = new System.Collections.Generic.Dictionary<string, int>();
        foreach (var kv in choiceHistory)
            if (kv.Key.StartsWith("ending_seen_")
                || kv.Key == "ch04_done_explore"
                || kv.Key == "ch08_poured_once"
                || kv.Key == "ch18_cold"
                || kv.Key == "ch09_billiard"
                || kv.Key == "share_saved"
                || kv.Key.StartsWith("billiard_puzzle_")
                || kv.Key.StartsWith("ch18_unlock_")
                || kv.Key.StartsWith("ch18_combo_")
                || kv.Key.StartsWith("jukebox_heard_"))
                carriedChoices[kv.Key] = kv.Value;
        choiceHistory.Clear();
        foreach (var kv in carriedChoices)
            choiceHistory[kv.Key] = kv.Value;
        liveEvents.Clear();
        seenPages.Clear();
        inventory.Clear();
        inventory.Add("phone"); // 手机永远在身上（第十五轮：随时能翻出来看）
        bagSeen.Clear();        // 全新的背包 → 红点亮着，提示玩家"翻开看看"
        relationships.Clear();  // 全新的一局：备注清空、关系阶段回到角色卡出厂值
        SeedRelationships();    // 微信列表里本来就在的人，一开始就是好友
        PhoneBattery = 100;     // 全新的一局：满电出门（第二十轮 F4）
        pinnedContacts.Clear(); // 全新的一局：谁都没被置顶
        usedItems.Clear();      // 全新的一局：礼花筒还没拉过
        Economy.Reset();        // 生活费 / 兼职 / 小卖部 / 书桌，跟这一局一起重来
        SidePlay.Reset();       // 驻唱成绩与雨夜信件，跟这一局一起重来
        NarrativeLedger.Reset();
        TakeoutLedger.Reset();  // 外卖小票，跟这一局一起重来
        CityFreeDayState.Reset();
        DelayedEchoes.Reset();
        MemoryAlbum.Reset();
        ScrapbookState.Reset();
        MusicExtras.Reset();
        LifeLedgerData.Reset();
        VoiceRecorderData.Reset();
        MidnightMemoData.Reset();
        SeasonalWeatherData.Reset();
        MomentsPage.ClearPublished(); // 新开一局：朋友圈自己发的清掉（成就/已读仍跨周目）
        // 已读对白与成就故意不清：读过的句子还是读过，成就墙跨周目保留
        GD.Print("[重置] 游戏状态已重置");
    }
}

// ========== 存档数据结构 ==========

/// <summary>
/// 存档数据的结构定义
/// 【Day 2 知识点 - C# 类】
/// 这个类专门用来描述"存档长什么样"，
/// 字段名对应 JSON 里的键名。
/// </summary>
public class SaveData
{
    // 存档结构版本号：老存档缺这个字段时读出来是 0，正好用来触发迁移
    public int version { get; set; }
    public int affection { get; set; }
    public int courage { get; set; }
    /// <summary>成长值（数值策划线；老存档没有这个字段 → 0）</summary>
    public int growth { get; set; }
    /// <summary>养成精力（一期；老存档没有 → 0）</summary>
    public int energy { get; set; }
    public string energyDay { get; set; }
    public int jieCultivateStage { get; set; }
    public int exShort { get; set; }
    public int exLong { get; set; }
    public string dailyTaskDay { get; set; }
    public System.Collections.Generic.List<string> dailyTaskIds { get; set; }
    public System.Collections.Generic.Dictionary<string, int> socialAff { get; set; }
    public System.Collections.Generic.List<string> cultivateDone { get; set; }
    public System.Collections.Generic.Dictionary<string, int> cultivateSkills { get; set; }
    public int currentChapter { get; set; }
    /// <summary>玩到过的最远章节（老存档没有 → 0，读档时按 currentChapter 补）</summary>
    public int furthestChapter { get; set; }
    /// <summary>是否通关过（第三轮；老存档没有这个字段 → false，但 currentChapter>=99 会补齐）</summary>
    public bool cleared { get; set; }
    public int hiddenItemsFound { get; set; }
    public System.Collections.Generic.List<string> hiddenItemIds { get; set; }
    public System.Collections.Generic.Dictionary<string, int> choiceHistory { get; set; }

    // 已送达的手机动态事件 id 清单（第十二轮；老存档里没有这个字段 → null → 按空处理）
    public System.Collections.Generic.List<string> liveEvents { get; set; }

    // 已"进去看过"的系统页面 id（第十五轮；老存档里没有这个字段）
    public System.Collections.Generic.List<string> seenPages { get; set; }

    // 背包物品 id 清单（第十五轮；老存档里没有这个字段）
    public System.Collections.Generic.List<string> inventory { get; set; }

    // 背包里"已经看过"的物品 id（第十五轮；老存档里没有这个字段 → 全算没看过，红点点亮）
    public System.Collections.Generic.List<string> bagSeen { get; set; }

    // 人物关系账（第十七轮；键 = data/characters.json 的角色 id。
    // v2 及更早的存档没有这个字段 → 读出来是 null → 按"谁都没加好友、谁都没备注"处理）
    public System.Collections.Generic.Dictionary<string, RelationshipState> relationships { get; set; }

    // 被置顶的联系人 id 清单（第十八轮；老存档没有这个字段 → 按空处理）
    public System.Collections.Generic.List<string> pinnedContacts { get; set; }

    // 已经"用掉"的物品 id（第十八轮；老存档没有这个字段 → 按空处理）
    public System.Collections.Generic.List<string> usedItems { get; set; }

    /// <summary>手机电量（第二十轮 F4；老存档没有这个字段 → 读档后 0，第一次进章就按章节表同步）</summary>
    public int phoneBattery { get; set; }

    /// <summary>已读对白行键（已读跳过用；老存档没有这个字段 → null → 按空处理）</summary>
    public System.Collections.Generic.List<string> seenLines { get; set; }

    /// <summary>本轮累计游玩秒数（老存档没有这个字段 → 0）</summary>
    public double playSeconds { get; set; }

    /// <summary>已解锁成就 id（跨周目保留；老存档没有这个字段 → 读档时按进度静默补齐）</summary>
    public System.Collections.Generic.List<string> achievements { get; set; }

    /// <summary>试过的选项键 "choiceId#序号"（跨周目保留；老存档没有 → 空）</summary>
    public System.Collections.Generic.List<string> triedChoices { get; set; }

    /// <summary>发过的朋友圈文案组 id（持久化；老存档没有 → 空）</summary>
    public System.Collections.Generic.List<string> momentPublished { get; set; }

    /// <summary>玩家发过的朋友圈正文（持久化；老存档没有 → 空）</summary>
    public System.Collections.Generic.List<MomentUserPostSave> momentPosts { get; set; }

    /// <summary>生活费 / 兼职 / 小卖部 / 书桌（老存档没有 → null → 按空账补开局生活费）</summary>
    public Economy.EconomySave economy { get; set; }

    /// <summary>酒吧驻唱 / 雨夜信件（老存档没有 → null → 空账）</summary>
    public SidePlay.SidePlaySave minigames { get; set; }

    /// <summary>外卖小票与当日自点次数（老存档没有 → null → 空账）</summary>
    public TakeoutLedger.TakeoutSave takeout { get; set; }

    /// <summary>纪念相册已解锁条目（老存档没有 → null → 读档时按进度回填）</summary>
    public System.Collections.Generic.List<string> albumUnlocked { get; set; }

    /// <summary>她那边 / 未发送草稿 / 回复时机 / 书桌拼贴（老存档没有 → null → 空账）</summary>
    public NarrativeLedger.NarrativeSave narrative { get; set; }

    /// <summary>「后来」手账页（老存档没有 → null → 按默认纸、邮戳和题字）</summary>
    public ScrapbookState.ScrapbookSave scrapbook { get; set; }
    /// <summary>卡带修理与一起听（老存档没有 → null → 按未修好、空列表）</summary>
    public MusicExtras.MusicExtrasSave musicExtras { get; set; }
    /// <summary>生活账本的记一笔标签与翻开记录（老存档没有 → null → 空账）</summary>
    public LifeLedgerData.LifeLedgerSave lifeLedger { get; set; }
    /// <summary>录音机已听 / 收藏（老存档没有 → null → 按空账）</summary>
    public VoiceRecorderData.VoiceMemoriesSave voiceMemories { get; set; }
    /// <summary>深夜备忘录：已读、脚注、划掉重想（老存档没有 → null → 空账）</summary>
    public MidnightMemoData.MidnightMemoSave midnightMemos { get; set; }
    /// <summary>季节天气氛围开关与已回复的关心条（老存档没有 → null → 氛围默认开）</summary>
    public SeasonalWeatherData.SeasonalWeatherSave seasonalWeather { get; set; }
    /// <summary>自由活动日地图进度（老存档没有 → null → 按新开一局处理）</summary>
    public CityFreeDayState.CityFreeDaySave cityFreeDay { get; set; }
    /// <summary>延迟回声：礼物、小事、两难后的克制回音（老存档没有 → null → 空账）</summary>
    public DelayedEchoes.EmotionalEchoSave emotionalEchoes { get; set; }

    /// <summary>章内续玩进度（老存档没有 → null → 从章首开始）</summary>
    public ChapterProgressSave chapterProgress { get; set; }
}

/// <summary>章内续玩：幕、对白序列与行号、章内旗标。缺字段的老档按空处理。</summary>
public class ChapterProgressSave
{
    public int chapter { get; set; }
    public int phase { get; set; }
    public string sequenceId { get; set; }
    public int lineIndex { get; set; }
    public string choiceGroupId { get; set; }
    public System.Collections.Generic.Dictionary<string, int> flags { get; set; }

    public bool HasAny =>
        phase != 0
        || lineIndex > 0
        || !string.IsNullOrEmpty(sequenceId)
        || !string.IsNullOrEmpty(choiceGroupId)
        || (flags != null && flags.Count > 0);
}

/// <summary>玩家朋友圈存档条目（只留正文与时间，反应下次打开再慢慢补）</summary>
public class MomentUserPostSave
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public string Time { get; set; } = "";
}

/// <summary>
/// 一个人和主角之间的关系账（存在存档里，跟着玩家的脚步变）
///
/// 【知识点 - 为什么字段名全小写】
/// 存档 JSON 里的键名要和这个类的属性名一字不差（System.Text.Json 读档时默认区分大小写）。
/// 上面 SaveData 的老字段都是小写开头，这里跟着同一套写法，
/// 玩家用记事本打开存档看得懂，手动改也不会改不动。
/// </summary>
public class RelationshipState
{
    /// <summary>加上好友了吗（第九章江洁靠这条决定她出不出现在会话列表）</summary>
    public bool friended { get; set; }

    /// <summary>玩家给他/她改的备注名；空串 = 没改过，显示时回落到联系人本名</summary>
    public string remark { get; set; } = "";

    /// <summary>关系阶段（just_met / friend / close / dating…）；空 = 用角色卡里的出厂值</summary>
    public string stage { get; set; } = "";

    /// <summary>关键节点：这个人身上发生过的事（ch10_first_chat、ch10_remark…），用来去重和后续章节判定</summary>
    public System.Collections.Generic.HashSet<string> keyEvents { get; set; } = new();

    /// <summary>
    /// 已删除这位联系人（第十九轮第七章：酒过三巡亲手删掉的那一刀）。
    /// 删了就是删了——会话列表 / 通讯录 / 朋友圈里都不再出现。
    /// 老存档没有这个字段 → 反序列化后是 false，正好等于"还没删"，不用升存档版本。
    /// </summary>
    public bool deleted { get; set; }
}

/// <summary>
/// 结局类型枚举
/// 【Day 2 知识点 - C# 枚举 enum】
/// enum 把一组有意义的名字和数字对应起来，代码里用名字更直观
/// </summary>
public enum EndingType
{
    SunnyDay = 1,        // 晴天（完美结局）
    SouthWind = 2,       // 南风（温暖结局）
    HermitCrab = 3,      // 寄居蟹（遗憾结局）
    NowIUnderstand = 4   // 开始懂了（隐藏结局）
}

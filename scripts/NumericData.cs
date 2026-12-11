using System.Collections.Generic;

/// <summary>
/// 数值总表（data/numeric/numeric.json 的代码侧口径）
///
/// 成长曲线、伤害公式、敌人曲线、评分权重、经济参数都在 JSON 里，
/// 这里只负责读出来、算阶段。改数值不碰代码，和卡表一个规矩。
/// </summary>
public static class NumericData
{
    public class Stage
    {
        public int Min { get; set; }
        public string Title { get; set; } = "";
        public string Perk { get; set; } = "";
    }

    public class GrowthCfg
    {
        public int ChapterAwardDefault { get; set; } = 8;
        public Dictionary<string, int> ChapterAwards { get; set; } = new();
        public int BattleAwardS { get; set; } = 12;
        public int BattleAwardA { get; set; } = 8;
        public int BattleAwardB { get; set; } = 5;
        public List<Stage> Stages { get; set; } = new();
    }

    public class FormulaCfg
    {
        public int MinDamage { get; set; } = 1;
        public int AtmosphereHigh { get; set; } = 16;
        public float AtmosphereHighFactor { get; set; } = 1.25f;
        public int AtmosphereMid { get; set; } = 8;
        public float AtmosphereMidFactor { get; set; } = 1.0f;
        public float AtmosphereLowFactor { get; set; } = 0.8f;
        public float ComboStep { get; set; } = 0.05f;
        public float ComboCap { get; set; } = 1.3f;
        public float CritChance { get; set; } = 0.12f;
        public float CritFactor { get; set; } = 1.8f;
        public float CritStageBonus { get; set; } = 0.05f;
    }

    public class EnemyCurveCfg
    {
        public float HpBase { get; set; } = 6;
        public float HpPerWave { get; set; } = 2.0f;
        public float AtkBase { get; set; } = 1;
        public float AtkPerWave { get; set; } = 0.4f;
        public float GuardPerWave { get; set; } = 0.5f;
        public float MiniMul { get; set; } = 0.6f;
        public float NormalMul { get; set; } = 1.0f;
        public float HeavyMul { get; set; } = 1.3f;
        public float BossMul { get; set; } = 1.8f;
        public float MiniAtkMul { get; set; } = 0.5f;
        public float RusherMul { get; set; } = 0.85f;   // 催场客：血薄
        public float RusherAtkMul { get; set; } = 1.35f; // 手快，专打后排
        public int BossGuardAdd { get; set; } = 1;
    }

    public class ScoreCfg
    {
        public int DamageWeight { get; set; } = 1;
        public int KillWeight { get; set; } = 10;
        public int WaveClearWeight { get; set; } = 20;
        public int AtmosphereWeight { get; set; } = 4;
        public int BossWeight { get; set; } = 50;
        public int GradeSScore { get; set; } = 450;
        public int GradeSAtmosphere { get; set; } = 12;
        /// <summary>S 级硬门槛：必须打散冷场王，光靠守波攒分只能到 A</summary>
        public bool GradeSRequiresBoss { get; set; } = true;
        public int GradeAScore { get; set; } = 230;
    }

    public class EconomyCfg
    {
        public int WarmthPerAtmosphere { get; set; } = 4;
        public int PityFrontDraws { get; set; } = 3;
    }

    public class EndingsCfg
    {
        public int SunnyAffection { get; set; } = 70;
        public int SunnyCourage { get; set; } = 65;
        public int SouthAffection { get; set; } = 50;
        public int SouthCourage { get; set; } = 50;
        public int HiddenAffectionMax { get; set; } = 50;
    }

    public class NumericFile
    {
        public GrowthCfg Growth { get; set; } = new();
        public FormulaCfg Formula { get; set; } = new();
        public EnemyCurveCfg EnemyCurve { get; set; } = new();
        public ScoreCfg Score { get; set; } = new();
        public EconomyCfg Economy { get; set; } = new();
        public EndingsCfg Endings { get; set; } = new();
    }

    private static NumericFile data;

    public static NumericFile Data =>
        data ??= DataStore.LoadJson<NumericFile>("res://data/numeric/numeric.json") ?? new NumericFile();

    /// <summary>成长阶段序号（0 起）；阶段表按 min 升序，取够格的最高一档</summary>
    public static int StageIndex(int growth)
    {
        int idx = 0;
        var stages = Data.Growth.Stages;
        for (int i = 0; i < stages.Count; i++)
            if (growth >= stages[i].Min)
                idx = i;
        return idx;
    }

    public static Stage StageOf(int growth)
    {
        var stages = Data.Growth.Stages;
        if (stages.Count == 0)
            return new Stage();
        return stages[StageIndex(growth)];
    }

    /// <summary>下一阶段（已满级返回 null）</summary>
    public static Stage NextStage(int growth)
    {
        var stages = Data.Growth.Stages;
        int idx = StageIndex(growth);
        return idx + 1 < stages.Count ? stages[idx + 1] : null;
    }

    /// <summary>双线换算：剧情成长阶段反哺冷场战斗 —— 开局暖场（「开始懂」+1，「开始懂了」再 +1）</summary>
    public static int CombatWarmthBonus(int growth)
    {
        int stage = StageIndex(growth);
        if (stage >= 4) return 2;
        if (stage >= 2) return 1;
        return 0;
    }

    /// <summary>双线换算：暴击率加成（「很懂了」起 +CritStageBonus）</summary>
    public static float CombatCritBonus(int growth) => StageIndex(growth) >= 3 ? Data.Formula.CritStageBonus : 0f;

    /// <summary>打完一章给多少成长（special 表优先，否则默认值）</summary>
    public static int ChapterAward(int chapterIndex)
    {
        return Data.Growth.ChapterAwards.TryGetValue(chapterIndex.ToString(), out int v)
            ? v
            : Data.Growth.ChapterAwardDefault;
    }

    public static int BattleAward(int grade)
    {
        return grade switch
        {
            0 => Data.Growth.BattleAwardS,
            1 => Data.Growth.BattleAwardA,
            _ => Data.Growth.BattleAwardB,
        };
    }
}

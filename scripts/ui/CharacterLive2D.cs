using Godot;

/// <summary>
/// 江晚萤 / 陆洵 Live2D 路径与立绘 id 映射。
/// 把正式 `.model3.json` 放到约定目录即自动启用；没有模型时各槽回退 L2 / 静帧。
/// </summary>
public static class CharacterLive2D
{
    public const string JieModel = "res://assets/live2d/jie/Jie.model3.json";
    public const string LuxunModel = "res://assets/live2d/luxun/Luxun.model3.json";

    public enum Who
    {
        None,
        Jie,
        Luxun,
    }

    public static Who WhoFromPortraitId(string portraitId)
    {
        if (string.IsNullOrEmpty(portraitId))
            return Who.None;
        if (portraitId.StartsWith("jie_"))
            return Who.Jie;
        if (portraitId == "luxun_round")
            return Who.None; // 序章圆头像走静帧，避免半身模型再被裁进圆框
        if (portraitId.StartsWith("luxun_"))
            return Who.Luxun;
        return Who.None;
    }

    public static string OfficialModel(Who who) => who switch
    {
        Who.Jie => JieModel,
        Who.Luxun => LuxunModel,
        _ => null,
    };

    /// <summary>
    /// 解析实际可挂的 model3 路径。
    /// 优先正式角色；若开了样例演示且无正式模型，才回落 Haru/Mao。
    /// </summary>
    public static string ResolveModelPath(Who who)
    {
        if (who == Who.None)
            return null;
        if (GameSettings.Instance?.EnableCharacterLive2D == false)
            return null;

        string official = OfficialModel(who);
        if (!string.IsNullOrEmpty(official)
            && ResourceLoader.Exists(official)
            && Live2DPortraitHost.ShouldMountModel(official))
            return official;

        if (GameSettings.Instance?.AllowSampleLive2D == true)
        {
            string sample = who == Who.Jie
                ? Live2DPortraitHost.SampleHerModel
                : Live2DPortraitHost.SampleHimModel;
            if (Live2DPortraitHost.ShouldMountModel(sample))
                return sample;
        }

        return null;
    }

    public static bool HasOfficialModel(Who who)
    {
        string p = OfficialModel(who);
        return !string.IsNullOrEmpty(p) && ResourceLoader.Exists(p);
    }

    /// <summary>对白立绘 id → 建议 Expression 名（正式模型可沿用；样例走近似）。</summary>
    public static void ExpressionHints(string portraitId, Who who, out string preferred, out string[] fallbacks)
    {
        preferred = null;
        fallbacks = System.Array.Empty<string>();
        if (string.IsNullOrEmpty(portraitId) || who == Who.None)
            return;

        string mood = portraitId;
        int us = portraitId.IndexOf('_');
        if (us >= 0 && us < portraitId.Length - 1)
            mood = portraitId[(us + 1)..];

        if (who == Who.Jie)
        {
            // 正式模型建议表情名；样例 Haru 作第二候选
            preferred = mood switch
            {
                "laugh" => "laugh",
                "smile" or "winter_smile" or "cold_smile" => "smile",
                "shy" or "cold_listen" => "shy",
                "surprise" => "surprise",
                "cold_soft" or "soft" => "soft",
                _ => "soft",
            };
            fallbacks = mood switch
            {
                "laugh" => new[] { "F02", "F05", "F01" },
                "smile" or "winter_smile" or "cold_smile" => new[] { "F05", "F01" },
                "shy" or "cold_listen" => new[] { "F07", "F04", "F01" },
                "surprise" => new[] { "F06", "F02", "F01" },
                _ => new[] { "F01" },
            };
        }
        else
        {
            preferred = mood switch
            {
                "laugh" or "smile" or "cold_smile" => "smile",
                "surprise" => "surprise",
                _ => "soft",
            };
            fallbacks = mood switch
            {
                "laugh" or "smile" or "cold_smile" => new[] { "exp_02", "exp_04", "exp_01" },
                "surprise" => new[] { "exp_04", "exp_01" },
                _ => new[] { "exp_01" },
            };
        }
    }
}

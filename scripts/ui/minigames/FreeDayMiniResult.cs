/// <summary>自由活动日动手环节的结算。Grade 用来缩放小费、唱功、心境和默契。</summary>
public sealed class FreeDayMiniResult
{
    public string Grade = "稳健发挥";
    public int Score;
    public int MaxScore;
    public bool Skipped;
    public int MoneyBonus;
    public int SingingBonus;
    public int MoodBonus;
    public int ChemistryBonus;
    public string Note = "";

    public static FreeDayMiniResult Bar(int hits, int perfects, int total, bool skipped)
    {
        var result = new FreeDayMiniResult { Score = hits, MaxScore = total, Skipped = skipped };
        if (skipped)
        {
            result.Grade = "稳健发挥";
            result.MoneyBonus = 0;
            result.SingingBonus = 0;
            result.Note = "你跳过了跟拍，按平时的手感把这首唱完。";
            return result;
        }
        float ratio = total <= 0 ? 0f : (perfects * 1f + hits * 0.55f) / total;
        if (ratio >= 0.82f)
        {
            result.Grade = "完美演出";
            result.MoneyBonus = 14;
            result.SingingBonus = 3;
            result.MoodBonus = 2;
            result.Note = "副歌时有人把杯子放下。小费比平时厚一点，嗓子也更开。";
        }
        else if (ratio >= 0.48f)
        {
            result.Grade = "稳健发挥";
            result.MoneyBonus = 4;
            result.SingingBonus = 1;
            result.Note = "没有走神，也没有特别亮。老板照旧把今晚的份给你。";
        }
        else
        {
            result.Grade = "略微走音";
            result.MoneyBonus = -6;
            result.SingingBonus = 0;
            result.MoodBonus = -1;
            result.Note = "第二段进晚了半拍。掌声还在，口袋却轻了一点。";
        }
        return result;
    }

    public static FreeDayMiniResult Ride(int caught, int hits, bool withWanying, bool skipped)
    {
        var result = new FreeDayMiniResult { Score = caught, MaxScore = caught + hits, Skipped = skipped };
        if (skipped)
        {
            result.Grade = "稳健发挥";
            result.MoodBonus = 1;
            result.Note = "你按平时的速度骑完这段江岸。";
            return result;
        }
        if (hits == 0 && caught >= 4)
        {
            result.Grade = "完美演出";
            result.MoodBonus = 4;
            result.ChemistryBonus = withWanying ? 3 : 0;
            result.Note = withWanying
                ? "晚风把你们的车铃吹到同一拍。她回头看你，没有说话。"
                : "水洼都让开了。江面上那一层金还没散。";
        }
        else if (hits <= 2)
        {
            result.Grade = "稳健发挥";
            result.MoodBonus = 2;
            result.ChemistryBonus = withWanying ? 1 : 0;
            result.Note = "有一两处颠了一下，风还是暖的。";
        }
        else
        {
            result.Grade = "略微走音";
            result.MoodBonus = 0;
            result.Note = "车轮碾过两处水洼。裤脚湿了，心境却没有掉下去太多。";
        }
        return result;
    }

    public static FreeDayMiniResult Bookstore(int found, bool skipped)
    {
        var result = new FreeDayMiniResult { Score = found, MaxScore = 6, Skipped = skipped };
        if (skipped)
        {
            result.Grade = "稳健发挥";
            result.Note = "你没有细翻，按店里摆着的样子看了一圈。";
            return result;
        }
        if (found >= 4)
        {
            result.Grade = "完美演出";
            result.MoneyBonus = -4;
            result.MoodBonus = 2;
            result.Note = "格子深处翻出旧卡带和明信片。老板少算了你几块钱。";
        }
        else if (found >= 2)
        {
            result.Grade = "稳健发挥";
            result.MoodBonus = 1;
            result.Note = "翻到一两样还能带走的旧物。纸页的味道还在手上。";
        }
        else
        {
            result.Grade = "略微走音";
            result.Note = "架子上大多是别人翻过的空位。你还是买了原本想买的那样。";
        }
        return result;
    }
}

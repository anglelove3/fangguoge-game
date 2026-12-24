using Godot;
using System;

/// <summary>
/// 养成总面板（主菜单 / 手机「关系」App 共用内容）。
/// 条为主、点开看数字（W3）；跳过对白不耗精力。
/// </summary>
public partial class CultivatePanel : Control
{
    private VBoxContainer body;

    public static void Show(Control host)
    {
        if (host == null)
            return;
        if (host.GetNodeOrNull<Control>("CultivateLayer") != null)
            return;
        var layer = new Control { Name = "CultivateLayer", MouseFilter = MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        layer.AddChild(new EscDismiss());
        host.AddChild(layer);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.72f }, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        layer.AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
                layer.QueueFree();
        };

        var panel = new CultivatePanel { Name = "CultivatePanel" };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        panel.OffsetLeft = -420;
        panel.OffsetRight = 420;
        panel.OffsetTop = -340;
        panel.OffsetBottom = 340;
        layer.AddChild(panel);
        panel.Build(onClose: () => layer.QueueFree(), hostForPlay: host);
    }

    /// <summary>嵌进手机 DemoApp 正文区。</summary>
    public static void FillPhoneBody(Control bodyHost, Action requestRefresh = null)
    {
        foreach (var c in bodyHost.GetChildren())
            (c as Node)?.QueueFree();
        var panel = new CultivatePanel { Name = "CultivatePanelPhone" };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        bodyHost.AddChild(panel);
        panel.Build(onClose: null, hostForPlay: bodyHost.GetTree()?.CurrentScene as Control, compact: true, requestRefresh: requestRefresh);
    }

    private void Build(Action onClose, Control hostForPlay, bool compact = false, Action requestRefresh = null)
    {
        var gm = GameManager.Instance;
        Cultivate.EnsureDay(gm);
        Cultivate.InitExIfNeeded(gm);
        Cultivate.EnsureJieStage(gm);

        MouseFilter = MouseFilterEnum.Stop;
        var shell = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        shell.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        shell.AddThemeStyleboxOverride("panel", PaperUi.Panel(PaperUi.Paper, radius: 14, border: 1, shadow: 8));
        AddChild(shell);

        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 8);
        shell.AddChild(UiKit.WrapMargin(outer, compact ? 16 : 22, compact ? 12 : 18, compact ? 16 : 22, compact ? 12 : 18));

        var title = Make($"关系与自我{(compact ? "" : " · 养成")}", compact ? 22 : 26, PaperUi.Ink);
        outer.AddChild(title);

        // 精力
        int em = Cultivate.Data.EnergyMax;
        int ev = gm?.Energy ?? em;
        string eWord = Cultivate.MeterWord("energy", ev * 100 / Mathf.Max(1, em));
        outer.AddChild(Make($"精力 {Bar(ev, em)}  {eWord}（{ev}/{em}）· 跳过对白不耗", compact ? 15 : 17, PaperUi.InkSoft));

        // 现女友
        var jie = Cultivate.JieStageOf(gm);
        outer.AddChild(Section("现女友 · 能养成",
            $"阶段《{jie.Name}》· {jie.Blurb}\n好感条 {Bar(gm?.Affection ?? 50, 100)}（点开：{gm?.Affection ?? 50}）"));

        // 前女友
        var ex = Cultivate.Data.Ex;
        int es = gm?.ExShort ?? 0;
        int el = gm?.ExLong ?? 0;
        outer.AddChild(Section("前女友 · 看得见的养不成",
            $"{ex?.ShortName} {Bar(es, 100)} {Cultivate.MeterWord("exShort", es)}（{es}）\n" +
            $"{ex?.LongName} {Bar(el, ex?.LongCap ?? 55)} {Cultivate.MeterWord("exLong", el)}（{el}/{ex?.LongCap ?? 55}）\n" +
            "短满 ≠ 能在一起。任务奖励只有勇气 / 成长 / 真相。"));

        if (Cultivate.CanFakeFull(gm))
        {
            string tip = Cultivate.FarewellReady(gm)
                ? "条件已够：可进入假满收束（专章三期补全；现可看规则提示）。"
                : "短高长低已触发门——告别任务未做满，假满演出会偏「空」。";
            outer.AddChild(Make("⚠ " + tip, compact ? 14 : 16, PaperUi.Accent));
        }

        // 滚动区
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, compact ? 220 : 280),
        };
        outer.AddChild(scroll);
        body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(body);
        body.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        // B1：今日一屏——任务 + 饭局 + 精力收在最上
        body.AddChild(Make("今日", compact ? 17 : 19, PaperUi.Ink));
        body.AddChild(Make(Cultivate.TodayDigest(gm), compact ? 13 : 15, PaperUi.InkSoft));
        var todayMeal = new Button
        {
            Text = "开今日饭局（标准局可刷旁契）",
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(0, 40),
        };
        PaperUi.StyleDrawerRow(todayMeal, compact ? 15 : 17);
        todayMeal.Pressed += () =>
        {
            if (gm?.HasChoice("ch18_cold") != true)
            {
                Toast("走过约会章冷场后，今日饭局才会开放。");
                return;
            }
            onClose?.Invoke();
            if (hostForPlay != null && GodotObject.IsInstanceValid(hostForPlay))
                ColdPlay.LaunchDaily(hostForPlay);
            else
                Toast("请从主菜单「关系养成」进入后再开饭局。");
        };
        body.AddChild(todayMeal);

        body.AddChild(Make("生活费 · 兼职与小卖部", compact ? 17 : 19, PaperUi.Ink));
        Economy.EnsureWallet(gm);
        Economy.GrantDailyStipend(gm);
        body.AddChild(Make($"{Economy.CurrencyName} {Economy.LivingAllowance} · 书桌 {Economy.DeskProgress().Owned}/{Economy.DeskProgress().Total} · 送礼温度 {Economy.GiftBond}（不改主线好感）",
            compact ? 13 : 15, PaperUi.InkSoft));
        var jobsBtn = new Button { Text = "日常兼职 · 花精力换生活费", Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 40) };
        PaperUi.StyleDrawerRow(jobsBtn, compact ? 16 : 18);
        jobsBtn.Pressed += () =>
        {
            var host = hostForPlay ?? this;
            JobsAppPage.Show(host);
        };
        body.AddChild(jobsBtn);
        var shopBtn = new Button { Text = "晚风小卖部 · 礼物 / 卡牌 / 壁纸 / 陈列", Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 40) };
        PaperUi.StyleDrawerRow(shopBtn, compact ? 16 : 18);
        shopBtn.Pressed += () =>
        {
            var host = hostForPlay ?? this;
            ShopAppPage.Show(host);
        };
        body.AddChild(shopBtn);
        var deskBtn = new Button { Text = "书桌陈列柜 · 看看这一路留下的东西", Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 40) };
        PaperUi.StyleDrawerRow(deskBtn, compact ? 16 : 18);
        deskBtn.Pressed += () =>
        {
            var host = hostForPlay ?? this;
            DeskShowcase.Show(host);
        };
        body.AddChild(deskBtn);

        body.AddChild(Make("今日可做", compact ? 17 : 19, PaperUi.Ink));
        foreach (var d in Cultivate.TodayTasks(gm))
        {
            bool done = gm.HasCultivateDone($"daily_{Cultivate.TodayKey()}_{d.Id}");
            var btn = new Button
            {
                Text = done ? $"✓ {d.Title}" : $"{d.Title}（精力 {d.Energy}）",
                Disabled = done,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 40),
            };
            PaperUi.StyleDrawerRow(btn, compact ? 16 : 18);
            var captured = d;
            btn.Pressed += () => DoDaily(captured, hostForPlay, onClose, requestRefresh);
            body.AddChild(btn);
        }

        body.AddChild(Make("前女友 · 苦奖励任务", compact ? 17 : 19, PaperUi.Ink));
        if (ex?.RuleLines != null)
            foreach (var line in ex.RuleLines)
                body.AddChild(Make("· " + line, compact ? 13 : 15, PaperUi.Muted));
        foreach (var t in Cultivate.Data.BitterTasks ?? new())
        {
            bool done = gm.HasCultivateDone(t.Id);
            var btn = new Button
            {
                Text = done ? $"✓ {t.Title}" : $"{t.Title}（精力 {t.Energy} · {t.Reward}+{t.RewardValue}）",
                Disabled = done,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 40),
            };
            PaperUi.StyleDrawerRow(btn, compact ? 16 : 18);
            var id = t.Id;
            btn.Pressed += () =>
            {
                string msg = Cultivate.CompleteBitter(gm, id);
                Toast(msg);
                Rebuild(onClose, hostForPlay, compact, requestRefresh);
            };
            body.AddChild(btn);
        }

        body.AddChild(Make("活动皮肤", compact ? 17 : 19, PaperUi.Ink));
        foreach (var a in Cultivate.Data.Activities ?? new())
        {
            var btn = new Button
            {
                Text = $"{a.Name}（精力 {a.Energy}）· {a.Blurb}",
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 40),
            };
            PaperUi.StyleDrawerRow(btn, compact ? 16 : 18);
            var aid = a.Id;
            btn.Pressed += () =>
            {
                string msg = Cultivate.RunActivity(gm, aid, out string pressureId);
                Toast(msg);
                if (!string.IsNullOrEmpty(pressureId) && !msg.Contains("不够"))
                    ShowPressure(pressureId, onClose, hostForPlay, compact, requestRefresh);
                else
                    Rebuild(onClose, hostForPlay, compact, requestRefresh);
            };
            body.AddChild(btn);
        }

        body.AddChild(Make("社交薄层", compact ? 17 : 19, PaperUi.Ink));
        foreach (var c in Cultivate.Data.SocialContacts ?? new())
        {
            int aff = gm.GetSocialAff(c.Id);
            var btn = new Button
            {
                Text = $"{c.Name} · 好感条 {Bar(aff, 100)}（{aff}）· 点一下刷存在感",
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 36),
            };
            PaperUi.StyleDrawerRow(btn, compact ? 15 : 17);
            var cid = c.Id;
            btn.Pressed += () =>
            {
                Toast(Cultivate.NudgeSocial(gm, cid));
                Rebuild(onClose, hostForPlay, compact, requestRefresh);
            };
            body.AddChild(btn);
        }

        body.AddChild(Make("自我 · 习惯", compact ? 17 : 19, PaperUi.Ink));
        body.AddChild(Make($"成长阶段《{gm?.GrowthStageTitle}》· 累计 {gm?.Growth ?? 0}",
            compact ? 14 : 16, PaperUi.InkSoft));
        foreach (var h in Cultivate.Data.Habits ?? new())
        {
            string dayKey = $"{h.Id}_{Cultivate.TodayKey()}";
            bool done = gm.HasCultivateDone(dayKey);
            var btn = new Button
            {
                Text = done ? $"✓ {h.Name}" : $"{h.Name}（精力 {h.Energy}）",
                Disabled = done,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 36),
            };
            PaperUi.StyleDrawerRow(btn, compact ? 15 : 17);
            var hid = h.Id;
            btn.Pressed += () =>
            {
                Toast(Cultivate.DoHabit(gm, hid));
                Rebuild(onClose, hostForPlay, compact, requestRefresh);
            };
            body.AddChild(btn);
        }

        body.AddChild(Make("自我 · 薄技能树", compact ? 17 : 19, PaperUi.Ink));
        foreach (var s in Cultivate.Data.Skills ?? new())
        {
            int lv = gm.GetCultivateSkill(s.Id);
            var btn = new Button
            {
                Text = lv >= s.Max
                    ? $"✓ 《{s.Name}》{lv}/{s.Max}"
                    : $"升级《{s.Name}》{lv}/{s.Max}（精力 1）",
                Disabled = lv >= s.Max,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 36),
            };
            PaperUi.StyleDrawerRow(btn, compact ? 15 : 17);
            var sid = s.Id;
            btn.Pressed += () =>
            {
                Toast(Cultivate.UpgradeSkill(gm, sid));
                Rebuild(onClose, hostForPlay, compact, requestRefresh);
            };
            body.AddChild(btn);
            body.AddChild(Make(s.Blurb, compact ? 12 : 13, PaperUi.Muted));
        }

        // G7：数值对照（改表不改代码）
        body.AddChild(Make("数值对照", compact ? 17 : 19, PaperUi.Ink));
        body.AddChild(Make(Cultivate.EconomySheet(), compact ? 12 : 14, PaperUi.Muted));

        // 选择回声（与「这一路」同源）
        var echoes = SoftFeedbackFx.RecentEchoLines(compact ? 3 : 5);
        if (echoes.Count > 0)
        {
            body.AddChild(Make("选择回声", compact ? 17 : 19, PaperUi.Ink));
            body.AddChild(Make("说过的话会回来；带着「后来」标记的更响。",
                compact ? 13 : 15, PaperUi.Muted));
            foreach (var (where, line) in echoes)
                body.AddChild(Make($"· {where}——{line}", compact ? 13 : 15, PaperUi.InkSoft));
        }

        body.AddChild(Make("专场（三期）", compact ? 17 : 19, PaperUi.Ink));
        var epJie = new Button
        {
            Text = gm.HasCultivateDone("episode_ep_jie_pressure")
                ? "✓ 现女友 · 压力专场（已走）"
                : $"现女友 · 压力专场（精力 {CultivateEpisodes.Get("ep_jie_pressure")?.Energy ?? 2}）",
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(0, 40),
        };
        PaperUi.StyleDrawerRow(epJie, compact ? 16 : 18);
        epJie.Pressed += () =>
        {
            onClose?.Invoke();
            var host = hostForPlay ?? this;
            CultivateEpisodes.Play(host, "ep_jie_pressure");
        };
        body.AddChild(epJie);

        var epEx = new Button
        {
            Text = gm.HasCultivateDone("episode_ep_ex_fakefull")
                ? "✓ 前女友 · 假满收束（已走）"
                : (Cultivate.CanFakeFull(gm)
                    ? $"前女友 · 假满收束（条件已够 · 精力 {CultivateEpisodes.Get("ep_ex_fakefull")?.Energy ?? 2}）"
                    : "前女友 · 假满收束（可预览 · 条件未满）"),
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(0, 40),
        };
        PaperUi.StyleDrawerRow(epEx, compact ? 16 : 18);
        epEx.Pressed += () =>
        {
            onClose?.Invoke();
            var host = hostForPlay ?? this;
            CultivateEpisodes.Play(host, "ep_ex_fakefull");
        };
        body.AddChild(epEx);

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 12);
        outer.AddChild(row);
        if (onClose != null)
        {
            var close = new Button { Text = "合上" };
            PaperUi.StylePrimaryButton(close, compact ? 16 : 18);
            close.Pressed += () => onClose();
            row.AddChild(close);
        }
        var date = new Button { Text = "赴今日饭局 / 练习桌" };
        PaperUi.StyleGhostButton(date, compact ? 15 : 17);
        date.Pressed += () =>
        {
            int dateCost = Cultivate.Data.Economy?.DateEnergy ?? 2;
            if (!Cultivate.TrySpend(gm, dateCost, out string fail))
            {
                Toast(fail);
                return;
            }
            gm.MarkCultivateDone($"daily_{Cultivate.TodayKey()}_d_date");
            gm.SaveGame();
            onClose?.Invoke();
            if (hostForPlay != null && GodotObject.IsInstanceValid(hostForPlay))
                ColdPlay.LaunchPractice(hostForPlay);
            else
                Toast("请从主菜单「关系养成」进入后再开饭局。");
        };
        row.AddChild(date);
    }

    private void DoDaily(Cultivate.DailyDef d, Control host, Action onClose, Action refresh)
    {
        var gm = GameManager.Instance;
        string dayKey = $"daily_{Cultivate.TodayKey()}_{d.Id}";
        if (gm.HasCultivateDone(dayKey))
        {
            Toast("今天这条做过了。");
            return;
        }

        switch (d.Action)
        {
            case "cold":
                Cultivate.NoteFocus(gm, "jie");
                if (!Cultivate.TrySpend(gm, d.Energy, out string f1))
                {
                    Toast(f1);
                    return;
                }
                gm.MarkCultivateDone(dayKey);
                gm.SaveGame();
                onClose?.Invoke();
                if (host != null)
                    ColdPlay.LaunchPractice(host);
                break;
            case "ex_task":
                var bitter = Cultivate.Data.BitterTasks?.Find(t => !gm.HasCultivateDone(t.Id));
                if (bitter == null)
                {
                    Toast("苦任务都做完了。");
                    return;
                }
                Toast(Cultivate.CompleteBitter(gm, bitter.Id));
                gm.MarkCultivateDone(dayKey);
                gm.SaveGame();
                Rebuild(onClose, host, GetNodeOrNull("CultivatePanelPhone") != null, refresh);
                break;
            case "social":
                var c0 = Cultivate.Data.SocialContacts?[0];
                if (c0 == null)
                    return;
                Toast(Cultivate.NudgeSocial(gm, c0.Id));
                gm.MarkCultivateDone(dayKey);
                gm.SaveGame();
                Rebuild(onClose, host, compact: true, refresh);
                break;
            case "growth":
                if (!Cultivate.TrySpend(gm, d.Energy, out string f2))
                {
                    Toast(f2);
                    return;
                }
                gm.AddGrowth(2);
                gm.MarkCultivateDone(dayKey);
                gm.SaveGame();
                Toast($"看了看成长：《{gm.GrowthStageTitle}》。");
                Rebuild(onClose, host, compact: true, refresh);
                break;
            case "jie_chat":
                Cultivate.NoteFocus(gm, "jie");
                if (!Cultivate.TrySpend(gm, d.Energy, out string f3))
                {
                    Toast(f3);
                    return;
                }
                Cultivate.EnsureJieStage(gm);
                if (gm.JieCultivateStage < 4)
                    gm.JieCultivateStage = Math.Min(4, gm.JieCultivateStage + 1);
                gm.MarkCultivateDone(dayKey);
                gm.SaveGame();
                Toast("回了一条认真的消息。她那边近了一点。");
                Rebuild(onClose, host, compact: true, refresh);
                break;
            case "habit":
                var hab = Cultivate.Data.Habits?.Find(h => !gm.HasCultivateDone($"{h.Id}_{Cultivate.TodayKey()}"));
                if (hab == null)
                {
                    Toast("今天的习惯都打过了。");
                    return;
                }
                Toast(Cultivate.DoHabit(gm, hab.Id));
                gm.MarkCultivateDone(dayKey);
                gm.SaveGame();
                Rebuild(onClose, host, true, refresh);
                break;
            case "act_ktv":
            case "act_ride":
            case "act_table":
            case "act_hike":
            case "act_bar":
            case "act_travel":
            case "act_gym":
            case "act_charity":
            case "act_contest":
            case "act_karaoke_duo":
                string msg = Cultivate.RunActivity(gm, d.Action, out string pid);
                Toast(msg);
                if (!msg.Contains("不够"))
                {
                    gm.MarkCultivateDone(dayKey);
                    gm.SaveGame();
                    if (!string.IsNullOrEmpty(pid))
                        ShowPressure(pid, onClose, host, true, refresh);
                    else
                        Rebuild(onClose, host, true, refresh);
                }
                break;
            default:
                Toast("还没接线。");
                break;
        }
        refresh?.Invoke();
    }

    private void ShowPressure(string cardId, Action onClose, Control host, bool compact, Action refresh)
    {
        var card = Cultivate.Data.PressureCards?.Find(c => c.Id == cardId);
        if (card == null)
        {
            Rebuild(onClose, host, compact, refresh);
            return;
        }
        var layer = new Control { Name = "PressureLayer", MouseFilter = MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(layer);
        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.55f) };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        layer.AddChild(dim);
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", PaperUi.Panel(PaperUi.PaperDeep, 12, 1, 6));
        box.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        box.OffsetLeft = -300;
        box.OffsetRight = 300;
        box.OffsetTop = -180;
        box.OffsetBottom = 180;
        layer.AddChild(box);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        box.AddChild(UiKit.WrapMargin(col, 18, 16, 18, 16));
        col.AddChild(Make(card.Title, 20, PaperUi.Ink));
        col.AddChild(Make(card.Body, 16, PaperUi.InkSoft));
        for (int i = 0; i < card.Choices.Count; i++)
        {
            int idx = i;
            var btn = new Button { Text = card.Choices[i].Text, CustomMinimumSize = new Vector2(0, 38) };
            PaperUi.StyleDrawerRow(btn, 16);
            btn.Pressed += () =>
            {
                Toast(Cultivate.ApplyPressureChoice(GameManager.Instance, cardId, idx));
                layer.QueueFree();
                Rebuild(onClose, host, compact, refresh);
            };
            col.AddChild(btn);
        }
    }

    private void Rebuild(Action onClose, Control host, bool compact, Action refresh)
    {
        foreach (var c in GetChildren())
            c.QueueFree();
        Build(onClose, host, compact, refresh);
        refresh?.Invoke();
    }

    private static string Bar(int v, int max)
    {
        max = Mathf.Max(1, max);
        int filled = Mathf.Clamp(v * 10 / max, 0, 10);
        return "[" + new string('■', filled) + new string('□', 10 - filled) + "]";
    }

    private static Label Make(string text, int size, Color color)
    {
        var l = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        l.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private Control Section(string title, string bodyText)
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 2);
        box.AddChild(Make(title, 16, PaperUi.Ink));
        box.AddChild(Make(bodyText, 14, PaperUi.InkSoft));
        return box;
    }

    private void Toast(string msg) =>
        DialogueManager.Instance?.ShowMetaToast("养成", msg);
}

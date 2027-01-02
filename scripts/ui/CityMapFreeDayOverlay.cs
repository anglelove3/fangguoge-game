using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 自由活动日：马鞍山长江东岸 + 秀山校区手绘地图。
/// 入口在主菜单「生活」纸签；章间也可调用 OfferBetweenChapters，不打断原有切章。
/// </summary>
public partial class CityMapFreeDayOverlay : Control
{
    public const string LayerName = "CityFreeDayLayer";

    private Action onClosed;
    private CityMapCanvas mapCanvas;
    private ColorRect slotTint;
    private Label dayLabel;
    private Label slotPill;
    private Label moneyLabel;
    private Label energyLabel;
    private Label singingLabel;
    private Label moodLabel;
    private Button romanceBtn;
    private Control eventLayer;
    private Control diaryLayer;
    private Control coupleLayer;
    private readonly List<Button> pinButtons = new();
    private CityFreeDayData.LocationDef openLoc;
    private CityFreeDayData.EventDef openEvent;
    private CityFreeDayState.ActionResult lastResult;
    private bool skipMinigames;
    private CityFreeDayData.DilemmaDef openDilemma;
    private string lastLivingCue = "";
    private string lastFollowUp = "";

    public static void Show(Control host, Action closed = null)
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

        if (GameManager.Instance != null && GameManager.Instance.HasSaveFile())
            GameManager.Instance.LoadGame();
        CityFreeDayState.EnsureInited();

        var canvas = new CanvasLayer { Name = LayerName, Layer = 88 };
        tree.Root.AddChild(canvas);
        var overlay = new CityMapFreeDayOverlay { onClosed = closed };
        overlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        canvas.AddChild(overlay);
    }

    /// <summary>
    /// 章与章之间可调用：先问要不要过自由活动日，选「先去下一章」则立刻继续，不改原流程。
    /// </summary>
    public static void OfferBetweenChapters(Control host, Action continueStory)
    {
        if (host == null)
        {
            continueStory?.Invoke();
            return;
        }
        var tree = host.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
        {
            continueStory?.Invoke();
            return;
        }
        var existing = tree.Root.GetNodeOrNull("FreeDayGapLayer");
        if (existing != null)
        {
            tree.Root.RemoveChild(existing);
            existing.Free();
        }

        var canvas = new CanvasLayer { Name = "FreeDayGapLayer", Layer = 86 };
        tree.Root.AddChild(canvas);
        var layer = new Control { MouseFilter = MouseFilterEnum.Stop };
        layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        canvas.AddChild(layer);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.55f }, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        layer.AddChild(dim);

        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        card.AddThemeStyleboxOverride("panel", PaperUi.TravelNote(18));
        card.AnchorLeft = 0.5f;
        card.AnchorRight = 0.5f;
        card.AnchorTop = 0.5f;
        card.AnchorBottom = 0.5f;
        card.OffsetLeft = -420;
        card.OffsetRight = 420;
        card.OffsetTop = -240;
        card.OffsetBottom = 240;
        layer.AddChild(card);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 14);
        card.AddChild(col);

        var title = new Label { Text = "章与章之间 · 自由活动日", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(30));
        title.AddThemeColorOverride("font_color", PaperUi.Ink);
        col.AddChild(title);

        var body = new Label
        {
            Text = "这一章合上以后，还有一整天可以自己过。你可以上街走走，也可以直接翻到下一页。主菜单「生活」里的自由活动日还在。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        body.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(20));
        body.AddThemeColorOverride("font_color", PaperUi.InkSoft);
        col.AddChild(body);

        var play = new Button { Text = "过一天自由日程", CustomMinimumSize = new Vector2(0, 52) };
        PaperUi.StylePrimaryButton(play, 20);
        play.Pressed += () =>
        {
            canvas.QueueFree();
            Show(host, continueStory);
        };
        col.AddChild(play);

        var skip = new Button { Text = "直接进入下一章", CustomMinimumSize = new Vector2(0, 52) };
        PaperUi.StyleGhostButton(skip, 20);
        skip.Pressed += () =>
        {
            canvas.QueueFree();
            continueStory?.Invoke();
        };
        col.AddChild(skip);
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        CityFreeDayState.EnsureInited();
        BuildUi();
        RefreshAll();
        if (CityFreeDayState.AwaitingDiary)
            ShowDiary();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        bool esc = @event.IsActionPressed("ui_cancel")
            || (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape);
        if (!esc)
            return;
        GetViewport().SetInputAsHandled();
        if (EmotionalMoments.IsOpen())
            return;
        if (eventLayer != null)
        {
            CloseEventCard();
            return;
        }
        if (coupleLayer != null)
        {
            CloseCouplePanel();
            return;
        }
        if (diaryLayer != null)
            return;
        CloseOverlay();
    }

    public void DebugReset()
    {
        CityFreeDayState.Reset();
        DelayedEchoes.Reset();
        LifeLedgerData.Reset();
        var momentLayer = GetTree()?.Root?.GetNodeOrNull(EmotionalMoments.LayerName);
        momentLayer?.QueueFree();
        CloseEventCard();
        if (diaryLayer != null)
        {
            diaryLayer.QueueFree();
            diaryLayer = null;
        }
        CloseCouplePanel();
        RefreshAll();
    }

    public void DebugSetSlot(string slotId)
    {
        CityFreeDayState.DebugSetSlot(slotId);
        RefreshAll();
    }

    public void DebugDismissCard()
    {
        CloseEventCard();
        RefreshAll();
    }

    public void DebugOpenLocation(string locationId)
    {
        OpenLocation(locationId);
    }

    public void DebugChooseFirstAvailable()
    {
        if (openLoc == null || openEvent?.Choices == null)
            return;
        for (int i = 0; i < openEvent.Choices.Count; i++)
        {
            if (CityFreeDayState.ChoiceAvailable(openEvent.Choices[i], openLoc, out _))
            {
                ResolveChoice(i);
                return;
            }
        }
    }

    public void DebugShowDiary()
    {
        CityFreeDayState.DebugFinishDay();
        RefreshAll();
        ShowDiary();
    }

    public void DebugOpenCouplePanel() => ShowCouplePanel();
    public void DebugSkipMinigames() => skipMinigames = true;
    public void DebugAllowMoments() => skipMinigames = false;
    public void DebugShowDilemma()
    {
        lastResult = null;
        lastFollowUp = "";
        lastLivingCue = "";
        ShowDilemmaCard();
    }
    public bool DebugHasDilemma() => openDilemma != null && eventLayer != null && IsInstanceValid(eventLayer);
    public string DebugPendingDilemma() => CityFreeDayState.PendingDilemma()?.Id ?? "";
    public string DebugLivingCue() => lastLivingCue;
    public string DebugFollowUp() => lastFollowUp;
    public string DebugBio() => DelayedEchoes.CurrentBio();
    public void DebugGift(string itemId)
    {
        CityFreeDayState.BuyItem(itemId);
        CityFreeDayState.GiftItem(itemId);
        RefreshAll();
    }
    public void DebugBeginNextDay()
    {
        CityFreeDayState.DebugFinishDay();
        CityFreeDayState.BeginNextDay();
        RefreshAll();
    }
    public void DebugOpenMoment(string kind)
    {
        var moment = kind switch
        {
            "umbrella" => EmotionalMoments.Kind.Umbrella,
            "rewrite" => EmotionalMoments.Kind.Rewrite,
            _ => EmotionalMoments.Kind.Reconcile,
        };
        EmotionalMoments.Show(this, moment, _ => { });
    }
    public void DebugResolveDilemma(bool right)
    {
        var dilemma = CityFreeDayState.PendingDilemma();
        if (dilemma == null)
            return;
        ResolveDilemma(right);
    }
    public void DebugForceFinishMoment()
    {
        var tree = GetTree();
        var layer = tree?.Root?.GetNodeOrNull(EmotionalMoments.LayerName);
        var game = layer?.GetChildOrNull<EmotionalMoments>(0);
        game?.DebugAutoComplete();
        if (layer != null && GodotObject.IsInstanceValid(layer))
            layer.QueueFree();
    }
    public void DebugOpenShop() => CityShopInventoryPanel.Show(this, RefreshAll);
    public void DebugBarGig()
    {
        CityFreeDayState.DebugSetSlot("evening");
        var loc = CityFreeDayData.Location("bar");
        CityFreeDayData.EventDef ev = null;
        foreach (var item in loc.Events)
            if (item.Id == "bar_sing")
                ev = item;
        if (ev?.Choices == null || ev.Choices.Count == 0)
            return;
        CityFreeDayState.QueueMiniResult(FreeDayMiniResult.Bar(8, 7, 8, false));
        CityFreeDayState.ApplyChoice(loc, ev, ev.Choices[0]);
        RefreshAll();
    }

    public void DebugOpenBarRhythm() => BarRhythmMiniGame.Show(this, _ => { }, qaAutoHit: true);
    public void DebugOpenRide() => RiversideRideMiniGame.Show(this, true, _ => { }, qaCruise: true);
    public void DebugOpenBookstoreSearch() => BookstoreSearchMiniGame.Show(this, _ => { });

    public void DebugSetRomance(int spark, int trust, int chemistry, int stage)
    {
        CityFreeDayState.DebugSetRomance(spark, trust, chemistry, stage);
        RefreshAll();
    }

    public void DebugAddMilestone(string id)
    {
        CityFreeDayState.DebugAddMilestone(id);
        RefreshAll();
    }

    public bool DebugHasEventCard() => eventLayer != null && IsInstanceValid(eventLayer);
    public bool DebugHasDiary() => diaryLayer != null && IsInstanceValid(diaryLayer);
    public bool DebugHasCouplePanel() => coupleLayer != null && IsInstanceValid(coupleLayer);
    public string DebugSlot() => CityFreeDayState.Slot;
    public int DebugStage() => CityFreeDayState.Stage;
    public int DebugSpark() => CityFreeDayState.Spark;
    public int DebugTrust() => CityFreeDayState.Trust;
    public int DebugChemistry() => CityFreeDayState.Chemistry;
    public int DebugCalendarCount() => CityFreeDayState.Calendar.Count;
    public string DebugPickedEvent(string locationId)
    {
        var loc = CityFreeDayData.Location(locationId);
        return CityFreeDayState.PickEvent(loc)?.Id ?? "";
    }

    private void BuildUi()
    {
        var paper = new ColorRect
        {
            Color = new Color(0.90f, 0.84f, 0.72f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        paper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(paper);

        slotTint = new ColorRect
        {
            Color = new Color(1f, 0.96f, 0.86f, 0.10f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        slotTint.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(slotTint);

        var hud = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        hud.AddThemeStyleboxOverride("panel", PaperUi.Panel(PaperUi.Paper, 14, 1, 8));
        hud.SetAnchorsPreset(LayoutPreset.TopWide);
        hud.OffsetLeft = 36;
        hud.OffsetRight = -36;
        hud.OffsetTop = 18;
        hud.OffsetBottom = 108;
        AddChild(hud);

        var hudRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        hudRow.AddThemeConstantOverride("separation", 16);
        hud.AddChild(hudRow);

        dayLabel = MakeHudLabel(26);
        hudRow.AddChild(dayLabel);

        slotPill = MakeHudLabel(22);
        var pillWrap = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        pillWrap.AddThemeStyleboxOverride("panel", PaperUi.ButtonFill(new Color(0.93f, 0.80f, 0.52f, 0.95f), 2));
        pillWrap.AddChild(slotPill);
        hudRow.AddChild(pillWrap);

        hudRow.AddChild(MakeHudLabel(18, "　"));
        moneyLabel = MakeHudLabel(20);
        energyLabel = MakeHudLabel(20);
        singingLabel = MakeHudLabel(20);
        moodLabel = MakeHudLabel(20);
        hudRow.AddChild(moneyLabel);
        hudRow.AddChild(energyLabel);
        hudRow.AddChild(singingLabel);
        hudRow.AddChild(moodLabel);

        romanceBtn = new Button { CustomMinimumSize = new Vector2(210, 44) };
        PaperUi.StylePrimaryButton(romanceBtn, 18);
        romanceBtn.Pressed += ShowCouplePanel;
        hudRow.AddChild(romanceBtn);

        var shopBtn = new Button { Text = "随身小包", CustomMinimumSize = new Vector2(140, 44) };
        PaperUi.StyleGhostButton(shopBtn, 16);
        shopBtn.Pressed += () => CityShopInventoryPanel.Show(this, RefreshAll);
        hudRow.AddChild(shopBtn);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        hudRow.AddChild(spacer);

        var close = new Button { Text = "返回", CustomMinimumSize = new Vector2(120, 44) };
        PaperUi.StyleGhostButton(close, 20);
        close.Pressed += CloseOverlay;
        hudRow.AddChild(close);

        mapCanvas = new CityMapCanvas { MouseFilter = MouseFilterEnum.Stop };
        mapCanvas.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        mapCanvas.OffsetLeft = 36;
        mapCanvas.OffsetRight = -36;
        mapCanvas.OffsetTop = 124;
        mapCanvas.OffsetBottom = -28;
        AddChild(mapCanvas);
        mapCanvas.Resized += RelayoutPins;
        BuildPins();
    }

    private static Label MakeHudLabel(int size, string text = "")
    {
        var label = new Label
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        label.AddThemeColorOverride("font_color", PaperUi.Ink);
        return label;
    }

    private void BuildPins()
    {
        foreach (var btn in pinButtons)
            btn.QueueFree();
        pinButtons.Clear();

        foreach (var loc in CityFreeDayData.World.Locations)
        {
            var captured = loc;
            var pin = new Button
            {
                Name = "Pin_" + loc.Id,
                Text = loc.ShortName,
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(148, 58),
            };
            pin.Pressed += () => OpenLocation(captured.Id);
            mapCanvas.AddChild(pin);
            pinButtons.Add(pin);
        }
        RelayoutPins();
    }

    private void RelayoutPins()
    {
        if (mapCanvas == null)
            return;
        var locs = CityFreeDayData.World.Locations;
        for (int i = 0; i < pinButtons.Count && i < locs.Count; i++)
        {
            var loc = locs[i];
            var pin = pinButtons[i];
            float x = loc.PinX * mapCanvas.Size.X;
            float y = loc.PinY * mapCanvas.Size.Y;
            pin.Position = new Vector2(x - pin.CustomMinimumSize.X * 0.5f, y - 18);
            pin.Size = pin.CustomMinimumSize;
        }
    }

    private void RefreshAll()
    {
        CityFreeDayState.EnsureInited();
        dayLabel.Text = $"第 {CityFreeDayState.Day} 天";
        var slot = CityFreeDayData.Slot(CityFreeDayState.Slot);
        slotPill.Text = $"  {slot.Name} · {slot.Hint}  ";
        moneyLabel.Text = $"零花钱 ¥{CityFreeDayState.Money}";
        energyLabel.Text = $"精力 {CityFreeDayState.Energy}";
        singingLabel.Text = $"唱功 {CityFreeDayState.Singing}";
        moodLabel.Text = $"心境 {CityFreeDayState.Mood}";
        if (romanceBtn != null)
            romanceBtn.Text = CityFreeDayState.StageLabel;
        slotTint.Color = CityFreeDayState.Slot switch
        {
            "afternoon" => new Color(0.98f, 0.86f, 0.52f, 0.12f),
            "evening" => new Color(0.92f, 0.62f, 0.28f, 0.16f),
            "night" => new Color(0.28f, 0.22f, 0.18f, 0.22f),
            _ => new Color(1f, 0.96f, 0.82f, 0.08f),
        };
        mapCanvas.CurrentSlot = CityFreeDayState.Slot;
        mapCanvas.QueueRedraw();

        var locs = CityFreeDayData.World.Locations;
        for (int i = 0; i < pinButtons.Count && i < locs.Count; i++)
            StylePin(pinButtons[i], locs[i]);
        RelayoutPins();
    }

    private void StylePin(Button pin, CityFreeDayData.LocationDef loc)
    {
        bool open = CityFreeDayState.LocationOpen(loc);
        string badge = CityFreeDayState.NpcBadge(loc);
        bool milestone = open && CityFreeDayState.HasOpenMilestone(loc);
        pin.Text = milestone
            ? $"{loc.ShortName}\n里程碑"
            : string.IsNullOrEmpty(badge) ? loc.ShortName : $"{loc.ShortName}\n{badge}";
        pin.Disabled = false;
        var fill = !open
            ? new Color(0.82f, 0.78f, 0.70f, 0.88f)
            : milestone
                ? new Color(0.98f, 0.74f, 0.32f, 0.98f)
                : string.IsNullOrEmpty(badge)
                    ? new Color(0.96f, 0.90f, 0.76f, 0.96f)
                    : new Color(0.96f, 0.78f, 0.42f, 0.98f);
        PaperUi.StyleCardButton(pin, fill, selected: open && (milestone || !string.IsNullOrEmpty(badge)));
        pin.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(16));
        pin.Modulate = open ? Colors.White : new Color(1, 1, 1, 0.72f);
        pin.TooltipText = open ? loc.Name : (string.IsNullOrEmpty(loc.ClosedHint) ? "现在没开门" : loc.ClosedHint);
    }

    private void OpenLocation(string locationId)
    {
        if (CityFreeDayState.AwaitingDiary)
        {
            ShowDiary();
            return;
        }
        var loc = CityFreeDayData.Location(locationId);
        if (loc == null)
            return;
        if (!CityFreeDayState.LocationOpen(loc))
        {
            DialogueManager.Instance?.ShowMetaToast(loc.ShortName, string.IsNullOrEmpty(loc.ClosedHint) ? "这里现在没开门。" : loc.ClosedHint);
            return;
        }
        if (!skipMinigames && CityFreeDayState.PendingDilemma() != null)
        {
            ShowDilemmaCard();
            return;
        }
        var ev = CityFreeDayState.PickEvent(loc);
        if (ev == null)
        {
            DialogueManager.Instance?.ShowMetaToast(loc.ShortName, "这会儿没有能做的事。");
            return;
        }
        openLoc = loc;
        openEvent = ev;
        lastResult = null;
        lastLivingCue = "";
        lastFollowUp = "";
        if (loc.Id == "bookstore" && !skipMinigames)
        {
            BookstoreSearchMiniGame.Show(this, mini =>
            {
                CityFreeDayState.QueueMiniResult(mini);
                ShowEventCard();
            });
            return;
        }
        ShowEventCard();
    }

    private void ShowEventCard()
    {
        CloseEventCard(clearSelection: false);
        eventLayer = new Control { Name = "EventCardLayer", MouseFilter = MouseFilterEnum.Stop };
        eventLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(eventLayer);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.55f }, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        eventLayer.AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
                CloseEventCard();
        };

        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        card.AddThemeStyleboxOverride("panel", PaperUi.TravelNote(16));
        card.AnchorLeft = 0.5f;
        card.AnchorRight = 0.5f;
        card.AnchorTop = 0.5f;
        card.AnchorBottom = 0.5f;
        card.OffsetLeft = -420;
        card.OffsetRight = 420;
        card.OffsetTop = -310;
        card.OffsetBottom = 310;
        eventLayer.AddChild(card);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 10);
        card.AddChild(col);

        col.AddChild(MakeCardLabel(openLoc.Name, 28, PaperUi.Ink, true));
        string npc = CityFreeDayState.NpcAt(openLoc);
        string npcLine = string.IsNullOrEmpty(npc) ? "这会儿没有熟人停在这儿。" : $"此刻：{CityFreeDayState.NpcBadge(openLoc)}";
        col.AddChild(MakeCardLabel(npcLine, 18, string.IsNullOrEmpty(npc) ? PaperUi.Muted : PaperUi.Accent, false));
        col.AddChild(MakeCardLabel(CityFreeDayData.SceneOf(openLoc, CityFreeDayState.Slot), 20, PaperUi.InkSoft, false));
        if (openEvent.Kind == "milestone")
            col.AddChild(MakeCardLabel("里程碑 · " + CityFreeDayState.StageLabel, 18, PaperUi.Accent, true));
        else if (openEvent.Kind == "friction")
            col.AddChild(MakeCardLabel("磨合 · 这句话会改信任", 18, PaperUi.Accent, true));
        else if (openEvent.Kind == "date")
            col.AddChild(MakeCardLabel("约会", 18, PaperUi.Accent, true));
        col.AddChild(MakeCardLabel(openEvent.Title, 24, PaperUi.Ink, true));
        col.AddChild(MakeCardLabel(openEvent.Blurb, 18, PaperUi.Muted, false));
        string echo = DelayedEchoes.DateEchoLine(openLoc.Id, CityFreeDayState.Slot);
        if (!string.IsNullOrEmpty(echo) && openEvent.Kind is "date" or "milestone" or "friction")
            col.AddChild(MakeCardLabel(echo, 18, PaperUi.Accent, false));

        if (lastResult == null)
        {
            for (int i = 0; i < openEvent.Choices.Count; i++)
            {
                int idx = i;
                var choice = openEvent.Choices[i];
                bool ok = CityFreeDayState.ChoiceAvailable(choice, openLoc, out string reason);
                var btn = new Button
                {
                    Text = ok ? $"{choice.Text}    {choice.Hint}" : $"{choice.Text}    {reason}",
                    Disabled = !ok,
                    CustomMinimumSize = new Vector2(0, 52),
                    Alignment = HorizontalAlignment.Left,
                };
                PaperUi.StyleDrawerRow(btn, 20, ok);
                if (ok)
                    btn.Pressed += () => ResolveChoice(idx);
                col.AddChild(btn);
            }
            if (openLoc.Id is "bookstore" or "campus" or "chuanyu")
            {
                var shop = new Button { Text = "随身小包 / 买点东西" };
                PaperUi.StyleGhostButton(shop, 18);
                shop.Pressed += () => CityShopInventoryPanel.Show(this, RefreshAll);
                col.AddChild(shop);
            }
            var back = new Button { Text = "先回地图" };
            PaperUi.StyleGhostButton(back, 18);
            back.Pressed += () => CloseEventCard();
            col.AddChild(back);
        }
        else
        {
            col.AddChild(MakeCardLabel(lastResult.ResultText, 20, PaperUi.Ink, false));
            col.AddChild(MakeCardLabel(string.IsNullOrEmpty(lastLivingCue) ? DelayedEchoes.LivingCue(lastResult) : lastLivingCue, 18, PaperUi.Accent, false));
            if (!string.IsNullOrEmpty(lastFollowUp))
                col.AddChild(MakeCardLabel("后来收到：" + lastFollowUp, 17, PaperUi.InkSoft, false));
            if (lastResult.StageUp)
                col.AddChild(MakeCardLabel($"关系进到 {CityFreeDayState.StageLabel}", 18, PaperUi.Accent, false));
            if (!string.IsNullOrEmpty(lastResult.Memory))
                col.AddChild(MakeCardLabel("记下：" + lastResult.Memory, 17, PaperUi.Muted, false));
            var next = new Button { Text = lastResult.DayFinished ? "看今日手账" : "回到地图" };
            PaperUi.StylePrimaryButton(next, 20);
            next.Pressed += () =>
            {
                bool finished = lastResult.DayFinished;
                CloseEventCard();
                RefreshAll();
                if (finished)
                    ShowDiary();
            };
            col.AddChild(next);
        }
    }

    private static Label MakeCardLabel(string text, int size, Color color, bool center)
    {
        var label = new Label
        {
            Text = text ?? "",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(860, 0),
        };
        label.AddThemeFontSizeOverride("font_size", GameSettings.ScaledFont(size));
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private void ResolveChoice(int index)
    {
        if (openLoc == null || openEvent?.Choices == null || index < 0 || index >= openEvent.Choices.Count)
            return;
        var choice = openEvent.Choices[index];
        if (!CityFreeDayState.ChoiceAvailable(choice, openLoc, out string reason))
        {
            DialogueManager.Instance?.ShowMetaToast("还不能这样做", reason);
            return;
        }

        void FinishChoice(FreeDayMiniResult mini)
        {
            if (mini != null)
                CityFreeDayState.QueueMiniResult(mini);
            lastResult = CityFreeDayState.ApplyChoice(openLoc, openEvent, choice);
            if (!lastResult.Ok)
            {
                DialogueManager.Instance?.ShowMetaToast("还不能这样做", lastResult.Message);
                lastResult = null;
                return;
            }
            lastLivingCue = DelayedEchoes.LivingCue(lastResult);
            ShowEventCard();
            RefreshAll();
        }

        string moment = !string.IsNullOrEmpty(choice.Moment) ? choice.Moment : openEvent.Moment;
        if (!skipMinigames && !string.IsNullOrEmpty(moment))
        {
            EmotionalMoments.Show(this, ParseMoment(moment), _ => FinishChoice(null));
            return;
        }

        if (!skipMinigames && openEvent.Id == "bar_sing")
        {
            BarRhythmMiniGame.Show(this, FinishChoice);
            return;
        }
        if (!skipMinigames && openEvent.Id is "river_ride" or "river_date_ride")
        {
            bool withHer = openEvent.Id == "river_date_ride" || CityFreeDayState.NpcAt(openLoc) == "江晚萤";
            RiversideRideMiniGame.Show(this, withHer, FinishChoice);
            return;
        }
        FinishChoice(null);
    }

    private static string FormatDelta(CityFreeDayState.ActionResult r)
    {
        var parts = new List<string>();
        AddDelta(parts, "零花钱", r.Money, "¥");
        AddDelta(parts, "精力", r.Energy, "");
        AddDelta(parts, "唱功", r.Singing, "");
        AddDelta(parts, "心境", r.Mood, "");
        AddDelta(parts, "陪伴", r.Bond, "");
        AddDelta(parts, "心动", r.Spark, "");
        AddDelta(parts, "信任", r.Trust, "");
        AddDelta(parts, "默契", r.Chemistry, "");
        return parts.Count == 0 ? "这一段没有改账。" : string.Join("   ", parts);
    }

    private static void AddDelta(List<string> parts, string name, int value, string prefix)
    {
        if (value == 0)
            return;
        string sign = value > 0 ? "+" : "";
        parts.Add($"{name} {prefix}{sign}{value}");
    }

    private void CloseEventCard(bool clearSelection = true)
    {
        if (eventLayer != null)
        {
            eventLayer.QueueFree();
            eventLayer = null;
        }
        if (!clearSelection)
            return;
        CityFreeDayState.ClearPendingMini();
        openLoc = null;
        openEvent = null;
        lastResult = null;
        openDilemma = null;
        lastLivingCue = "";
        lastFollowUp = "";
    }

    private static EmotionalMoments.Kind ParseMoment(string moment) => moment switch
    {
        "umbrella" => EmotionalMoments.Kind.Umbrella,
        "rewrite" => EmotionalMoments.Kind.Rewrite,
        _ => EmotionalMoments.Kind.Reconcile,
    };

    private void ShowDilemmaCard()
    {
        var dilemma = CityFreeDayState.PendingDilemma();
        if (dilemma == null)
            return;
        CloseEventCard(clearSelection: false);
        openDilemma = dilemma;
        lastResult = null;
        eventLayer = new Control { Name = "DilemmaCardLayer", MouseFilter = MouseFilterEnum.Stop };
        eventLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(eventLayer);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.55f }, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        eventLayer.AddChild(dim);

        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        card.AddThemeStyleboxOverride("panel", PaperUi.TravelNote(16));
        card.AnchorLeft = 0.5f;
        card.AnchorRight = 0.5f;
        card.AnchorTop = 0.5f;
        card.AnchorBottom = 0.5f;
        card.OffsetLeft = -460;
        card.OffsetRight = 460;
        card.OffsetTop = -320;
        card.OffsetBottom = 320;
        eventLayer.AddChild(card);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 10);
        card.AddChild(col);
        col.AddChild(MakeCardLabel("不可兼得的两难时刻", 18, PaperUi.Accent, true));
        col.AddChild(MakeCardLabel(dilemma.Title, 28, PaperUi.Ink, true));
        col.AddChild(MakeCardLabel(dilemma.Blurb, 18, PaperUi.InkSoft, false));

        if (lastResult == null)
        {
            var left = new Button { Text = dilemma.Left.Text + "\n" + dilemma.Left.Hint, CustomMinimumSize = new Vector2(0, 72), Alignment = HorizontalAlignment.Left };
            PaperUi.StyleDrawerRow(left, 20, true);
            left.Pressed += () => ResolveDilemma(false);
            col.AddChild(left);
            var right = new Button { Text = dilemma.Right.Text + "\n" + dilemma.Right.Hint, CustomMinimumSize = new Vector2(0, 72), Alignment = HorizontalAlignment.Left };
            PaperUi.StyleDrawerRow(right, 20, true);
            right.Pressed += () => ResolveDilemma(true);
            col.AddChild(right);
            var back = new Button { Text = "先回地图" };
            PaperUi.StyleGhostButton(back, 18);
            back.Pressed += () => CloseEventCard();
            col.AddChild(back);
        }
        else
        {
            col.AddChild(MakeCardLabel(lastResult.ResultText, 20, PaperUi.Ink, false));
            col.AddChild(MakeCardLabel(lastLivingCue, 18, PaperUi.Accent, false));
            if (!string.IsNullOrEmpty(lastFollowUp))
                col.AddChild(MakeCardLabel("后来收到：" + lastFollowUp, 17, PaperUi.InkSoft, false));
            var next = new Button { Text = lastResult.DayFinished ? "看今日手账" : "回到地图" };
            PaperUi.StylePrimaryButton(next, 20);
            next.Pressed += () =>
            {
                bool finished = lastResult.DayFinished;
                CloseEventCard();
                RefreshAll();
                if (finished)
                    ShowDiary();
            };
            col.AddChild(next);
        }
    }

    private void ResolveDilemma(bool right)
    {
        var dilemma = openDilemma ?? CityFreeDayState.PendingDilemma();
        if (dilemma == null)
            return;
        var side = right ? dilemma.Right : dilemma.Left;
        var other = right ? dilemma.Left : dilemma.Right;

        void Finish()
        {
            lastResult = CityFreeDayState.ApplyDilemma(dilemma, side, other);
            lastLivingCue = DelayedEchoes.LivingCue(lastResult);
            lastFollowUp = DelayedEchoes.LastFollowUp;
            openDilemma = dilemma;
            ShowDilemmaCard();
            RefreshAll();
        }

        if (!skipMinigames && !string.IsNullOrEmpty(side.Moment))
        {
            EmotionalMoments.Show(this, ParseMoment(side.Moment), _ => Finish());
            return;
        }
        Finish();
    }

    private void ShowDiary()
    {
        if (diaryLayer != null)
            diaryLayer.QueueFree();
        diaryLayer = new Control { Name = "DiaryLayer", MouseFilter = MouseFilterEnum.Stop };
        diaryLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(diaryLayer);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.62f }, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        diaryLayer.AddChild(dim);

        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        card.AddThemeStyleboxOverride("panel", PaperUi.TravelNote(18));
        card.AnchorLeft = 0.5f;
        card.AnchorRight = 0.5f;
        card.AnchorTop = 0.5f;
        card.AnchorBottom = 0.5f;
        card.OffsetLeft = -460;
        card.OffsetRight = 460;
        card.OffsetTop = -380;
        card.OffsetBottom = 380;
        diaryLayer.AddChild(card);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 10);
        card.AddChild(col);

        var summary = CityFreeDayState.CurrentDaySummary();
        col.AddChild(MakeCardLabel("今日手账小结", 32, PaperUi.Ink, true));
        col.AddChild(MakeCardLabel($"第 {CityFreeDayState.Day} 天 · 马鞍山这一页", 18, PaperUi.Muted, true));

        foreach (var slotId in new[] { "morning", "afternoon", "evening", "night" })
        {
            CityFreeDayState.SlotLog found = null;
            foreach (var log in summary.Slots)
                if (log.Slot == slotId)
                    found = log;
            string slotName = CityFreeDayData.Slot(slotId).Name;
            string line = found == null
                ? $"{slotName}　这一段空着"
                : $"{slotName}　{found.LocationName} · {found.ChoiceText}\n{found.Result}";
            col.AddChild(MakeCardLabel(line, 18, PaperUi.InkSoft, false));
        }

        col.AddChild(MakeCardLabel(
            $"今日合计　零花钱 {Signed(summary.MoneyDelta, "¥")}　精力 {Signed(summary.EnergyDelta)}　唱功 {Signed(summary.SingingDelta)}　心境 {Signed(summary.MoodDelta)}　陪伴 {Signed(summary.BondDelta)}",
            18, PaperUi.Accent, false));

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 16);
        col.AddChild(row);

        var nextDay = new Button { Text = "进入下一天", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        PaperUi.StylePrimaryButton(nextDay, 20);
        nextDay.Pressed += () =>
        {
            CityFreeDayState.BeginNextDay();
            diaryLayer.QueueFree();
            diaryLayer = null;
            RefreshAll();
        };
        row.AddChild(nextDay);

        var back = new Button { Text = "返回主菜单/主线", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        PaperUi.StyleGhostButton(back, 20);
        back.Pressed += CloseOverlay;
        row.AddChild(back);
    }

    private static string Signed(int value, string prefix = "")
    {
        if (value > 0)
            return $"{prefix}+{value}";
        return $"{prefix}{value}";
    }

    private void ShowCouplePanel()
    {
        CloseCouplePanel();
        coupleLayer = new Control { Name = "CoupleLayer", MouseFilter = MouseFilterEnum.Stop };
        coupleLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(coupleLayer);

        var dim = new ColorRect { Color = PaperUi.Dim with { A = 0.58f }, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        coupleLayer.AddChild(dim);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed)
                CloseCouplePanel();
        };

        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, ClipContents = true };
        card.AddThemeStyleboxOverride("panel", PaperUi.TravelNote(18));
        card.AnchorLeft = 0.5f;
        card.AnchorRight = 0.5f;
        card.AnchorTop = 0.5f;
        card.AnchorBottom = 0.5f;
        card.OffsetLeft = -500;
        card.OffsetRight = 500;
        card.OffsetTop = -400;
        card.OffsetBottom = 400;
        coupleLayer.AddChild(card);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        card.AddChild(col);

        col.AddChild(MakeCardLabel("恋爱纪念日历", 30, PaperUi.Ink, true));
        col.AddChild(MakeCardLabel(CityFreeDayState.StageLabel, 20, PaperUi.Accent, true));

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(920, 560),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Stop,
        };
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        col.AddChild(scroll);
        var list = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(900, 0),
        };
        list.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(list);

        list.AddChild(MakeRomanceBar("心动", CityFreeDayState.Spark, new Color(0.86f, 0.46f, 0.42f)));
        list.AddChild(MakeRomanceBar("信任", CityFreeDayState.Trust, new Color(0.52f, 0.64f, 0.48f)));
        list.AddChild(MakeRomanceBar("默契", CityFreeDayState.Chemistry, new Color(0.78f, 0.58f, 0.32f)));
        list.AddChild(MakeCardLabel(CityFreeDayState.NextStageHint(), 16, PaperUi.Muted, false));
        list.AddChild(MakeCardLabel("被她悄悄记住的小事", 20, PaperUi.Ink, false));
        list.AddChild(MakeCardLabel("她此刻的签名：" + DelayedEchoes.CurrentBio(), 17, PaperUi.Accent, false));
        if (!string.IsNullOrEmpty(DelayedEchoes.LastLivingCue))
            list.AddChild(MakeCardLabel(DelayedEchoes.LastLivingCue, 16, PaperUi.InkSoft, false));
        foreach (var line in DelayedEchoes.RememberedLines())
            list.AddChild(MakeCardLabel("· " + line, 16, PaperUi.InkSoft, false));

        if (CityFreeDayState.Calendar.Count == 0)
            list.AddChild(MakeCardLabel("日历还空着。去赴一场约会，或把一次别扭说开。", 17, PaperUi.Muted, false));
        else
        {
            foreach (var entry in CityFreeDayState.Calendar)
            {
                string kind = entry.Kind switch
                {
                    "milestone" => "里程碑",
                    "friction" => "磨合",
                    "date" => "约会",
                    "dilemma" => "两难",
                    "gift" => "心意",
                    _ => "记下",
                };
                var entryLabel = MakeCardLabel($"第 {entry.Day} 天 · {entry.SlotName} · {kind}\n{entry.Title}\n{entry.Detail}", 16, PaperUi.InkSoft, false);
                entryLabel.CustomMinimumSize = new Vector2(860, 108);
                list.AddChild(entryLabel);
            }
        }

        var close = new Button { Text = "合上日历" };
        PaperUi.StyleGhostButton(close, 18);
        close.Pressed += CloseCouplePanel;
        col.AddChild(close);
    }

    private static Control MakeRomanceBar(string name, int value, Color fill)
    {
        var wrap = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        wrap.AddThemeConstantOverride("separation", 2);
        wrap.AddChild(MakeCardLabel($"{name}  {value}", 16, PaperUi.Ink, false));
        var track = new ColorRect
        {
            Color = new Color(0.88f, 0.82f, 0.70f),
            CustomMinimumSize = new Vector2(0, 12),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        wrap.AddChild(track);
        var bar = new ColorRect
        {
            Color = fill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        bar.SetAnchorsPreset(LayoutPreset.LeftWide);
        bar.AnchorRight = Mathf.Clamp(value / 100f, 0.02f, 1f);
        bar.OffsetRight = 0;
        track.AddChild(bar);
        return wrap;
    }

    private void CloseCouplePanel()
    {
        if (coupleLayer == null)
            return;
        coupleLayer.QueueFree();
        coupleLayer = null;
    }

    private void CloseOverlay()
    {
        GameManager.Instance?.SaveGame();
        var cb = onClosed;
        GetParent()?.QueueFree();
        cb?.Invoke();
    }
}

/// <summary>程序绘制的马鞍山 + 秀山校区手绘地图，不依赖外部贴图。</summary>
public partial class CityMapCanvas : Control
{
    public string CurrentSlot { get; set; } = "morning";

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        Resized += QueueRedraw;
    }

    public override void _Draw()
    {
        float w = Size.X;
        float h = Size.Y;
        if (w < 8 || h < 8)
            return;

        DrawPaper(w, h);
        DrawYangtze(w, h);
        DrawCampusLand(w, h);
        DrawGreenery(w, h);
        DrawCampusStream(w, h);
        DrawRoads(w, h);
        DrawLandmarks(w, h);
        DrawTownEdge(w, h);
        DrawCompassAndStamp(w, h);
        DrawEdgeNotes(w, h);
        DrawSlotWash(w, h);
    }

    private void DrawPaper(float w, float h)
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.93f, 0.87f, 0.74f));
        DrawRect(new Rect2(10, 10, w - 20, h - 20), new Color(0.95f, 0.90f, 0.78f));
        var rng = new Random(17);
        for (int i = 0; i < 220; i++)
        {
            float x = (float)rng.NextDouble() * w;
            float y = (float)rng.NextDouble() * h;
            float a = 0.04f + (float)rng.NextDouble() * 0.06f;
            DrawCircle(new Vector2(x, y), 1.1f + (float)rng.NextDouble() * 1.6f, new Color(0.55f, 0.40f, 0.24f, a));
        }
        DrawRect(new Rect2(8, 8, w - 16, h - 16), new Color(0.42f, 0.30f, 0.18f, 0.35f), false, 2f);
    }

    private void DrawYangtze(float w, float h)
    {
        var water = new Color(0.62f, 0.70f, 0.68f, 0.55f);
        var ink = new Color(0.32f, 0.38f, 0.36f, 0.70f);
        var bank = new Vector2[]
        {
            P(w, h, 0.00f, 0.98f), P(w, h, 0.10f, 0.78f), P(w, h, 0.14f, 0.58f),
            P(w, h, 0.16f, 0.38f), P(w, h, 0.22f, 0.18f), P(w, h, 0.28f, 0.02f),
            P(w, h, 0.00f, 0.02f),
        };
        DrawColoredPolygon(bank, water);
        DrawPolyline(new Vector2[]
        {
            P(w, h, 0.02f, 0.96f), P(w, h, 0.11f, 0.76f), P(w, h, 0.15f, 0.56f),
            P(w, h, 0.17f, 0.36f), P(w, h, 0.23f, 0.16f), P(w, h, 0.27f, 0.04f),
        }, ink, 2.4f, true);

        var island = P(w, h, 0.09f, 0.50f);
        DrawColoredPolygon(Ellipse(island, w * 0.045f, h * 0.09f), new Color(0.78f, 0.74f, 0.58f, 0.92f));
        DrawPolyline(Ellipse(island, w * 0.045f, h * 0.09f), ink, 1.6f, true);
        LabelAt(P(w, h, 0.055f, 0.50f), "江心洲", 16, new Color(0.28f, 0.24f, 0.18f, 0.88f));
        LabelAt(P(w, h, 0.03f, 0.28f), "长江", 20, new Color(0.26f, 0.32f, 0.30f, 0.90f));
    }

    private void DrawCampusLand(float w, float h)
    {
        var campus = new Vector2[]
        {
            P(w, h, 0.26f, 0.18f), P(w, h, 0.78f, 0.16f), P(w, h, 0.82f, 0.34f),
            P(w, h, 0.80f, 0.70f), P(w, h, 0.30f, 0.74f), P(w, h, 0.24f, 0.48f),
        };
        DrawColoredPolygon(campus, new Color(0.90f, 0.84f, 0.68f, 0.55f));
        DrawPolyline(campus, new Color(0.40f, 0.28f, 0.16f, 0.45f), 1.8f, true);
        LabelAt(P(w, h, 0.50f, 0.20f), "秀山校区 · 东区", 18, PaperUi.InkSoft);
    }

    private void DrawGreenery(float w, float h)
    {
        DrawColoredPolygon(Ellipse(P(w, h, 0.30f, 0.24f), w * 0.07f, h * 0.06f), new Color(0.62f, 0.68f, 0.46f, 0.38f));
        LabelAt(P(w, h, 0.26f, 0.22f), "西北坡", 14, PaperUi.Muted);
        DrawColoredPolygon(Ellipse(P(w, h, 0.70f, 0.36f), w * 0.08f, h * 0.07f), new Color(0.58f, 0.66f, 0.42f, 0.42f));
        LabelAt(P(w, h, 0.66f, 0.33f), "秀山小桃园", 15, PaperUi.InkSoft);
        DrawArc(P(w, h, 0.36f, 0.62f), Math.Min(w, h) * 0.055f, 0, Mathf.Tau, 36, new Color(0.42f, 0.32f, 0.20f, 0.70f), 2.2f, true);
        DrawArc(P(w, h, 0.36f, 0.62f), Math.Min(w, h) * 0.038f, 0, Mathf.Tau, 28, new Color(0.50f, 0.40f, 0.26f, 0.45f), 1.4f, true);
    }

    private void DrawCampusStream(float w, float h)
    {
        var water = new Color(0.50f, 0.60f, 0.58f, 0.70f);
        DrawPolyline(new Vector2[]
        {
            P(w, h, 0.52f, 0.20f), P(w, h, 0.48f, 0.28f), P(w, h, 0.42f, 0.34f),
            P(w, h, 0.46f, 0.42f), P(w, h, 0.54f, 0.48f), P(w, h, 0.60f, 0.52f),
        }, water, 5.5f, true);
        DrawCircle(P(w, h, 0.72f, 0.56f), Math.Min(w, h) * 0.018f, new Color(0.52f, 0.62f, 0.60f, 0.55f));
    }

    private void DrawRoads(float w, float h)
    {
        var road = new Color(0.46f, 0.34f, 0.22f, 0.78f);
        DrawLine(P(w, h, 0.46f, 0.18f), P(w, h, 0.46f, 0.74f), road, 5.5f);
        LabelAt(P(w, h, 0.47f, 0.30f), "霍里山路", 14, PaperUi.InkSoft);
        DrawLine(P(w, h, 0.28f, 0.44f), P(w, h, 0.80f, 0.44f), road, 5.0f);
        LabelAt(P(w, h, 0.58f, 0.415f), "中环路 / 凤阳路", 14, PaperUi.InkSoft);
        DrawLine(P(w, h, 0.28f, 0.20f), P(w, h, 0.78f, 0.18f), road, 3.6f);
        LabelAt(P(w, h, 0.30f, 0.175f), "体育路", 13, PaperUi.Muted);
        DrawLine(P(w, h, 0.26f, 0.74f), P(w, h, 0.84f, 0.72f), road, 4.2f);
        LabelAt(P(w, h, 0.28f, 0.755f), "313 省道", 13, PaperUi.Muted);
        DrawRect(new Rect2(P(w, h, 0.445f, 0.725f), new Vector2(28, 16)), new Color(0.72f, 0.52f, 0.32f, 0.85f));
        LabelAt(P(w, h, 0.48f, 0.735f), "学校正大门", 13, PaperUi.Ink);
        DrawLine(P(w, h, 0.46f, 0.74f), P(w, h, 0.50f, 0.90f), new Color(0.50f, 0.38f, 0.24f, 0.55f), 3.0f);
        LabelAt(P(w, h, 0.50f, 0.80f), "公交去城里", 13, PaperUi.Muted);
        DrawLine(P(w, h, 0.78f, 0.30f), P(w, h, 0.90f, 0.18f), new Color(0.48f, 0.36f, 0.22f, 0.55f), 2.6f);
        LabelAt(P(w, h, 0.80f, 0.24f), "马鞍山东站 · 宁马线", 13, PaperUi.InkSoft);
    }

    private void DrawLandmarks(float w, float h)
    {
        DrawBuilding(P(w, h, 0.33f, 0.30f), 54, 28, "研究生公寓");
        DrawBuilding(P(w, h, 0.60f, 0.40f), 62, 30, "振华图书馆");
        DrawBuilding(P(w, h, 0.66f, 0.50f), 50, 24, "活动中心");
        DrawBuilding(P(w, h, 0.74f, 0.42f), 48, 24, "食堂生活区");
        LabelAt(P(w, h, 0.16f, 0.60f), "江边绿道", 14, PaperUi.InkSoft);
        LabelAt(P(w, h, 0.40f, 0.90f), "晚风驻唱", 14, PaperUi.InkSoft);
        LabelAt(P(w, h, 0.54f, 0.90f), "川渝人家", 14, PaperUi.InkSoft);
        LabelAt(P(w, h, 0.84f, 0.12f), "南京 · 玄武湖", 14, PaperUi.InkSoft);
    }

    private void DrawTownEdge(float w, float h)
    {
        DrawRect(new Rect2(P(w, h, 0.30f, 0.82f), new Vector2(w * 0.50f, h * 0.14f)), new Color(0.88f, 0.80f, 0.66f, 0.35f));
        LabelAt(P(w, h, 0.62f, 0.84f), "花山 / 雨山 · 城里", 14, PaperUi.Muted);
    }

    private void DrawCompassAndStamp(float w, float h)
    {
        var c = P(w, h, 0.93f, 0.90f);
        DrawCircle(c, 28, new Color(0.94f, 0.88f, 0.74f, 0.9f));
        DrawArc(c, 28, 0, Mathf.Tau, 28, PaperUi.InkSoft, 1.6f, true);
        DrawLine(c, c + new Vector2(0, -20), PaperUi.Accent, 2.2f);
        LabelAt(c + new Vector2(-8, -34), "北", 14, PaperUi.Ink);
        LabelAt(P(w, h, 0.04f, 0.94f), "手绘 · 暖墨", 14, PaperUi.Muted);
    }

    private void DrawEdgeNotes(float w, float h)
    {
        LabelAt(P(w, h, 0.02f, 0.08f), "← 长江 / 江心洲（西）", 15, new Color(0.28f, 0.32f, 0.30f, 0.88f));
        LabelAt(P(w, h, 0.78f, 0.96f), "石臼湖（东南）→", 15, PaperUi.Muted);
        LabelAt(P(w, h, 0.78f, 0.06f), "南京方向 ↗", 15, PaperUi.InkSoft);
    }

    private void DrawSlotWash(float w, float h)
    {
        Color wash = CurrentSlot switch
        {
            "afternoon" => new Color(0.96f, 0.82f, 0.42f, 0.07f),
            "evening" => new Color(0.86f, 0.52f, 0.22f, 0.08f),
            "night" => new Color(0.18f, 0.14f, 0.12f, 0.12f),
            _ => new Color(1f, 0.95f, 0.80f, 0.04f),
        };
        DrawRect(new Rect2(Vector2.Zero, Size), wash);
    }

    private void DrawBuilding(Vector2 origin, float bw, float bh, string name)
    {
        var rect = new Rect2(origin, new Vector2(bw, bh));
        DrawRect(rect, new Color(0.86f, 0.76f, 0.58f, 0.80f));
        DrawRect(rect, new Color(0.40f, 0.28f, 0.16f, 0.55f), false, 1.4f);
        LabelAt(origin + new Vector2(0, bh + 2), name, 12, PaperUi.Muted);
    }

    private void LabelAt(Vector2 pos, string text, int size, Color color)
    {
        var font = GetThemeDefaultFont();
        if (font == null)
            return;
        DrawString(font, pos + new Vector2(0, size), text, HorizontalAlignment.Left, -1, GameSettings.ScaledFont(size), color);
    }

    private static Vector2 P(float w, float h, float x, float y) => new(w * x, h * y);

    private static Vector2[] Ellipse(Vector2 center, float rx, float ry)
    {
        var pts = new Vector2[20];
        for (int i = 0; i < pts.Length; i++)
        {
            float a = Mathf.Tau * i / pts.Length;
            pts[i] = center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
        }
        return pts;
    }
}

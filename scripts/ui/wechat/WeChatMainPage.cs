using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 微信主框架页：底部四标签（微信 / 通讯录 / 发现 / 我）
///
///   微信   → 会话列表（13 位联系人，头像 + 最后一条消息预览）
///   通讯录 → 联系人列表
///   发现   → 朋友圈入口（带红点）+ 视频号/游戏（占位演出）
///   我     → 自己的资料卡 + 占位条目
///
/// 全部代码搭建，不占场景节点。点击联系人会抛 ContactSelected(id)，
/// 由 ChatOverlay 负责打开对应的聊天页。
/// </summary>
public partial class WeChatMainPage : Control
{
    /// <summary>点了某位联系人（参数 = 联系人 id）</summary>
    public event Action<string> ContactSelected;
    /// <summary>点了"订阅号消息 / 微信运动"这类系统入口（参数 = 页面 key）</summary>
    public event Action<string> PageOpened;
    /// <summary>点了"朋友圈"</summary>
    public event Action MomentsOpened;
    /// <summary>点了占位条目（参数 = 提示文案）</summary>
    public event Action<string> ToastRequested;

    private static readonly Color PageBg = new Color(0.935f, 0.935f, 0.94f);
    private static readonly Color TextDark = new Color(0.11f, 0.11f, 0.13f);
    private static readonly Color TextGray = new Color(0.55f, 0.55f, 0.58f);
    private static readonly Color TabOn = new Color(0.16f, 0.62f, 0.30f);
    private static readonly Color TabOff = new Color(0.45f, 0.45f, 0.48f);

    private const float HeaderHeight = 96f;
    private const float TabBarHeight = 100f;

    private Label titleLabel;
    private VBoxContainer sessionBox; // 会话列表的行容器（返回列表时整体重建用）
    private VBoxContainer contactsBox; // 通讯录的行容器（加了新朋友要当场出现）
    private Control momentsDot;       // 朋友圈红点引用（看过就消）
    private ContactsData contactsRef; // 全量联系人（置顶菜单要按最新状态重建列表）
    private PanelContainer pinMenu;   // 长按弹出的微信式菜单
    private Button pinMenuRowOwner;   // 弹菜单时按住的那一行（菜单开着期间吞掉它的松开点击）
    private readonly Control[] pages = new Control[4];
    private readonly TabIcon[] tabIcons = new TabIcon[4];
    private readonly Label[] tabLabels = new Label[4];
    private int currentTab;
    private int pressToken; // 长按计时器的"作废令牌"：松手/换行按下就让上一轮计时作废

    // ==================== 搭建 ====================

    public void Build(ContactsData contacts)
    {
        contactsRef = contacts;
        MouseFilter = MouseFilterEnum.Stop;

        // ---- 顶栏 ----
        var header = new Control { MouseFilter = MouseFilterEnum.Ignore };
        header.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        header.OffsetBottom = HeaderHeight;
        AddChild(header);

        titleLabel = new Label
        {
            Text = DataStore.Text("wx.tab_chats"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 32);
        titleLabel.AddThemeColorOverride("font_color", TextDark);
        titleLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        header.AddChild(titleLabel);

        var plusBtn = MakeFlatButton("＋", 40);
        plusBtn.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        plusBtn.OffsetLeft = -84;
        plusBtn.OffsetTop = 18;
        plusBtn.OffsetRight = -24;
        plusBtn.OffsetBottom = 78;
        plusBtn.Pressed += () => ToastRequested?.Invoke(DataStore.Text("wx.plus_toast"));
        header.AddChild(plusBtn);

        // ---- 内容区 ----
        var content = new Control { MouseFilter = MouseFilterEnum.Ignore };
        content.AnchorTop = 0;
        content.OffsetTop = HeaderHeight;
        content.AnchorRight = 1;
        content.AnchorBottom = 1;
        content.OffsetBottom = -TabBarHeight;
        content.GrowHorizontal = GrowDirection.Both;
        content.GrowVertical = GrowDirection.Both;
        AddChild(content);

        pages[0] = BuildSessionPage(contacts);
        pages[1] = BuildContactsPage(contacts);
        pages[2] = BuildDiscoverPage();
        pages[3] = BuildMePage();
        foreach (var page in pages)
        {
            page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            content.AddChild(page);
        }

        // ---- 底部标签栏 ----
        var tabBar = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var barStyle = new StyleBoxFlat { BgColor = new Color(0.87f, 0.87f, 0.88f) };
        barStyle.SetBorderWidthAll(0);
        barStyle.BorderWidthTop = 1;
        barStyle.BorderColor = new Color(0, 0, 0, 0.08f);
        tabBar.AddThemeStyleboxOverride("panel", barStyle);
        tabBar.AnchorTop = 1;
        tabBar.AnchorRight = 1;
        tabBar.AnchorBottom = 1;
        tabBar.OffsetTop = -TabBarHeight;
        tabBar.GrowHorizontal = GrowDirection.Both;
        tabBar.GrowVertical = GrowDirection.Begin;
        AddChild(tabBar);

        var tabBox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        tabBox.AddThemeConstantOverride("separation", 0);
        tabBar.AddChild(tabBox);

        string[] names = { DataStore.Text("wx.tab_chats"), DataStore.Text("wx.tab_contacts"), DataStore.Text("wx.tab_discover"), DataStore.Text("wx.tab_me") };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var tab = new Button { MouseFilter = MouseFilterEnum.Stop };
            tab.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            ApplyEmptyStyle(tab);

            var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            vbox.AddThemeConstantOverride("separation", 4);
            vbox.Alignment = BoxContainer.AlignmentMode.Center;
            tab.AddChild(vbox);
            vbox.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); // Button 不是容器，子节点要手动铺满

            var icon = new TabIcon((TabIcon.Kind)idx) { MouseFilter = MouseFilterEnum.Ignore };
            icon.CustomMinimumSize = new Vector2(44, 44);
            icon.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            vbox.AddChild(icon);
            tabIcons[i] = icon;

            var label = new Label
            {
                Text = names[i],
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            label.AddThemeFontSizeOverride("font_size", 20);
            vbox.AddChild(label);
            tabLabels[i] = label;

            tab.Pressed += () => SetTab(idx);
            tabBox.AddChild(tab);
        }

        SetTab(0);
    }

    /// <summary>切换底部标签</summary>
    public void SetTab(int idx)
    {
        currentTab = idx;
        string[] titles = { DataStore.Text("wx.tab_chats"), DataStore.Text("wx.tab_contacts"), DataStore.Text("wx.tab_discover"), DataStore.Text("wx.tab_me") };
        titleLabel.Text = titles[idx];
        for (int i = 0; i < 4; i++)
        {
            pages[i].Visible = i == idx;
            tabIcons[i].Selected = i == idx;
            tabIcons[i].QueueRedraw();
            tabLabels[i].AddThemeColorOverride("font_color", i == idx ? TabOn : TabOff);
        }
    }

    // ==================== 四个子页 ====================

    /// <summary>微信 tab：会话列表</summary>
    private Control BuildSessionPage(ContactsData contacts)
    {
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        pad.AddThemeConstantOverride("margin_top", 8);
        pad.AddThemeConstantOverride("margin_bottom", 16);
        scroll.AddChild(pad);

        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 0);
        pad.AddChild(box);
        sessionBox = box;

        foreach (var c in OrderForList(contacts))
            box.AddChild(MakeSessionRow(c));
        return scroll;
    }

    /// <summary>
    /// 会话列表的显示顺序（第十一章《置顶》）：被置顶的排前面，其余按 contacts.json 原序。
    /// 列表顶部显示的就是第十章玩家起的那个备注名——置顶的是"人"，不是名字。
    /// </summary>
    private List<ContactData> OrderForList(ContactsData contacts)
    {
        var pinned = new List<ContactData>();
        var rest = new List<ContactData>();
        foreach (var c in contacts.Contacts)
            (GameManager.Instance?.IsPinned(c.Id) == true ? pinned : rest).Add(c);
        pinned.AddRange(rest);
        return pinned;
    }

    /// <summary>
    /// 重建会话列表（第十五轮）：从聊天页退回列表时调用，
    /// 让未读角标/预览文字按最新状态显示——不然看完消息角标还挂在那儿。
    /// </summary>
    public void RefreshSessions(ContactsData contacts)
    {
        if (sessionBox == null || contacts == null)
            return;
        contactsRef = contacts;
        foreach (var child in sessionBox.GetChildren())
            child.QueueFree();
        foreach (var c in OrderForList(contacts))
            sessionBox.AddChild(MakeSessionRow(c));
        // 朋友圈红点也顺手校一次（从"发现"进朋友圈再退回来时消掉）
        if (momentsDot != null && GodotObject.IsInstanceValid(momentsDot))
            momentsDot.Visible = MomentsDotOn();
    }

    /// <summary>
    /// 朋友圈红点该不该亮：① 从没打开过；② 上次看完之后故事又推进了（门控新动态多半解锁了）；
    /// ③ 你不在场时有人回了你的评论。三者任一成立就亮，进朋友圈 Build 时统一清掉。
    /// </summary>
    private static bool MomentsDotOn()
    {
        if (MomentsPage.SocialPingPending)
            return true;
        var gm = GameManager.Instance;
        if (gm == null)
            return false;
        if (!gm.HasSeenPage("moments"))
            return true;
        return gm.GetChoice("moments_seen_ch") < gm.StoryChapter;
    }

    /// <summary>会话列表的一行：头像（含角标）+ 名字 + 预览 + 时间</summary>
    private Control MakeSessionRow(ContactData c)
    {
        var row = new Button { MouseFilter = MouseFilterEnum.Stop };
        row.CustomMinimumSize = new Vector2(0, 128);
        ApplyEmptyStyle(row);
        row.AddThemeStyleboxOverride("pressed", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.05f) });

        var hbox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        hbox.AddThemeConstantOverride("separation", 20);
        var hboxWrap = UiKit.WrapMargin(hbox, 24, 0, 24, 0);
        row.AddChild(hboxWrap);
        hboxWrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); // Button 不是容器，子节点要手动铺满

        // 头像角标 = 静态角标（如群里 @你）优先；没有静态角标就用"手机活起来"的未读数
        // 第十五轮：静态角标带 openPage 的（订阅号/微信运动），进去看过一次就消，不再显示
        string badge = c.Badge;
        if (!string.IsNullOrEmpty(badge) && !string.IsNullOrEmpty(c.OpenPage)
            && GameManager.Instance?.HasSeenPage(c.OpenPage) == true)
            badge = "";
        if (string.IsNullOrEmpty(badge))
        {
            int unread = LiveEvents.UnreadFor(c.Id);
            if (unread > 0)
                badge = unread.ToString();
        }
        hbox.AddChild(WrapBadge(MakeListAvatar(c, 96), badge, 96));

        var mid = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        mid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        mid.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        mid.AddThemeConstantOverride("separation", 10);
        hbox.AddChild(mid);

        mid.AddChild(MakeLabel(WeChatData.DisplayName(c), 28, TextDark));
        string previewText = PreviewOf(c);
        if (c.Id == "jie" && DelayedEchoes.BioChanged() && string.IsNullOrEmpty(ChatOverlay.LastMessagePreview(c.Id)))
            previewText = DelayedEchoes.CurrentBio();
        var preview = MakeLabel(previewText, 24, TextGray);
        preview.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        preview.MaxLinesVisible = 1;
        mid.AddChild(preview);

        var time = MakeLabel(c.SessionTime, 22, TextGray);
        time.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        hbox.AddChild(time);

        // 置顶角标（第十一章）：被置顶的会话，时间左边挂一个淡淡的"置顶"
        if (GameManager.Instance?.IsPinned(c.Id) == true)
        {
            var pin = MakeLabel(DataStore.Text("wx.pin_badge"), 20, new Color(0.62f, 0.62f, 0.66f));
            pin.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            hbox.AddChild(pin);
        }

        row.Pressed += () => RouteClick(c);
        WirePinHold(row, c);
        return row;
    }

    /// <summary>
    /// 长按 0.55 秒 → 弹微信式会话菜单（第十一章《置顶》的主线演出）。
    /// 菜单弹出的瞬间把行 Disabled 掉——不然手指一松，"松开"会被 Button 当成一次
    /// Pressed，菜单还没看清就直接点进聊天了。菜单合上再恢复。
    /// </summary>
    private void WirePinHold(Button row, ContactData c)
    {
        Tween holdTween = null;

        row.ButtonDown += () =>
        {
            pressToken++;
            int token = pressToken;
            var tree = GetTree();
            if (tree == null)
                return;

            // 第三轮 A2：长按的进度感——按住时行微微加深 + 轻轻缩一点，
            // 玩家立刻知道「这个东西听我的了」（旧版按住 0.55 秒毫无反馈，像坏了）
            row.PivotOffset = row.Size / 2f;
            holdTween?.Kill();
            holdTween = row.CreateTween();
            holdTween.TweenProperty(row, "modulate", new Color(0.88f, 0.88f, 0.90f), 0.25);
            holdTween.Parallel().TweenProperty(row, "scale", new Vector2(0.985f, 0.985f), 0.25);

            tree.CreateTimer(0.55).Timeout += () =>
            {
                if (token != pressToken || !GodotObject.IsInstanceValid(row) || !row.IsVisibleInTree())
                    return;
                holdTween?.Kill();
                row.Modulate = Colors.White;
                row.Scale = Vector2.One;
                row.Disabled = true; // 吞掉这次松开，别让它变成"点进聊天"
                pinMenuRowOwner = row;
                OpenPinMenu(c, row.GetGlobalRect().Position + new Vector2(row.Size.X - 240f, 24f), row);
            };
        };
        row.ButtonUp += () =>
        {
            pressToken++; // 提前松手 = 长按作废，照常触发点击
            // 松手时反馈归零
            holdTween?.Kill();
            if (GodotObject.IsInstanceValid(row))
            {
                row.Modulate = Colors.White;
                row.Scale = Vector2.One;
            }
        };
    }

    /// <summary>
    /// 微信式会话菜单：置顶/取消置顶是真的，删除联系人也是真的（第十九轮），
    /// 剩下两条是装点门面的。row 传的是弹菜单的那一行（删除确认后做滑出动画用）。
    /// </summary>
    private void OpenPinMenu(ContactData c, Vector2 globalPos, Button row = null)
    {
        ClosePinMenu();

        pinMenu = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.16f, 0.16f, 0.18f, 0.97f),
            CornerRadiusTopLeft = 12,
            CornerRadiusTopRight = 12,
            CornerRadiusBottomLeft = 12,
            CornerRadiusBottomRight = 12,
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
        };
        pinMenu.AddThemeStyleboxOverride("panel", style);
        pinMenu.ZIndex = 80;

        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 2);
        pinMenu.AddChild(box);

        bool pinned = GameManager.Instance?.IsPinned(c.Id) == true;
        AddPinMenuItem(box, DataStore.Text(pinned ? "wx.menu_unpin" : "wx.menu_pin"), () =>
        {
            GameManager.Instance?.SetPinned(c.Id, !pinned);
            AudioManager.Instance?.PlaySfx(AudioManager.SfxClick, -14f);
            RefreshSessions(contactsRef);
        });
        AddPinMenuItem(box, DataStore.Text("wx.menu_decoy"), () =>
            ToastRequested?.Invoke(DataStore.Text("wx.menu_decoy_toast")));
        AddPinMenuItem(box, DataStore.Text("wx.menu_decoy2"), () =>
            ToastRequested?.Invoke(DataStore.Text("wx.menu_decoy_toast")));

        // 删除联系人（第十九轮）：只对"真人"显示——群聊要删是"删除并退出"，系统账号删不了。
        // 真微信里这项藏在聊天详情页深处，游戏里放宽到长按菜单——玩家亲手删那一刀才够狠。
        bool isPerson = string.IsNullOrEmpty(c.Kind) && string.IsNullOrEmpty(c.Icon) && string.IsNullOrEmpty(c.OpenPage);
        if (isPerson)
        {
            AddPinMenuItem(box, DataStore.Text("wx.menu_delete"), () =>
            {
                AudioManager.Instance?.PlaySfx(AudioManager.SfxClick, -14f);
                var name = WeChatData.DisplayName(c);
                ConfirmHost.Ask("wx.delete_title", DataStore.Text("wx.delete_body", name), () =>
                {
                    GameManager.Instance?.DeleteFriend(c.Id, $"player_delete_{c.Id}");
                    AnimateSessionAway(row, () => RefreshSessions(contactsRef));
                }, null, "wx.delete_ok", "wx.delete_cancel");
            });
        }

        AddChild(pinMenu);

        // 摆位：贴着按压点，超出生界就往回收
        Vector2 local = GetGlobalTransform().AffineInverse() * globalPos;
        var vp = GetViewportRect().Size;
        pinMenu.ResetSize();
        local.X = Mathf.Clamp(local.X, 8f, Mathf.Max(8f, Size.X - pinMenu.Size.X - 8f));
        local.Y = Mathf.Clamp(local.Y, 8f, Mathf.Max(8f, vp.Y - pinMenu.Size.Y - 8f));
        pinMenu.Position = local;
        pinMenu.Modulate = new Color(1, 1, 1, 0);
        var tw = pinMenu.CreateTween();
        tw.TweenProperty(pinMenu, "modulate:a", 1f, 0.12);

        // 点菜单外面 = 合上（一层全屏透明垫在菜单底下接这一下）
        var scrim = new Button
        {
            Flat = true,
            MouseFilter = MouseFilterEnum.Stop,
            FocusMode = FocusModeEnum.None,
        };
        scrim.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.01f) });
        scrim.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.01f) });
        scrim.AddThemeStyleboxOverride("pressed", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.01f) });
        scrim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        scrim.ZIndex = 79;
        scrim.Pressed += ClosePinMenu;
        pinMenu.Name = "PinMenu";
        AddChild(scrim);
        scrim.Name = "PinMenuScrim";
        // scrim 放到菜单下面一层（后加的画在上面，这里手动压一层）
        MoveChild(scrim, pinMenu.GetIndex());
    }

    /// <summary>菜单里的一行字</summary>
    private void AddPinMenuItem(VBoxContainer box, string text, Action onClick)
    {
        var btn = new Button
        {
            Text = text,
            Flat = true,
            FocusMode = FocusModeEnum.None,
            MouseFilter = MouseFilterEnum.Stop,
        };
        btn.AddThemeFontSizeOverride("font_size", 26);
        btn.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.96f));
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeStyleboxOverride("normal", new StyleBoxFlat
        {
            BgColor = new Color(0, 0, 0, 0),
            ContentMarginLeft = 26,
            ContentMarginRight = 40,
            ContentMarginTop = 12,
            ContentMarginBottom = 12,
        });
        btn.AddThemeStyleboxOverride("hover", new StyleBoxFlat
        {
            BgColor = new Color(1, 1, 1, 0.08f),
            ContentMarginLeft = 26,
            ContentMarginRight = 40,
            ContentMarginTop = 12,
            ContentMarginBottom = 12,
        });
        btn.AddThemeStyleboxOverride("pressed", new StyleBoxFlat
        {
            BgColor = new Color(1, 1, 1, 0.14f),
            ContentMarginLeft = 26,
            ContentMarginRight = 40,
            ContentMarginTop = 12,
            ContentMarginBottom = 12,
        });
        btn.Pressed += () =>
        {
            ClosePinMenu();
            onClick?.Invoke();
        };
        box.AddChild(btn);
    }

    /// <summary>合上会话菜单，并恢复被 Disabled 的那一行</summary>
    private void ClosePinMenu()
    {
        if (pinMenu != null && GodotObject.IsInstanceValid(pinMenu))
            pinMenu.QueueFree();
        pinMenu = null;

        // 清掉垫层
        foreach (var child in GetChildren())
            if (child is Button b && b.Name == "PinMenuScrim")
                b.QueueFree();

        if (pinMenuRowOwner != null && GodotObject.IsInstanceValid(pinMenuRowOwner))
            pinMenuRowOwner.Disabled = false;
        pinMenuRowOwner = null;
    }

    /// <summary>
    /// 删除会话的滑出动画（第十九轮）：整行往右滑出去、透明度跟着掉，收尾交给 onComplete。
    /// 微信删完会话就是这个感觉——不是"啪一下没了"，是那行字真的从你手里滑走。
    /// row 可能已经不在树上（极端时序），一律先验有效性，动画放完再重建列表。
    /// </summary>
    private void AnimateSessionAway(Control row, Action onComplete)
    {
        if (row == null || !GodotObject.IsInstanceValid(row) || !row.IsVisibleInTree())
        {
            onComplete?.Invoke();
            return;
        }

        row.MouseFilter = MouseFilterEnum.Ignore; // 滑走途中别再接点击
        var tw = row.CreateTween();
        tw.SetParallel(true);
        tw.TweenProperty(row, "position:x", row.Position.X + row.Size.X, 0.28)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tw.TweenProperty(row, "modulate:a", 0f, 0.28);
        tw.Chain().TweenCallback(Callable.From(() => onComplete?.Invoke()));
    }

    /// <summary>点击分流：纯装饰行 → toast；系统页面入口 → PageOpened；其余 → 打开聊天</summary>
    private void RouteClick(ContactData c)
    {
        if (!string.IsNullOrEmpty(c.Toast))
            ToastRequested?.Invoke(c.Toast);
        else if (!string.IsNullOrEmpty(c.OpenPage))
            PageOpened?.Invoke(c.OpenPage);
        else
            ContactSelected?.Invoke(c.Id);
    }

    /// <summary>通讯录 tab：联系人列表</summary>
    private Control BuildContactsPage(ContactsData contacts)
    {
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        pad.AddThemeConstantOverride("margin_top", 8);
        pad.AddThemeConstantOverride("margin_bottom", 16);
        scroll.AddChild(pad);

        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 0);
        pad.AddChild(box);
        contactsBox = box;

        FillContactsList(contacts);
        return scroll;
    }

    /// <summary>
    /// 通讯录的内容（清空重画）：第十八轮起它会变——
    /// 玩家按下"添加到通讯录"，那位新朋友要当场出现在列表里。
    /// </summary>
    private void FillContactsList(ContactsData contacts)
    {
        foreach (var child in contactsBox.GetChildren())
            child.QueueFree();

        // 通讯录只列"真人"：群聊和系统账号不算联系人（真微信也这样）
        var people = contacts.Contacts.FindAll(c => string.IsNullOrEmpty(c.Kind) && string.IsNullOrEmpty(c.Icon));
        var groups = contacts.Contacts.FindAll(c => c.Kind == "group");

        // 「新的朋友」入口：真微信也把它放在通讯录最上面；有待添加的才挂红点
        contactsBox.AddChild(MakeContactsRow(
            DataStore.Text("wx.new_friends"),
            new SystemIcon(new Color(0.95f, 0.65f, 0.15f), DataStore.Text("wx.new_friends_icon"), 80)
            {
                CustomMinimumSize = new Vector2(80, 80),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
            },
            () => PageOpened?.Invoke("newfriends"),
            redDot: WeChatData.PendingFriends().Count > 0));

        var count = MakeLabel(DataStore.Text("wx.contacts_count", people.Count), 24, TextGray);
        contactsBox.AddChild(UiKit.WrapMargin(count, 24, 12, 0, 12));

        // 群聊分区（点群名直接进群聊记录）
        foreach (var g in groups)
            contactsBox.AddChild(MakeContactsRow(WeChatData.DisplayName(g), MakeListAvatar(g, 80), () => ContactSelected?.Invoke(g.Id)));

        foreach (var c in people)
        {
            var contact = c;
            contactsBox.AddChild(MakeContactsRow(WeChatData.DisplayName(contact), MakeAvatar(contact, 80),
                () => ContactSelected?.Invoke(contact.Id)));
        }
    }

    /// <summary>重建通讯录（加好友之后调用，新面孔要立刻在列表里）</summary>
    public void RefreshContacts(ContactsData contacts)
    {
        if (contactsBox == null || !GodotObject.IsInstanceValid(contactsBox) || contacts == null)
            return;
        FillContactsList(contacts);
    }

    /// <summary>通讯录的一行（头像 + 名字；redDot = 行尾挂个小红点）</summary>
    private Control MakeContactsRow(string name, Control avatar, Action onClick, bool redDot = false)
    {
        var row = new Button { MouseFilter = MouseFilterEnum.Stop };
        row.CustomMinimumSize = new Vector2(0, 108);
        ApplyEmptyStyle(row);
        row.AddThemeStyleboxOverride("pressed", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.05f) });

        var hbox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        hbox.AddThemeConstantOverride("separation", 20);
        var hboxWrap = UiKit.WrapMargin(hbox, 24, 0, 24, 0);
        row.AddChild(hboxWrap);
        hboxWrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); // Button 不是容器，子节点要手动铺满

        hbox.AddChild(avatar);
        var label = MakeLabel(name, 28, TextDark);
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        hbox.AddChild(label);

        if (redDot)
        {
            var dot = new RedDot { CustomMinimumSize = new Vector2(16, 16) };
            dot.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            hbox.AddChild(dot);
        }

        row.Pressed += () => onClick?.Invoke();
        return row;
    }

    /// <summary>发现 tab：朋友圈入口 + 占位条目</summary>
    private Control BuildDiscoverPage()
    {
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 16);
        box.AddThemeConstantOverride("margin_top", 16);

        // 朋友圈红点：没看过 / 章节推进有新动态 / 有人回了你的评论（RefreshSessions 时再校一次）
        box.AddChild(MakeDiscoverRow(new Color(0.35f, 0.45f, 0.75f), DataStore.Text("wx.moments"),
            MomentsDotOn(),
            () => MomentsOpened?.Invoke(), out momentsDot));
        box.AddChild(MakeDiscoverRow(new Color(0.85f, 0.45f, 0.25f), DataStore.Text("wx.channels"), false,
            () => ToastRequested?.Invoke(DataStore.Text("wx.channels_toast"))));
        box.AddChild(MakeDiscoverRow(new Color(0.30f, 0.65f, 0.45f), DataStore.Text("wx.games"), false,
            () => ToastRequested?.Invoke(DataStore.Text("wx.games_toast"))));
        return box;
    }

    /// <summary>我 tab：资料卡 + 占位条目</summary>
    private Control BuildMePage()
    {
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 16);
        box.AddThemeConstantOverride("margin_top", 16);

        // 资料卡
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Colors.White });
        box.AddChild(card);

        var hbox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        hbox.AddThemeConstantOverride("separation", 24);
        hbox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        card.AddChild(UiKit.WrapMargin(hbox, 28, 28, 28, 28));

        var myAvatar = new TextureRect
        {
            Texture = GD.Load<Texture2D>(WeChatData.MyAvatarPath),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            TextureFilter = TextureFilterEnum.LinearWithMipmaps,
            CustomMinimumSize = new Vector2(128, 128),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        myAvatar.Material = ChatOverlay.MakeMaskMaterial(128, 128, 16);
        hbox.AddChild(myAvatar);

        var mid = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        mid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        mid.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        mid.AddThemeConstantOverride("separation", 12);
        hbox.AddChild(mid);
        mid.AddChild(MakeLabel(DataStore.Text("wx.tab_me"), 38, TextDark));
        mid.AddChild(MakeLabel(DataStore.Text("wx.me_wechatid"), 24, TextGray));

        var arrow = MakeLabel("〉", 32, TextGray);
        arrow.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        hbox.AddChild(arrow);

        // 占位条目
        box.AddChild(MakeDiscoverRow(new Color(0.30f, 0.55f, 0.80f), DataStore.Text("wx.services"), false,
            () => ToastRequested?.Invoke(DataStore.Text("wx.services_toast"))));
        box.AddChild(MakeDiscoverRow(new Color(0.85f, 0.65f, 0.25f), DataStore.Text("wx.stickers"), false,
            () => ToastRequested?.Invoke(DataStore.Text("wx.stickers_toast"))));
        return box;
    }

    /// <summary>发现/我 页的白色条目行</summary>
    private Control MakeDiscoverRow(Color iconColor, string name, bool redDot, Action onClick)
        => MakeDiscoverRow(iconColor, name, redDot, onClick, out _);

    /// <summary>发现/我 页的白色条目行（dotRef 输出红点控件引用，供"看过就消"更新用）</summary>
    private Control MakeDiscoverRow(Color iconColor, string name, bool redDot, Action onClick, out Control dotRef)
    {
        dotRef = null;
        var row = new Button { MouseFilter = MouseFilterEnum.Stop };
        row.CustomMinimumSize = new Vector2(0, 108);
        row.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = Colors.White });
        row.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = Colors.White });
        row.AddThemeStyleboxOverride("pressed", new StyleBoxFlat { BgColor = new Color(0.93f, 0.93f, 0.94f) });
        row.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        var hbox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        hbox.AddThemeConstantOverride("separation", 22);
        var hboxWrap = UiKit.WrapMargin(hbox, 28, 0, 28, 0);
        row.AddChild(hboxWrap);
        hboxWrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); // Button 不是容器，子节点要手动铺满

        var icon = new RowIcon(iconColor) { CustomMinimumSize = new Vector2(56, 56) };
        icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        hbox.AddChild(icon);

        var label = MakeLabel(name, 30, TextDark);
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        hbox.AddChild(label);

        if (redDot)
        {
            var dot = new RedDot { CustomMinimumSize = new Vector2(16, 16) };
            dot.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            hbox.AddChild(dot);
            dotRef = dot;
        }

        var expander = new Control
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        hbox.AddChild(expander);

        var arrow = MakeLabel("〉", 32, TextGray);
        arrow.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        hbox.AddChild(arrow);

        row.Pressed += () => onClick?.Invoke();
        return row;
    }

    // ==================== 小工具 ====================

    /// <summary>会话列表预览文字（显式 previewText 优先；同桌走聊天文件，其他人走内嵌消息）</summary>
    private static string PreviewOf(ContactData c)
    {
        // 本局内新到的消息压过静态预览：动态事件/人设回复一落库，列表预览就是它
        string fresh = ChatOverlay.LastMessagePreview(c.Id);
        if (!string.IsNullOrEmpty(fresh))
            return fresh;
        if (!string.IsNullOrEmpty(c.PreviewText))
            return c.PreviewText;
        if (!string.IsNullOrEmpty(c.ActiveChatFile))
        {
            var chat = ChatOverlay.LoadChatData(c.ActiveChatFile);
            for (int i = chat.Messages.Count - 1; i >= 0; i--)
            {
                if (chat.Messages[i].Type == "text")
                    return chat.Messages[i].Sender == "me" ? DataStore.Text("chat.me_prefix") + chat.Messages[i].Text : chat.Messages[i].Text;
            }
            return DataStore.Text("wx.image_preview");
        }
        return c.Preview;
    }

    /// <summary>会话列表头像分流：系统图标 > 群聊九宫格 > 照片 > 首字色块</summary>
    public static Control MakeListAvatar(ContactData c, float size)
    {
        if (!string.IsNullOrEmpty(c.Icon))
        {
            var icon = new SystemIcon(ParseHex(c.IconColor, new Color(0.16f, 0.53f, 0.96f)), c.Icon, size)
            {
                CustomMinimumSize = new Vector2(size, size),
                SizeFlagsVertical = SizeFlags.ShrinkBegin,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            return icon;
        }
        if (c.Kind == "group" && c.GroupAvatars.Count > 0)
        {
            var grid = new GroupAvatar(c.GroupAvatars, size)
            {
                CustomMinimumSize = new Vector2(size, size),
                SizeFlagsVertical = SizeFlags.ShrinkBegin,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            return grid;
        }
        return MakeAvatar(c, size);
    }

    /// <summary>头像右上角红点角标（"2" "1" 这类未读数）</summary>
    private static Control WrapBadge(Control avatar, string badge, float size)
    {
        if (string.IsNullOrEmpty(badge))
            return avatar;
        var host = new Control { CustomMinimumSize = new Vector2(size, size), MouseFilter = MouseFilterEnum.Ignore };
        host.AddChild(avatar);
        var dot = new BadgeBubble(badge)
        {
            Position = new Vector2(size - 34, -6),
        };
        host.AddChild(dot);
        return host;
    }

    /// <summary>"#RRGGBB" → Color；解析失败用兜底色（Godot 的 FromHtml 不校验，先自己查格式）</summary>
    public static Color ParseHex(string hex, Color fallback)
    {
        if (!string.IsNullOrEmpty(hex) && hex.StartsWith("#") && hex.Length == 7)
            return Color.FromHtml(hex);
        return fallback;
    }

    /// <summary>联系人头像：有图用图，没图用首字色块</summary>
    public static Control MakeAvatar(ContactData c, float size)
    {
        if (!string.IsNullOrEmpty(c.Avatar) && ResourceLoader.Exists(c.Avatar))
        {
            var tex = new TextureRect
            {
                Texture = GD.Load<Texture2D>(c.Avatar),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                TextureFilter = TextureFilterEnum.LinearWithMipmaps,
                CustomMinimumSize = new Vector2(size, size),
                SizeFlagsVertical = SizeFlags.ShrinkBegin, // 顶对齐，别被行高拉成竖条
                MouseFilter = MouseFilterEnum.Ignore,
            };
            tex.Material = ChatOverlay.MakeMaskMaterial(size, size, 12);
            return tex;
        }
        // 首字色块也跟着备注走：改了备注，头像块上的字就是备注的第一个字
        var initial = new InitialAvatar(WeChatData.DisplayName(c), size);
        initial.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        return initial;
    }

    private static Label MakeLabel(string text, int fontSize, Color color)
    {
        var label = new Label
        {
            Text = text,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static Button MakeFlatButton(string text, int fontSize)
    {
        var btn = new Button
        {
            Text = text,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        btn.AddThemeFontSizeOverride("font_size", fontSize);
        btn.AddThemeColorOverride("font_color", TextDark);
        ApplyEmptyStyle(btn);
        return btn;
    }

    private static void ApplyEmptyStyle(Button btn)
    {
        var empty = new StyleBoxEmpty();
        btn.AddThemeStyleboxOverride("normal", empty);
        btn.AddThemeStyleboxOverride("hover", empty);
        btn.AddThemeStyleboxOverride("focus", empty);
    }
}

/// <summary>底部标签的小图标（代码画的极简几何形）</summary>
public partial class TabIcon : Control
{
    public enum Kind { Chat, Contacts, Discover, Me }

    private static readonly Color OnColor = new Color(0.16f, 0.62f, 0.30f);
    private static readonly Color OffColor = new Color(0.45f, 0.45f, 0.48f);

    private readonly Kind kind;
    private bool selected;

    public bool Selected
    {
        get => selected;
        set => selected = value;
    }

    public TabIcon(Kind k) { kind = k; }

    public override void _Draw()
    {
        var color = selected ? OnColor : OffColor;
        float w = Size.X, h = Size.Y;
        var c = new Vector2(w / 2, h / 2);

        switch (kind)
        {
            case Kind.Chat:
                DrawCircle(c + new Vector2(-4, 2), 12, color);
                DrawCircle(c + new Vector2(8, -6), 8, color);
                break;
            case Kind.Contacts:
                DrawCircle(c + new Vector2(0, -8), 7, color);
                DrawRect(new Rect2(c + new Vector2(-11, 2), new Vector2(22, 12)), color);
                break;
            case Kind.Discover:
                DrawArc(c, 13, 0, Mathf.Tau, 48, color, 3.5f);
                DrawColoredPolygon(new Vector2[]
                {
                    c + new Vector2(-6, 6), c + new Vector2(8, -8), c + new Vector2(2, 2),
                }, color);
                break;
            case Kind.Me:
                DrawCircle(c + new Vector2(0, -9), 7, color);
                DrawHalfDisc(c + new Vector2(0, 14), 12, color);
                break;
        }
    }

    /// <summary>上半圆盘（肩膀）</summary>
    private void DrawHalfDisc(Vector2 center, float r, Color color)
    {
        var points = new List<Vector2> { center };
        for (int i = 0; i <= 12; i++)
        {
            float a = Mathf.Pi * i / 12f;
            points.Add(center + new Vector2(-Mathf.Cos(a) * r, -Mathf.Sin(a) * r));
        }
        DrawColoredPolygon(points.ToArray(), color);
    }
}

/// <summary>发现页条目左侧的彩色小方块图标</summary>
public partial class RowIcon : Control
{
    private readonly Color color;
    public RowIcon(Color c) { color = c; }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), color);
        DrawCircle(Size / 2, 8, new Color(1, 1, 1, 0.85f));
    }
}

/// <summary>朋友圈红点</summary>
public partial class RedDot : Control
{
    public override void _Draw()
    {
        DrawCircle(Size / 2, Mathf.Min(Size.X, Size.Y) / 2, new Color(0.92f, 0.25f, 0.20f));
    }
}

// ==================== 第九轮：系统账号 / 群头像 ====================

/// <summary>系统账号图标：圆角色块 + 白色字形（订阅号消息 / 微信运动 / 文件传输助手…）</summary>
public partial class SystemIcon : Control
{
    private readonly Color bg;
    private readonly string glyph;

    public SystemIcon(Color color, string text, float size)
    {
        bg = color;
        glyph = text;
        CustomMinimumSize = new Vector2(size, size);
    }

    public override void _Draw()
    {
        float r = Size.X * 0.18f;
        DrawRounded(new Rect2(Vector2.Zero, Size), r, bg);
        int fontSize = (int)(Size.Y * 0.52f);
        var font = GetThemeDefaultFont();
        var pos = new Vector2(0, Size.Y * 0.5f + fontSize * 0.36f);
        DrawString(font, pos, glyph, HorizontalAlignment.Center, Size.X, fontSize, Colors.White);
    }

    /// <summary>Godot 4 的 CanvasItem 没有 draw_round_rect——直边矩形 + 四角圆拼一个</summary>
    private void DrawRounded(Rect2 r, float rad, Color color)
    {
        DrawRect(new Rect2(r.Position.X, r.Position.Y + rad, r.Size.X, r.Size.Y - 2 * rad), color);
        DrawRect(new Rect2(r.Position.X + rad, r.Position.Y, r.Size.X - 2 * rad, r.Size.Y), color);
        DrawCircle(new Vector2(r.Position.X + rad, r.Position.Y + rad), rad, color);
        DrawCircle(new Vector2(r.Position.X + r.Size.X - rad, r.Position.Y + rad), rad, color);
        DrawCircle(new Vector2(r.Position.X + rad, r.Position.Y + r.Size.Y - rad), rad, color);
        DrawCircle(new Vector2(r.Position.X + r.Size.X - rad, r.Position.Y + r.Size.Y - rad), rad, color);
    }
}

/// <summary>群聊头像：最多 4 张成员头像拼 2×2 九宫格（真微信群头像的样子）</summary>
public partial class GroupAvatar : Control
{
    private readonly List<string> paths;
    private readonly float size;

    public GroupAvatar(List<string> avatarPaths, float avatarSize)
    {
        paths = avatarPaths;
        size = avatarSize;
        CustomMinimumSize = new Vector2(avatarSize, avatarSize);
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
    }

    public override void _Draw()
    {
        float gap = size * 0.06f;
        float cell = (size - gap) / 2f;
        float rad = size * 0.12f;
        // Godot 4 没有 draw_round_rect：直边 + 四角圆拼一个圆角底
        DrawRect(new Rect2(0, rad, size, size - 2 * rad), new Color(0.86f, 0.86f, 0.88f));
        DrawRect(new Rect2(rad, 0, size - 2 * rad, size), new Color(0.86f, 0.86f, 0.88f));
        DrawCircle(new Vector2(rad, rad), rad, new Color(0.86f, 0.86f, 0.88f));
        DrawCircle(new Vector2(size - rad, rad), rad, new Color(0.86f, 0.86f, 0.88f));
        DrawCircle(new Vector2(rad, size - rad), rad, new Color(0.86f, 0.86f, 0.88f));
        DrawCircle(new Vector2(size - rad, size - rad), rad, new Color(0.86f, 0.86f, 0.88f));

        for (int i = 0; i < paths.Count && i < 4; i++)
        {
            var tex = GD.Load<Texture2D>(paths[i]);
            if (tex == null) continue;
            int col = i % 2, row = i / 2;
            var dst = new Rect2(col * (cell + gap), row * (cell + gap), cell, cell);
            // 中心方图裁切（cover）：取原图中央正方形塞进方形格子
            float side = Mathf.Min(tex.GetWidth(), tex.GetHeight());
            var src = new Rect2((tex.GetWidth() - side) / 2f, (tex.GetHeight() - side) / 2f, side, side);
            DrawTextureRectRegion(tex, dst, src);
        }
    }
}

/// <summary>头像角标：红底白字小圆点（未读数）</summary>
public partial class BadgeBubble : PanelContainer
{
    public BadgeBubble(string text)
    {
        var style = new StyleBoxFlat { BgColor = new Color(0.92f, 0.25f, 0.20f) };
        style.SetCornerRadiusAll(18);
        style.ContentMarginLeft = 12;
        style.ContentMarginRight = 12;
        style.ContentMarginTop = 4;
        style.ContentMarginBottom = 4;
        AddThemeStyleboxOverride("panel", style);
        MouseFilter = MouseFilterEnum.Ignore;

        var label = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 20);
        label.AddThemeColorOverride("font_color", Colors.White);
        AddChild(label);
    }
}

using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// 手机微信界面（引擎绘制版 · 完整微信框架）
///
/// 【为什么用"引擎绘制"而不是一张静态聊天截图】
///   - 中文清晰锐利，不管什么分辨率都不会糊
///   - 聊天 / 联系人 / 朋友圈内容全在 data/*.json 里，改文案不碰代码
///   - 可以真的"往上滑"，玩家能一条一条翻旧消息（剧情里的动作）
///
/// 【结构】手机里有一整套"页面"，靠返回键/标签/主屏切换：
///   ChatOverlay（本场景 = 手机外壳：黑幕 + 手机壳 + 收起按钮）
///   └─ PhonePanel
///      ├─ lockPage    锁屏（第十五轮：壁纸/时间/未读通知卡，上滑解锁）
///      ├─ desktopPage 桌面（第十五轮：12 个 App 图标 + 微信未读角标）
///      ├─ App 页      网易云音乐 / 相册 / QQ邮箱 / DeepSeek + 演示页（第十五轮）
///      ├─ chatPage    聊天页（顶栏返回/名字/··· + 消息流 + 底部输入栏）
///      ├─ mainPage    微信主框架（底部四标签：微信/通讯录/发现/我）
///      ├─ momentsPage 朋友圈（封面 + 动态 + 点赞 + 评论）
///      └─ toast       居中小提示
///
/// 导航规则（和真手机一致）：
///   锁屏 上滑/点一下 → 桌面；点通知卡 → 微信主框架；
///   桌面点图标 → 对应 App；App 返回键 / 底部"主屏" → 桌面；
///   聊天页 ‹ → 主框架；发现页朋友圈 → 朋友圈；朋友圈 ‹ → 主框架"发现"
///   聊天页 ··· → 微信式下拉菜单（发起通话 / 清空聊天记录 / 收起手机）
///
/// 用法：
///   var overlay = scene.Instantiate&lt;ChatOverlay&gt;();
///   AddChild(overlay);
///   overlay.Closed += 关掉之后要做的事;
///   overlay.Open("ch02_phone");   // 对应 data/contacts.json 里 ChatFile = ch02_phone 的联系人
/// </summary>
public partial class ChatOverlay : Control
{
    /// <summary>界面收起（fade 结束、即将销毁）时触发</summary>
    public event Action Closed;

    // ---------- 微信风配色 ----------
    private static readonly Color MyBubbleColor = new Color(0.585f, 0.925f, 0.41f); // 我：微信绿
    private static readonly Color HerBubbleColor = new Color(1f, 1f, 1f);           // 对方：白
    private static readonly Color TextColor = new Color(0.09f, 0.09f, 0.11f);
    private static readonly Color DividerColor = new Color(0.55f, 0.55f, 0.58f);
    private static readonly Color HeaderBgColor = new Color(0.925f, 0.925f, 0.935f); // 微信顶栏浅灰
    private static readonly Color HeaderTextColor = new Color(0.12f, 0.12f, 0.14f);
    private static readonly Color TimestampColor = new Color(0.55f, 0.55f, 0.58f);

    private static int FontSize => GameSettings.ScaledFont(28);
    private const float MaxTextBubbleWidth = 540f; // 气泡最宽（超过就换行）
    private const float ImageBubbleWidth = 380f;

    // 遮罩着色器只加载一次（静态缓存）
    private static Shader roundedMaskShader;

    /// <summary>被"清空聊天记录"清过的会话（本局内有效）</summary>
    private static readonly HashSet<string> clearedChats = new();

    // ---------- 节点 ----------
    private Panel phonePanel;
    private Control pageHost;   // 手机内容层（底部留出"放下手机"横条）
    private Control chatPage;
    private WeChatMainPage mainPage;
    private MomentsPage momentsPage;
    private SubscriptionsPage subscriptionsPage; // 订阅号消息（第九轮）
    private StepsRankingPage stepsPage;          // 微信运动排行（第九轮）
    private QqSpaceView qqPage;                  // QQ空间（第三轮：出轨线的物证）
    private NewFriendsPage newFriendsPage;       // 通讯录「新的朋友」（第十八轮：加好友演出）

    // 第十五轮：手机桌面端
    private LockScreen lockPage;        // 锁屏
    private PhoneDesktop desktopPage;   // 桌面（App 图标板）
    private MusicAppPage musicPage;     // 网易云音乐
    private AlbumAppPage albumPage;     // 相册
    private MailAppPage mailPage;       // QQ邮箱
    private AiChatPage aiPage;          // DeepSeek
    private NotesAppPage notesPage;     // 备忘录里的草稿与手账
    private RemembersAppPage remembersPage; // 她记得 / 她那边
    private LifeLedgerAppPage ledgerPage; // 生活账本
    private VoiceRecorderAppPage recorderPage; // 录音机 / 声音记忆
    private MidnightMemoAppPage midnightPage; // 深夜备忘录
    private WeatherCardPanel weatherPage; // 天气卡（季节氛围与今日关心）
    private bool draftsFromMidnight;

    /// <summary>验收脚本用来打开某一条深夜备忘。</summary>
    public MidnightMemoAppPage MidnightMemoPage => midnightPage;
    private SearchAppPage searchPage;   // 百度（搜索历史做实）
    private JobsAppPage jobsPage;       // 日常兼职
    private ShopAppPage shopPage;       // 晚风小卖部
    private DeskShowcase deskPage;      // 书桌陈列柜
    private TakeoutAppPage takeoutPage; // 外卖（夜宵 / 给她点 / 小票）
    private DemoAppPage demoPage;       // 抖音等演示 App 共用的页
    private Button homeChip;            // 底部横条左侧的"主屏"小钮

    // 聊天页节点
    private ScrollContainer scroll;
    private VBoxContainer rows;
    private Control hintChip;
    private Label nameLabel;
    private Control menuCatcher;
    private PanelContainer menuPanel;
    private LineEdit inputField;
    private Control plusPanel;
    private Control quickBar;
    private PanelContainer typingChip; // "对方正在输入…"指示
    private Tween hintFadeTween;       // 提示气泡自动淡出
    private Tween hintReturnTween;     // 提示演示完滑回最新消息

    // toast
    private PanelContainer toastChip;
    private Label toastLabel;
    private Tween toastTween;

    private ContactData currentContact;
    private ChatScriptData currentChatData; // 当前会话的 JSON 剧本（只读 / 幽灵打字等标记都在这）
    private Tween ghostTween;               // 幽灵打字动画（第六章"手滑"）
    private bool pacing;                    // 正在按剧本延迟落消息
    private bool paceSkip;                  // 玩家点了跳过等待
    private int paceToken;                  // 切会话时作废上一轮延迟
    private Control paceSkipChip;           // 「点一下，跳过等待」
    private AudioStreamPlayer voicePlayer;  // 语音条试听（Module 5 可换成实录）

    // ---------- 幽灵打字的"可见性"（第十一轮 B3） ----------
    // 输入框平时的样式（幽灵态结束后要还原成它）
    private StyleBoxFlat inputNormalStyle;
    private Tween ghostPulseTween;          // 输入框的呼吸光
    // 幽灵字：偏冷的蓝灰，和"你自己打的字"一眼能分开
    private static readonly Color GhostFont = new(0.44f, 0.50f, 0.70f);

    /// <summary>当前会话是否只读（联系人级 ReadOnly 或剧本级 readOnly 任一成立）</summary>
    private bool ActiveReadOnly => (currentContact?.ReadOnly ?? false) || (currentChatData?.ReadOnly ?? false);

    private bool closing;    // 正在收起（防止重复触发）
    private bool suppressing; // 正在抑制背景对话输入
    private bool hintArmed;  // "滑一滑"提示是否已武装（入场滚动不算）
    private int messageIndex; // 消息序号（用于生成时间戳）
    private bool lastRowWasTimeInfo; // 上一行是分割线/时间戳 → 不再叠时间戳

    /// <summary>会话列表数据（Open 时加载；返回列表时用来重建刷新角标，第十五轮）</summary>
    private ContactsData contactsData;

    /// <summary>本局内追加发送过的消息（联系人 id → 追加列表），重开手机还在</summary>
    private static readonly Dictionary<string, List<ChatMessageData>> extraMessages = new();

    /// <summary>已经用过预设回复的会话（预设条只出现一次）</summary>
    private static readonly HashSet<string> usedQuickReplies = new();

    /// <summary>当前快捷回复的时机：now / later / read。默认马上回，不拖慢快读。</summary>
    private string selectedReplyTiming = "now";

    /// <summary>
    /// 本局内被点开过的会话（第十八轮：第十章要知道"他真的去翻她的聊天了吗"）。
    /// 联系人 id 和会话文件名都记，章节脚本传哪个都能查到。
    /// </summary>
    private static readonly HashSet<string> openedChats = new();

    /// <summary>已经按延迟演过一遍的会话。再打开就整页铺开，重看不拖。</summary>
    private static readonly HashSet<string> pacedChats = new();

    /// <summary>已经闪过撤回原文的消息键。再打开只留撤回提示。</summary>
    private static readonly HashSet<string> recallPlayed = new();

    /// <summary>「往上滑」提示已经亮过的次数（全程只提示前 2 次）</summary>
    private static int hintShownCount;

    public override void _Ready()
    {
        phonePanel = GetNode<Panel>("PhonePanel");

        // 所有页面放在内容层里，底部 56px 留给手机框内的"放下手机"横条
        pageHost = new Control { MouseFilter = MouseFilterEnum.Ignore };
        pageHost.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pageHost.OffsetBottom = -56;
        phonePanel.AddChild(pageHost);

        BuildBottomBar();
    }

    public override void _ExitTree()
    {
        // 兜底：万一没走 Close 就被销毁（切场景），别把背景对话的输入锁死
        if (suppressing)
        {
            suppressing = false;
            DialogueManager.Instance?.SetUiSuppressed(false);
        }
        RestoreHint();
    }

    // 手机打开期间暂藏的场景顶部提示（收起手机时还原）
    private Control hiddenHint;
    private bool hintWasVisible = true;

    /// <summary>低电量提示提醒到哪一章了（每章只弹一次；static = 同一次运行跨手机实例去重）</summary>
    private static int lastLowBatteryWarnChapter = -1;

    /// <summary>新开一局或读档时清掉本局静态账，避免上一局的快捷回复/清屏/追加消息漏过来。</summary>
    public static void ResetSessionState()
    {
        clearedChats.Clear();
        extraMessages.Clear();
        usedQuickReplies.Clear();
        openedChats.Clear();
        ghostPlayedChats.Clear();
        pacedChats.Clear();
        recallPlayed.Clear();
        hintShownCount = 0;
        lastLowBatteryWarnChapter = -1;
    }

    private void RestoreHint()
    {
        if (hiddenHint != null && IsInstanceValid(hiddenHint))
            hiddenHint.Visible = hintWasVisible;
        hiddenHint = null;
    }

    // ==================== 对外 API ====================

    /// <summary>
    /// 剧情直达某个手机 App（如 QQ 空间）：跳过锁屏，进桌面再开目标页。
    /// </summary>
    public void OpenPhoneApp(string appId)
    {
        Open("");
        CallDeferred(nameof(DeferredOpenPhoneApp), appId);
    }

    private void DeferredOpenPhoneApp(string appId)
    {
        if (closing || string.IsNullOrEmpty(appId))
            return;
        ShowDesktop();
        LaunchApp(appId);
    }

    /// <summary>
    /// 打开手机，直接进入 chatId 对应的聊天（剧情入口，和以前用法一致）
    /// </summary>
    public void Open(string chatId)
    {
        var contacts = WeChatData.LoadContacts();
        contactsData = contacts;

        // 补投递放在搭界面前面：存档里之前震过的动态消息，这会儿一并落进各会话，
        // 会话列表的红点/角标一次就画对（不用等玩家点进某个聊天才补）。
        LiveEvents.EnsureDelivered();

        BuildChatPage();
        BuildMainPage(contacts);
        BuildMomentsPage();
        BuildSystemPages();
        BuildPhonePages();
        BuildToast();

        // 页面搭好之后再统一接按钮音效
        UiSounds.WireAll(this);

        // 找到 chatId 对应的联系人（按 ChatFile 或 id 匹配）
        // chatId 传空字符串 = 打开手机（先落在锁屏；点通知卡或解锁后到微信）
        // 不然直接进某个会话
        ContactData contact = null;
        if (!string.IsNullOrEmpty(chatId))
        {
            contact = contacts.Contacts.Find(c => c.ActiveChatFile == chatId || c.Id == chatId)
                      ?? ContactFromChatFile(chatId);
        }

        // 手机比窗口还大时整体等比缩小，保证整台手机（含底部横条）永远完整可见
        var vp = GetViewportRect().Size;
        float s = Mathf.Min(1f, Mathf.Min((vp.Y - 32f) / 972f, (vp.X - 32f) / 760f));
        if (s < 0.999f)
        {
            phonePanel.PivotOffset = phonePanel.Size * 0.5f;
            phonePanel.Scale = new Vector2(s, s);
        }

        if (contact != null)
            ShowChat(contact);
        else
            ShowLockScreen();

        // 低电量提醒（第二十轮 F4）：≤20% 且这一章还没提醒过 → 手机亮起来后浮一条提示。
        // 每章只弹一次：焦虑给一次就够，刷屏就烦了。
        int battery = GameManager.Instance?.PhoneBattery ?? 100;
        int chapter = GameManager.Instance?.CurrentChapter ?? 0;
        if (battery <= 20 && lastLowBatteryWarnChapter != chapter)
        {
            var timerTree = GetTree();
            if (timerTree != null)
            {
                lastLowBatteryWarnChapter = chapter;
                timerTree.CreateTimer(1.1).Timeout += () =>
                {
                    if (IsInstanceValid(this) && !closing)
                        ShowToast(DataStore.Text("phone.low_battery", battery));
                };
            }
        }

        // 手机打开期间：背景对话/热点全部锁死，点击只属于手机
        suppressing = true;
        DialogueManager.Instance?.SetUiSuppressed(true);

        // 场景顶部提示藏在手机后面只会变成一条被裁暗的残影，先收起来
        hiddenHint = GetTree()?.CurrentScene?.GetNodeOrNull<Control>("HintLabel");
        if (hiddenHint != null)
        {
            hintWasVisible = hiddenHint.Visible;
            hiddenHint.Visible = false;
        }

        // 入场动画：整体淡入 + 手机从下方轻轻滑上来
        Modulate = new Color(1, 1, 1, 0);
        AudioManager.Instance?.SetPhoneDuck(true);
        PlayEnterAnimation();
    }

    /// <summary>收起手机（fade 后销毁，并通知外面）</summary>
    public void Close()
    {
        if (closing)
            return;
        closing = true;
        AudioManager.Instance?.SetPhoneDuck(false);

        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 0f, 0.18);
        tween.TweenCallback(Callable.From(() =>
        {
            if (suppressing)
            {
                suppressing = false;
                DialogueManager.Instance?.SetUiSuppressed(false);
            }
            RestoreHint();
            Closed?.Invoke();
            QueueFree();
        }));
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (pacing && (@event.IsActionPressed("ui_accept")
            || (@event is InputEventMouseButton skipClick && skipClick.Pressed && skipClick.ButtonIndex == MouseButton.Left)))
        {
            SkipPace();
        }
        if (@event.IsActionPressed("ui_cancel")) // Esc / 手柄 B
        {
            GetViewport().SetInputAsHandled();

            // 第十五轮：Esc 从"哪一层"退出，和真手机的返回键一样逐层退
            if (lockPage != null && lockPage.Visible)
            {
                Close(); // 锁屏上按 Esc = 放下手机
                return;
            }
            if (desktopPage != null && desktopPage.Visible)
            {
                ShowLockScreen(); // 桌面上按 Esc = 回锁屏
                return;
            }
            if (TryAppGoBack())
                return; // App 自己收掉了内部的层级（相册大图 / 邮件详情 / 正在打字）
            if (IsAppPageVisible())
            {
                ShowDesktop(); // 再按一次才回桌面
                return;
            }
            Close();
        }
    }

    /// <summary>当前显示的是不是某个 App 页</summary>
    private bool IsAppPageVisible() =>
        (musicPage != null && musicPage.Visible)
        || (albumPage != null && albumPage.Visible)
        || (mailPage != null && mailPage.Visible)
        || (aiPage != null && aiPage.Visible)
        || (searchPage != null && searchPage.Visible)
        || (jobsPage != null && jobsPage.Visible)
        || (shopPage != null && shopPage.Visible)
        || (deskPage != null && deskPage.Visible)
        || (takeoutPage != null && takeoutPage.Visible)
        || (notesPage != null && notesPage.Visible)
        || (remembersPage != null && remembersPage.Visible)
        || (ledgerPage != null && ledgerPage.Visible)
        || (recorderPage != null && recorderPage.Visible)
        || (midnightPage != null && midnightPage.Visible)
        || (weatherPage != null && weatherPage.Visible)
        || (qqPage != null && qqPage.Visible)
        || (demoPage != null && demoPage.Visible);

    /// <summary>让当前可见的 App 先消化 Esc（内部层级）；true = 已消化</summary>
    private bool TryAppGoBack()
    {
        PhoneAppPage[] apps = { musicPage, albumPage, mailPage, aiPage, notesPage, midnightPage, weatherPage, remembersPage, ledgerPage, recorderPage, searchPage, jobsPage, shopPage, deskPage, takeoutPage, demoPage, qqPage };
        foreach (var app in apps)
        {
            if (app != null && app.Visible)
                return app.GoBack();
        }
        return false;
    }

    // ==================== 页面切换 ====================

    private void SetPage(Control page)
    {
        chatPage.Visible = page == chatPage;
        mainPage.Visible = page == mainPage;
        momentsPage.Visible = page == momentsPage;
        if (subscriptionsPage != null) subscriptionsPage.Visible = page == subscriptionsPage;
        if (stepsPage != null) stepsPage.Visible = page == stepsPage;
        if (newFriendsPage != null) newFriendsPage.Visible = page == newFriendsPage;
        if (lockPage != null) lockPage.Visible = page == lockPage;
        if (desktopPage != null) desktopPage.Visible = page == desktopPage;
        if (musicPage != null) musicPage.Visible = page == musicPage;
        if (albumPage != null) albumPage.Visible = page == albumPage;
        if (mailPage != null) mailPage.Visible = page == mailPage;
        if (aiPage != null) aiPage.Visible = page == aiPage;
        if (searchPage != null) searchPage.Visible = page == searchPage;
        if (notesPage != null) notesPage.Visible = page == notesPage;
        if (remembersPage != null) remembersPage.Visible = page == remembersPage;
        if (ledgerPage != null) ledgerPage.Visible = page == ledgerPage;
        if (recorderPage != null) recorderPage.Visible = page == recorderPage;
        if (midnightPage != null) midnightPage.Visible = page == midnightPage;
        if (weatherPage != null) weatherPage.Visible = page == weatherPage;
        if (qqPage != null) qqPage.Visible = page == qqPage;
        if (jobsPage != null) jobsPage.Visible = page == jobsPage;
        if (shopPage != null) shopPage.Visible = page == shopPage;
        if (deskPage != null) deskPage.Visible = page == deskPage;
        if (takeoutPage != null) takeoutPage.Visible = page == takeoutPage;
        if (demoPage != null) demoPage.Visible = page == demoPage;

        // 锁屏/桌面上没有"回主屏"这回事，其他页面都挂着"主屏"小钮
        if (homeChip != null)
            homeChip.Visible = page != lockPage && page != desktopPage;
    }

    /// <summary>打开某位联系人 / 群聊 / 只读会话</summary>
    private void ShowChat(ContactData contact)
    {
        // 未读处理放最前面：先看有没有未读（决定"对话正热"），再清红点
        bool hadUnread = LiveEvents.UnreadFor(contact.Id) > 0;
        LiveEvents.ClearUnread(contact.Id);
        if (hadUnread)
            ReplyEngine.NoteChatOpened(contact.Id, true); // 有未读时点开 = 她刚说的话正被看到（回复温度用）

        currentContact = contact;
        currentChatData = !string.IsNullOrEmpty(contact.ActiveChatFile) ? LoadChatData(contact.ActiveChatFile) : null;

        // 记一笔"这个会话他点开过"（章节脚本的过场闸门；id 和会话名都记）
        if (!string.IsNullOrEmpty(contact.Id))
            openedChats.Add(contact.Id);
        if (!string.IsNullOrEmpty(contact.ActiveChatFile))
            openedChats.Add(contact.ActiveChatFile);

        ghostTween?.Kill();
        CancelPace();
        // 顶栏名字走 WeChatData.DisplayName：玩家改过备注的话，这里显示的就是备注
        string displayName = WeChatData.DisplayName(contact);
        nameLabel.Text = contact.Members > 0 ? $"{displayName}（{contact.Members}）" : displayName;
        if (contact.Id == "jie")
        {
            DelayedEchoes.ReinjectNotes();
            string bio = DelayedEchoes.CurrentBio();
            if (!string.IsNullOrEmpty(bio))
                nameLabel.Text = displayName + "  ·  " + bio;
        }
        else
            DelayedEchoes.ReinjectNotes();
        ApplyReadOnlyMode(contact);
        if (ActiveReadOnly)
            inputField.Text = ""; // 只读会话不允许残留草稿（幽灵打字从空白开始）
        HideMenu();
        HideTypingChip();
        RebuildChatRows();
        SetPage(chatPage);
        ScrollToBottom();

        // 「往上滑」提示 + 落点（顶部/底部）统一交给 ArrangeHintAndScroll 决定
        hintArmed = false;
        hintChip.Visible = false;
        hintChip.Modulate = Colors.White;
        hintFadeTween?.Kill();
        hintReturnTween?.Kill();
        GetTree().CreateTimer(1.2).Timeout += () => hintArmed = true;
        ArrangeHintAndScroll();
        MaybePlayGhostTyping();
    }

    /// <summary>
    /// 「往上滑」提示与初始滚动位置（出场条件全面收紧）：
    /// ①这条聊天记录确实能往上翻（内容超出可视区）才显示，短的占位聊天永远不再出现；
    /// ②提示出现时先把记录瞬移到顶部——顶部 64px 留白正好托住气泡，永远不压消息文字，
    ///   也顺便让玩家亲眼看到"上面还有更早的聊天"，2 秒后自动平滑滑回最新消息；
    /// ③玩家自己一滚动立即淡出；
    /// ④全程只提示前 2 次（切多少个联系人也不再骚扰）。
    /// </summary>
    private void ArrangeHintAndScroll()
    {
        string contactId = currentContact.Id;
        GetTree().CreateTimer(0.15).Timeout += () =>
        {
            if (closing || !IsInsideTree() || currentContact?.Id != contactId)
                return;
            bool scrollable = scroll.GetVScrollBar().MaxValue > scroll.Size.Y + 1f;
            if (!scrollable || hintShownCount >= 2 || clearedChats.Contains(contactId))
            {
                ScrollToBottom();
                return;
            }

            hintShownCount++;
            scroll.ScrollVertical = 0; // 瞬移到顶部，露出留白区（不压任何消息）
            hintChip.Visible = true;
            hintChip.Modulate = Colors.White;

            hintFadeTween?.Kill();
            hintFadeTween = CreateTween();
            hintFadeTween.TweenInterval(2.0);
            hintFadeTween.TweenProperty(hintChip, "modulate:a", 0f, 0.4);
            hintFadeTween.TweenCallback(Callable.From(() => hintChip.Visible = false));

            hintReturnTween?.Kill();
            hintReturnTween = CreateTween();
            hintReturnTween.TweenInterval(2.1);
            hintReturnTween.TweenProperty(scroll, "scroll_vertical", (int)scroll.GetVScrollBar().MaxValue, 0.8)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        };
    }

    /// <summary>回到微信主框架</summary>
    private void ShowMain()
    {
        HideMenu();
        // 第十五轮：返回列表时把会话行整体重建——未读角标/预览按最新状态画，
        // 不然"看完消息退回列表，红点还挂在头像上"。
        mainPage.RefreshSessions(contactsData);
        mainPage.RefreshContacts(contactsData); // 通讯录也一样：剧情里刚加上的人要出现在名单里
        SetPage(mainPage);
    }

    // ==================== 第十五轮：锁屏 / 桌面 / App 路由 ====================

    /// <summary>搭锁屏、桌面和五个 App 页（演示页共用一台，进来按定义整页刷新）</summary>
    private void BuildPhonePages()
    {
        lockPage = new LockScreen();
        desktopPage = new PhoneDesktop();
        qqPage = new QqSpaceView();
        musicPage = new MusicAppPage();
        albumPage = new AlbumAppPage();
        mailPage = new MailAppPage();
        aiPage = new AiChatPage();
        notesPage = new NotesAppPage();
        remembersPage = new RemembersAppPage();
        ledgerPage = new LifeLedgerAppPage();
        recorderPage = new VoiceRecorderAppPage();
        midnightPage = new MidnightMemoAppPage();
        weatherPage = new WeatherCardPanel();
        searchPage = new SearchAppPage();
        jobsPage = new JobsAppPage();
        shopPage = new ShopAppPage();
        deskPage = new DeskShowcase();
        takeoutPage = new TakeoutAppPage();
        demoPage = new DemoAppPage();

        Control[] pages = { lockPage, desktopPage, musicPage, albumPage, mailPage, aiPage, notesPage, midnightPage, weatherPage, remembersPage, ledgerPage, recorderPage, searchPage, jobsPage, shopPage, deskPage, takeoutPage, demoPage, qqPage };
        foreach (var page in pages)
        {
            page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            pageHost.AddChild(page);
            page.Visible = false;
        }

        // 锁屏 → 桌面 / 微信；桌面图标 → App
        lockPage.UnlockRequested += ShowDesktop;
        lockPage.WeChatRequested += ShowMain;
        desktopPage.AppLaunched += LaunchApp;

        // App 的返回键回桌面；小提示接进手机统一的 toast
        PhoneAppPage[] apps = { musicPage, albumPage, mailPage, aiPage, notesPage, midnightPage, weatherPage, remembersPage, ledgerPage, recorderPage, searchPage, jobsPage, shopPage, deskPage, takeoutPage, demoPage, qqPage };
        foreach (var app in apps)
        {
            if (app != notesPage)
                app.BackRequested += ShowDesktop;
            app.ToastRequested += ShowToast;
        }
        notesPage.BackRequested += OnNotesBack;
        midnightPage.DraftsRequested += ShowNotesDrafts;
    }

    private void ShowNotesDrafts()
    {
        draftsFromMidnight = true;
        SetPage(notesPage);
        notesPage.OnShown();
    }

    private void OnNotesBack()
    {
        if (draftsFromMidnight)
        {
            draftsFromMidnight = false;
            SetPage(midnightPage);
            midnightPage.OnShown();
            return;
        }
        ShowDesktop();
    }

    /// <summary>去锁屏（手机"刚拿到手上"的样子；未读通知卡在这里刷）</summary>
    private void ShowLockScreen()
    {
        HideMenu();
        lockPage.Refresh();
        SetPage(lockPage);
    }

    /// <summary>回桌面（App 图标板；微信角标按最新未读数刷）</summary>
    private void ShowDesktop()
    {
        HideMenu();
        desktopPage.Refresh();
        SetPage(desktopPage);
    }

    /// <summary>桌面点某个图标：五个真 App 各自就位，其余进演示页</summary>
    private void LaunchApp(string id)
    {
        var def = PhoneData.App(id);
        if (def == null)
            return;

        switch (id)
        {
            case "wechat":
                ShowMain();
                break;
            case "music":
                musicPage.OnShown();
                SetPage(musicPage);
                break;
            case "album":
                albumPage.OnShown();
                SetPage(albumPage);
                break;
            case "mail":
                SetPage(mailPage);
                break;
            case "ai":
                SetPage(aiPage);
                aiPage.OnShown();
                break;
            case "notes":
                SetPage(midnightPage);
                midnightPage.OnShown();
                break;
            case "remembers":
                SetPage(remembersPage);
                remembersPage.OnShown();
                break;
            case "ledger":
                SetPage(ledgerPage);
                ledgerPage.OnShown();
                break;
            case "recorder":
                SetPage(recorderPage);
                recorderPage.OnShown();
                break;
            case "weather":
                SetPage(weatherPage);
                weatherPage.OnShown();
                break;
            case "qq":
                SetPage(qqPage);
                qqPage.OnShown();
                break;
            case "baidu":
                SetPage(searchPage);
                searchPage.OnShown();
                break;
            case "jobs":
                SetPage(jobsPage);
                jobsPage.OnShown();
                break;
            case "shop":
                SetPage(shopPage);
                shopPage.OnShown();
                break;
            case "desk":
                SetPage(deskPage);
                deskPage.OnShown();
                break;
            case "meituan":
                SetPage(takeoutPage);
                takeoutPage.OnShown();
                break;
            case "barsing":
                BarSingGame.Show(this);
                break;
            case "rainletter":
                RainLetterGame.Show(this);
                break;
            default:
                demoPage.Open(def);
                SetPage(demoPage);
                break;
        }
    }

    /// <summary>按当前联系人重建消息流</summary>
    private void RebuildChatRows()
    {
        DelayedEchoes.ReinjectNotes();
        foreach (var child in rows.GetChildren())
            child.QueueFree();
        messageIndex = 0;
        lastRowWasTimeInfo = false;
        HideQuickBar();
        HidePlusPanel();

        if (clearedChats.Contains(currentContact.Id))
        {
            rows.AddChild(MakeDivider(DataStore.Text("chat.cleared_toast")));
            return;
        }

        var chatData = currentChatData; // ShowChat 时已按当前会话加载好
        List<ChatMessageData> messages = chatData != null ? chatData.Messages : currentContact.Messages;

        var visible = new List<ChatMessageData>();
        foreach (var msg in messages)
        {
            // 幕门控（第十一章）：带 gateChoice 的消息要等章节把钥匙记进选择历史才渲染。
            // 一份聊天剧本演五天，没到那幕的消息不能提前让玩家看见。
            if (!string.IsNullOrEmpty(msg.GateChoice) && GameManager.Instance?.HasChoice(msg.GateChoice) != true)
                continue;
            visible.Add(msg);
        }

        string paceKey = currentContact.ActiveChatFile ?? currentContact.Id;
        bool shouldPace = !pacedChats.Contains(paceKey) && visible.Exists(NeedsPace);
        if (shouldPace)
        {
            pacedChats.Add(paceKey);
            StartPacedReveal(visible);
        }
        else
        {
            foreach (var msg in visible)
                rows.AddChild(MakeMessageRow(msg));
            AppendExtraMessages();
        }

        // 预设回复条：只在有数据、没用过、没清空的会话里浮出
        if (chatData?.QuickReplies is { Count: > 0 } && !usedQuickReplies.Contains(currentContact.Id))
            BuildQuickBar(chatData.QuickReplies);
    }

    private void AppendExtraMessages()
    {
        if (currentContact == null)
            return;
        if (extraMessages.TryGetValue(currentContact.Id, out var extra))
            foreach (var msg in extra)
                rows.AddChild(MakeMessageRow(msg));
    }

    private static bool NeedsPace(ChatMessageData msg) =>
        msg != null && (msg.Delay > 0.01f || msg.Typing || msg.Type == "recall");

    private void CancelPace()
    {
        paceToken++;
        pacing = false;
        paceSkip = false;
        HideTypingChip();
        if (paceSkipChip != null)
            paceSkipChip.Visible = false;
    }

    private void SkipPace()
    {
        if (!pacing)
            return;
        paceSkip = true;
        HideTypingChip();
    }

    /// <summary>先铺开不需要等待的旧消息，再按 JSON 的 delay / typing 一条条落下。</summary>
    private void StartPacedReveal(List<ChatMessageData> visible)
    {
        pacing = true;
        paceSkip = false;
        int token = ++paceToken;
        if (paceSkipChip != null)
            paceSkipChip.Visible = true;

        int i = 0;
        while (i < visible.Count && !NeedsPace(visible[i]))
        {
            rows.AddChild(MakeMessageRow(visible[i]));
            i++;
        }
        RevealNext(visible, i, token);
    }

    private void RevealNext(List<ChatMessageData> visible, int index, int token)
    {
        if (token != paceToken || closing || !IsInsideTree())
            return;
        if (index >= visible.Count)
        {
            pacing = false;
            HideTypingChip();
            if (paceSkipChip != null)
                paceSkipChip.Visible = false;
            AppendExtraMessages();
            ScrollToBottom();
            return;
        }

        var msg = visible[index];
        float wait = paceSkip ? 0f : Mathf.Clamp(msg.Delay > 0.01f ? msg.Delay : (msg.Typing ? 0.9f : 0.35f), 0f, 2.2f);
        if (GameSettings.Instance?.ReduceMotion == true)
            wait = Mathf.Min(wait, 0.12f);

        if (!paceSkip && msg.Typing)
            ShowTypingChip(currentContact?.Id);

        GetTree().CreateTimer(wait).Timeout += () =>
        {
            if (!GodotObject.IsInstanceValid(this) || token != paceToken || closing || !IsInsideTree())
                return;
            HideTypingChip();
            rows.AddChild(MakeMessageRow(msg));
            ScrollToBottom();
            RevealNext(visible, index + 1, token);
        };
    }

    // ==================== 搭建：聊天页 ====================

    private void BuildChatPage()
    {
        chatPage = new Control { MouseFilter = MouseFilterEnum.Stop };
        chatPage.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pageHost.AddChild(chatPage);

        // ---- 顶栏（返回 / 名字 / ···）----
        var header = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var headerStyle = new StyleBoxFlat
        {
            BgColor = HeaderBgColor,
            CornerRadiusTopLeft = 28,
            CornerRadiusTopRight = 28,
        };
        header.AddThemeStyleboxOverride("panel", headerStyle);
        header.AnchorRight = 1;
        header.OffsetBottom = 100;
        header.GrowHorizontal = GrowDirection.Both;
        chatPage.AddChild(header);

        // PanelContainer 会把子节点拉伸铺满，所以中间垫一层 Control 再做定位
        var headerBox = new Control { MouseFilter = MouseFilterEnum.Ignore };
        headerBox.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        header.AddChild(headerBox);

        var backBtn = MakeHeaderButton("‹", 44);
        backBtn.OffsetLeft = 20;
        backBtn.OffsetTop = 8;
        backBtn.OffsetRight = 84;
        backBtn.OffsetBottom = 92;
        backBtn.Pressed += ShowMain;
        headerBox.AddChild(backBtn);

        nameLabel = new Label
        {
            Text = "", // ShowChat 时按联系人填写（原来写死过一个占位名字）
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        nameLabel.AddThemeFontSizeOverride("font_size", 30);
        nameLabel.AddThemeColorOverride("font_color", HeaderTextColor);
        nameLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        nameLabel.OffsetLeft = 100;
        nameLabel.OffsetRight = -100;
        headerBox.AddChild(nameLabel);

        var moreBtn = MakeHeaderButton("···", 36);
        moreBtn.AnchorLeft = 1;
        moreBtn.AnchorRight = 1;
        moreBtn.OffsetLeft = -96;
        moreBtn.OffsetTop = 14;
        moreBtn.OffsetRight = -22;
        moreBtn.OffsetBottom = 86;
        moreBtn.GrowHorizontal = GrowDirection.Begin;
        moreBtn.Pressed += ToggleMenu;
        headerBox.AddChild(moreBtn);

        // 顶栏下沿细线
        var headerLine = new ColorRect { Color = new Color(0, 0, 0, 0.07f), MouseFilter = MouseFilterEnum.Ignore };
        headerLine.AnchorRight = 1;
        headerLine.OffsetTop = 100;
        headerLine.OffsetBottom = 102;
        headerLine.GrowHorizontal = GrowDirection.Both;
        chatPage.AddChild(headerLine);

        // ---- 消息滚动区 ----
        scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.AnchorRight = 1;
        scroll.AnchorBottom = 1;
        scroll.OffsetTop = 102;
        scroll.OffsetBottom = -104;
        scroll.GrowHorizontal = GrowDirection.Both;
        scroll.GrowVertical = GrowDirection.Both;
        chatPage.AddChild(scroll);

        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        pad.AddThemeConstantOverride("margin_left", 26);
        pad.AddThemeConstantOverride("margin_right", 26);
        // 顶部留白加大：给"往上滑"提示气泡腾位置，让它浮在空白里、永远不压住消息文字
        pad.AddThemeConstantOverride("margin_top", 64);
        pad.AddThemeConstantOverride("margin_bottom", 28);
        scroll.AddChild(pad);

        rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 16);
        pad.AddChild(rows);

        scroll.GetVScrollBar().ValueChanged += OnScrolled;

        // ---- 底部输入栏（装饰）----
        var footerLine = new ColorRect { Color = new Color(0, 0, 0, 0.07f), MouseFilter = MouseFilterEnum.Ignore };
        footerLine.AnchorTop = 1;
        footerLine.AnchorRight = 1;
        footerLine.AnchorBottom = 1;
        footerLine.OffsetTop = -104;
        footerLine.OffsetBottom = -102;
        footerLine.GrowHorizontal = GrowDirection.Both;
        footerLine.GrowVertical = GrowDirection.Begin;
        chatPage.AddChild(footerLine);

        var footer = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var footerStyle = new StyleBoxFlat
        {
            BgColor = HeaderBgColor,
            // 底部圆角交给手机框内的"放下手机"横条，这里做方角衔接
        };
        footer.AddThemeStyleboxOverride("panel", footerStyle);
        footer.AnchorTop = 1;
        footer.AnchorRight = 1;
        footer.AnchorBottom = 1;
        footer.OffsetTop = -102;
        footer.GrowHorizontal = GrowDirection.Both;
        footer.GrowVertical = GrowDirection.Begin;
        chatPage.AddChild(footer);

        var footerRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        footerRow.AddThemeConstantOverride("separation", 16);
        footer.AddChild(UiKit.WrapMargin(footerRow, 24, 18, 24, 18));

        // ＋ 圆圈按钮：弹出微信式功能面板
        var plusBtn = new Button
        {
            Text = "＋",
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(64, 64),
        };
        var plusNormal = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.92f) };
        plusNormal.SetCornerRadiusAll(32);
        var plusHover = new StyleBoxFlat { BgColor = new Color(0.92f, 0.92f, 0.93f) };
        plusHover.SetCornerRadiusAll(32);
        var plusPressed = new StyleBoxFlat { BgColor = new Color(0.85f, 0.85f, 0.87f) };
        plusPressed.SetCornerRadiusAll(32);
        plusBtn.AddThemeStyleboxOverride("normal", plusNormal);
        plusBtn.AddThemeStyleboxOverride("hover", plusHover);
        plusBtn.AddThemeStyleboxOverride("pressed", plusPressed);
        plusBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        plusBtn.AddThemeFontSizeOverride("font_size", 34);
        plusBtn.AddThemeColorOverride("font_color", new Color(0.3f, 0.3f, 0.33f));
        plusBtn.Pressed += TogglePlusPanel;
        footerRow.AddChild(plusBtn);

        // 输入框：真能打字（回车 = 发送）
        inputField = new LineEdit
        {
            PlaceholderText = DataStore.Text("chat.input_placeholder"),
            MouseFilter = MouseFilterEnum.Stop,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 64),
            ContextMenuEnabled = false,
            ShortcutKeysEnabled = true,
        };
        inputNormalStyle = new StyleBoxFlat { BgColor = new Color(0.96f, 0.96f, 0.97f) };
        inputNormalStyle.SetCornerRadiusAll(10);
        inputNormalStyle.SetBorderWidthAll(1);
        inputNormalStyle.BorderColor = new Color(0.85f, 0.85f, 0.87f, 0.5f);
        inputNormalStyle.ContentMarginLeft = 20;
        inputNormalStyle.ContentMarginRight = 20;
        inputNormalStyle.ContentMarginTop = 12;
        inputNormalStyle.ContentMarginBottom = 12;
        inputField.AddThemeStyleboxOverride("normal", inputNormalStyle);
        inputField.AddThemeStyleboxOverride("focus", inputNormalStyle);
        inputField.AddThemeStyleboxOverride("read_only", inputNormalStyle);
        inputField.AddThemeFontSizeOverride("font_size", 26);
        inputField.AddThemeFontSizeOverride("font_placeholder_size", 26);
        inputField.AddThemeColorOverride("font_color", TextColor);
        inputField.AddThemeColorOverride("font_placeholder_color", new Color(0.62f, 0.62f, 0.65f));
        inputField.AddThemeColorOverride("caret_color", TextColor);
        inputField.AddThemeColorOverride("selection_color", new Color(0.585f, 0.925f, 0.41f, 0.35f));
        inputField.TextSubmitted += _ => SendFromInput();
        // 只读会话里点输入框：不弹键盘，只轻轻提醒一句（第六章"手滑"用）
        inputField.GuiInput += ev =>
        {
            if (ActiveReadOnly && ev is InputEventMouseButton mb && mb.Pressed
                && !string.IsNullOrEmpty(currentChatData?.ReadOnlyToast))
                ShowToast(currentChatData.ReadOnlyToast);
        };
        footerRow.AddChild(inputField);

        // 发送按钮
        var sendBtn = new Button
        {
            Text = DataStore.Text("common.send"),
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(106, 52),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        var sendNormal = new StyleBoxFlat { BgColor = MyBubbleColor };
        sendNormal.SetCornerRadiusAll(10);
        var sendHover = new StyleBoxFlat { BgColor = new Color(0.65f, 0.95f, 0.48f) };
        sendHover.SetCornerRadiusAll(10);
        var sendPressed = new StyleBoxFlat { BgColor = new Color(0.5f, 0.82f, 0.35f) };
        sendPressed.SetCornerRadiusAll(10);
        sendBtn.AddThemeStyleboxOverride("normal", sendNormal);
        sendBtn.AddThemeStyleboxOverride("hover", sendHover);
        sendBtn.AddThemeStyleboxOverride("pressed", sendPressed);
        sendBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        sendBtn.AddThemeFontSizeOverride("font_size", 26);
        sendBtn.AddThemeColorOverride("font_color", new Color(0.05f, 0.3f, 0.06f));
        sendBtn.Pressed += SendFromInput;
        footerRow.AddChild(sendBtn);

        // ---- ＋ 功能面板（默认隐藏，弹出在输入栏上方）----
        plusPanel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        var plusPanelStyle = new StyleBoxFlat { BgColor = new Color(0.955f, 0.955f, 0.965f) };
        plusPanelStyle.BorderWidthTop = 1;
        plusPanelStyle.BorderColor = new Color(0, 0, 0, 0.07f);
        plusPanel.AddThemeStyleboxOverride("panel", plusPanelStyle);
        plusPanel.AnchorTop = 1;
        plusPanel.AnchorRight = 1;
        plusPanel.AnchorBottom = 1;
        plusPanel.OffsetTop = -102 - 190;
        plusPanel.OffsetBottom = -102;
        plusPanel.GrowHorizontal = GrowDirection.Both;
        plusPanel.GrowVertical = GrowDirection.Begin;
        plusPanel.Visible = false;
        chatPage.AddChild(plusPanel);

        var plusGrid = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        plusGrid.AddThemeConstantOverride("separation", 26);
        plusPanel.AddChild(UiKit.WrapMargin(plusGrid, 36, 40, 36, 40));
        AddPlusItem(plusGrid, DataStore.Text("chat.plus_album"));
        AddPlusItem(plusGrid, DataStore.Text("chat.plus_camera"));
        AddPlusItem(plusGrid, DataStore.Text("chat.plus_location"));
        AddPlusItem(plusGrid, DataStore.Text("chat.plus_redpack"));

        // ---- 预设回复条（默认隐藏，浮在输入栏上方）----
        var quickBack = new ColorRect
        {
            Name = "QuickBarBack",
            Color = new Color(0.93f, 0.93f, 0.94f, 0.96f),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        quickBack.AnchorTop = 1;
        quickBack.AnchorRight = 1;
        quickBack.AnchorBottom = 1;
        quickBack.OffsetTop = -102 - 400;
        quickBack.OffsetBottom = -102;
        quickBack.GrowHorizontal = GrowDirection.Both;
        quickBack.GrowVertical = GrowDirection.Begin;
        chatPage.AddChild(quickBack);
        quickBar = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        quickBar.AddThemeConstantOverride("separation", 12);
        quickBar.AnchorTop = 1;
        quickBar.AnchorRight = 1;
        quickBar.AnchorBottom = 1;
        quickBar.OffsetLeft = 24;
        quickBar.OffsetTop = -102 - 380;
        quickBar.OffsetRight = -24;
        quickBar.OffsetBottom = -114;
        quickBar.GrowHorizontal = GrowDirection.Both;
        quickBar.GrowVertical = GrowDirection.Begin;
        quickBar.Visible = false;
        chatPage.AddChild(quickBar);

        // ---- "对方正在输入…"指示（默认隐藏，浮在输入栏上方靠左）----
        typingChip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var typingStyle = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.95f) };
        typingStyle.SetCornerRadiusAll(16);
        typingStyle.ContentMarginLeft = 18;
        typingStyle.ContentMarginRight = 18;
        typingStyle.ContentMarginTop = 10;
        typingStyle.ContentMarginBottom = 10;
        typingChip.AddThemeStyleboxOverride("panel", typingStyle);
        typingChip.AnchorTop = 1;
        typingChip.AnchorBottom = 1;
        typingChip.OffsetLeft = 26;
        typingChip.OffsetTop = -106 - 50;
        typingChip.OffsetBottom = -106;
        typingChip.GrowVertical = GrowDirection.Begin;
        typingChip.Visible = false;
        chatPage.AddChild(typingChip);
        var typingLabel = new Label { Text = DataStore.Text("chat.typing"), MouseFilter = MouseFilterEnum.Ignore };
        typingLabel.AddThemeFontSizeOverride("font_size", 22);
        typingLabel.AddThemeColorOverride("font_color", new Color(0.45f, 0.45f, 0.5f));
        typingChip.AddChild(typingLabel);

        paceSkipChip = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, Visible = false };
        var skipStyle = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.92f) };
        skipStyle.SetCornerRadiusAll(14);
        skipStyle.ContentMarginLeft = 16;
        skipStyle.ContentMarginRight = 16;
        skipStyle.ContentMarginTop = 8;
        skipStyle.ContentMarginBottom = 8;
        paceSkipChip.AddThemeStyleboxOverride("panel", skipStyle);
        paceSkipChip.AnchorLeft = 0.5f;
        paceSkipChip.AnchorRight = 0.5f;
        paceSkipChip.AnchorTop = 1;
        paceSkipChip.AnchorBottom = 1;
        paceSkipChip.OffsetLeft = -150;
        paceSkipChip.OffsetRight = 150;
        paceSkipChip.OffsetTop = -168;
        paceSkipChip.OffsetBottom = -128;
        paceSkipChip.GrowHorizontal = GrowDirection.Both;
        paceSkipChip.GrowVertical = GrowDirection.Begin;
        var skipLabel = new Label
        {
            Text = DataStore.Text("chat.pace_skip"),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        skipLabel.AddThemeFontSizeOverride("font_size", 20);
        skipLabel.AddThemeColorOverride("font_color", new Color(0.40f, 0.40f, 0.46f));
        paceSkipChip.AddChild(skipLabel);
        paceSkipChip.GuiInput += e =>
        {
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                AcceptEvent();
                SkipPace();
            }
        };
        chatPage.AddChild(paceSkipChip);

        voicePlayer = new AudioStreamPlayer { VolumeDb = -8f };
        chatPage.AddChild(voicePlayer);

        // ---- "往上滑"提示 ----
        hintChip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var hintStyle = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.88f) };
        hintStyle.SetCornerRadiusAll(14);
        hintStyle.ContentMarginLeft = 16;
        hintStyle.ContentMarginRight = 16;
        hintStyle.ContentMarginTop = 8;
        hintStyle.ContentMarginBottom = 8;
        hintChip.AddThemeStyleboxOverride("panel", hintStyle);
        hintChip.AnchorLeft = 0.5f;
        hintChip.AnchorRight = 0.5f;
        hintChip.OffsetLeft = -175;
        hintChip.OffsetTop = 116;
        hintChip.OffsetRight = 175;
        hintChip.OffsetBottom = 162;
        hintChip.GrowHorizontal = GrowDirection.Both;
        chatPage.AddChild(hintChip);
        var hintLabel = new Label
        {
            Text = DataStore.Text("chat.scroll_hint"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        hintLabel.AddThemeFontSizeOverride("font_size", 22);
        hintLabel.AddThemeColorOverride("font_color", new Color(0.42f, 0.42f, 0.45f));
        hintChip.AddChild(hintLabel);

        // ---- ··· 下拉菜单（默认隐藏）----
        menuCatcher = new ColorRect { Color = new Color(0, 0, 0, 0f), MouseFilter = MouseFilterEnum.Stop };
        menuCatcher.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        menuCatcher.GuiInput += e => { if (e is InputEventMouseButton m && m.Pressed) HideMenu(); };
        menuCatcher.Visible = false;
        chatPage.AddChild(menuCatcher);

        menuPanel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        var menuStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.29f, 0.29f, 0.31f, 0.96f),
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
        };
        menuStyle.ShadowColor = new Color(0, 0, 0, 0.3f);
        menuStyle.ShadowSize = 10;
        menuStyle.ShadowOffset = new Vector2(0, 3);
        menuPanel.AddThemeStyleboxOverride("panel", menuStyle);
        menuPanel.AnchorLeft = 1;
        menuPanel.AnchorRight = 1;
        menuPanel.OffsetLeft = -252;
        menuPanel.OffsetTop = 108;
        menuPanel.OffsetRight = -18;
        menuPanel.OffsetBottom = 108 + 3 * 78 + 12;
        menuPanel.GrowHorizontal = GrowDirection.Begin;
        menuPanel.Visible = false;
        chatPage.AddChild(menuPanel);

        var menuBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        menuBox.AddThemeConstantOverride("separation", 0);
        menuPanel.AddChild(UiKit.WrapMargin(menuBox, 0, 6, 0, 6));

        AddMenuItem(menuBox, DataStore.Text("chat.menu_call"), () =>
        {
            HideMenu();
            ShowToast(DataStore.Text("chat.menu_call_toast"));
        });
        AddMenuItem(menuBox, DataStore.Text("chat.menu_clear"), () =>
        {
            HideMenu();
            clearedChats.Add(currentContact.Id);
            RebuildChatRows();
            ShowToast(DataStore.Text("chat.cleared_toast"));
        });
        AddMenuItem(menuBox, DataStore.Text("chat.menu_close"), () =>
        {
            HideMenu();
            Close();
        });
    }

    /// <summary>顶栏按钮（返回 / ···）：透明底、可点</summary>
    private static Button MakeHeaderButton(string text, int fontSize)
    {
        var btn = new Button
        {
            Text = text,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        btn.AddThemeFontSizeOverride("font_size", fontSize);
        btn.AddThemeColorOverride("font_color", HeaderTextColor);
        var empty = new StyleBoxEmpty();
        btn.AddThemeStyleboxOverride("normal", empty);
        btn.AddThemeStyleboxOverride("hover", empty);
        btn.AddThemeStyleboxOverride("focus", empty);
        return btn;
    }

    /// <summary>下拉菜单里的一行</summary>
    private static void AddMenuItem(VBoxContainer box, string text, Action onClick)
    {
        if (box.GetChildCount() > 0)
        {
            var line = new ColorRect { Color = new Color(1, 1, 1, 0.12f), MouseFilter = MouseFilterEnum.Ignore };
            line.CustomMinimumSize = new Vector2(0, 1);
            box.AddChild(line);
        }

        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 78),
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        btn.AddThemeFontSizeOverride("font_size", 28);
        btn.AddThemeColorOverride("font_color", Colors.White);
        var empty = new StyleBoxEmpty();
        var pressed = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.12f) };
        btn.AddThemeStyleboxOverride("normal", empty);
        btn.AddThemeStyleboxOverride("hover", empty);
        btn.AddThemeStyleboxOverride("focus", empty);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.Pressed += onClick;
        box.AddChild(btn);
    }

    private void ToggleMenu()
    {
        bool show = !menuPanel.Visible;
        menuPanel.Visible = show;
        menuCatcher.Visible = show;
    }

    private void HideMenu()
    {
        menuPanel.Visible = false;
        menuCatcher.Visible = false;
    }

    // ==================== 搭建：主框架 / 朋友圈 / toast ====================

    private void BuildMainPage(ContactsData contacts)
    {
        mainPage = new WeChatMainPage();
        mainPage.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pageHost.AddChild(mainPage);
        mainPage.Build(contacts);

        mainPage.ContactSelected += id =>
        {
            // 查的是"此刻的名单"（contactsData），不是"打开手机那一刻的名单"：
            // 第十八轮玩家可以在手机里亲手加好友，新加的人会出现在列表里，
            // 但旧列表容器里没有他——照着旧容器查就是"点她那一行没反应"。
            var c = contactsData?.Contacts?.Find(x => x.Id == id);
            if (c != null) ShowChat(c);
        };
        mainPage.PageOpened += key =>
        {
            GameManager.Instance?.MarkPageSeen(key); // 第十五轮：进过这个页面，列表上的写死角标就消
            if (key == "subscriptions") SetPage(subscriptionsPage);
            else if (key == "steps") SetPage(stepsPage);
            else if (key == "newfriends")
            {
                newFriendsPage?.Refresh(); // 每次进去都按最新存档重画一遍
                SetPage(newFriendsPage);
            }
        };
        mainPage.MomentsOpened += () =>
        {
            GameManager.Instance?.MarkPageSeen("moments"); // 朋友圈红点：看过就消
            SetPage(momentsPage);
        };
        mainPage.ToastRequested += ShowToast;
        mainPage.Visible = false;
    }

    private void BuildMomentsPage()
    {
        momentsPage = new MomentsPage();
        momentsPage.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pageHost.AddChild(momentsPage);
        momentsPage.Build(WeChatData.LoadMoments());
        momentsPage.BackPressed += ShowMain;
        momentsPage.ToastRequested += ShowToast; // F7：发表面板的"没什么想说的"提示走全局 toast
        momentsPage.Visible = false;
    }

    /// <summary>订阅号消息 / 微信运动两个可点开的系统页（第九轮）</summary>
    private void BuildSystemPages()
    {
        var data = WeChatData.LoadSystem();

        subscriptionsPage = new SubscriptionsPage();
        subscriptionsPage.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pageHost.AddChild(subscriptionsPage);
        subscriptionsPage.Build(data);
        subscriptionsPage.BackPressed += ShowMain;
        subscriptionsPage.ToastRequested += ShowToast;
        subscriptionsPage.Visible = false;

        stepsPage = new StepsRankingPage();
        stepsPage.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pageHost.AddChild(stepsPage);
        stepsPage.Build(data);
        stepsPage.BackPressed += ShowMain;
        stepsPage.ToastRequested += ShowToast;
        stepsPage.Visible = false;

        // 「新的朋友」：谁在等着被添加，全看 contacts.json + 存档里的关系账
        newFriendsPage = new NewFriendsPage();
        newFriendsPage.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pageHost.AddChild(newFriendsPage);
        newFriendsPage.Build();
        newFriendsPage.BackPressed += ShowMain;
        newFriendsPage.ToastRequested += ShowToast;
        newFriendsPage.FriendAdded += OnFriendAdded;
        newFriendsPage.Visible = false;
    }

    /// <summary>
    /// 玩家按下"添加到通讯录"之后：重取一次联系人表（LoadContacts 会把刚加上的人放行），
    /// 再让会话列表和通讯录都照新名单重画——新朋友当场出现在列表顶端、挂着红点。
    /// </summary>
    private void OnFriendAdded(string id)
    {
        GD.Print($"[微信] 已添加到通讯录：{id}");
        contactsData = WeChatData.LoadContacts();
        mainPage?.RefreshSessions(contactsData);
        mainPage?.RefreshContacts(contactsData);
    }

    private void BuildToast()
    {
        toastChip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var style = new StyleBoxFlat { BgColor = new Color(0.08f, 0.08f, 0.09f, 0.82f) };
        style.SetCornerRadiusAll(12);
        style.ContentMarginLeft = 28;
        style.ContentMarginRight = 28;
        style.ContentMarginTop = 16;
        style.ContentMarginBottom = 16;
        toastChip.AddThemeStyleboxOverride("panel", style);
        toastChip.AnchorLeft = 0.5f;
        toastChip.AnchorTop = 0.5f;
        toastChip.AnchorRight = 0.5f;
        toastChip.AnchorBottom = 0.5f;
        toastChip.OffsetLeft = -220;
        toastChip.OffsetTop = -70;
        toastChip.OffsetRight = 220;
        toastChip.OffsetBottom = 70;
        toastChip.GrowHorizontal = GrowDirection.Both;
        toastChip.GrowVertical = GrowDirection.Both;
        toastChip.Visible = false;
        pageHost.AddChild(toastChip);

        toastLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        toastLabel.AddThemeFontSizeOverride("font_size", 24);
        toastLabel.AddThemeColorOverride("font_color", Colors.White);
        toastChip.AddChild(toastLabel);
    }

    /// <summary>居中小提示：淡入 → 停 1.8 秒 → 淡出</summary>
    private void ShowToast(string text)
    {
        toastLabel.Text = text;
        toastChip.Visible = true;
        toastChip.Modulate = new Color(1, 1, 1, 0);

        toastTween?.Kill();
        toastTween = CreateTween();
        toastTween.TweenProperty(toastChip, "modulate:a", 1f, 0.15);
        toastTween.TweenInterval(1.8);
        toastTween.TweenProperty(toastChip, "modulate:a", 0f, 0.3);
        toastTween.TweenCallback(Callable.From(() => toastChip.Visible = false));
    }

    // ==================== 动画 / 输入 ====================

    /// <summary>入场动画（等一帧布局完成后再滑，避免位置跳动）</summary>
    private async void PlayEnterAnimation()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInsideTree() || closing)
            return;

        var targetPos = phonePanel.Position;
        phonePanel.Position = targetPos + new Vector2(0, 60);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(this, "modulate:a", 1f, 0.25);
        tween.TweenProperty(phonePanel, "position", targetPos, 0.4)
             .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    /// <summary>滚到底部（要等两帧：容器排完版滚动条才知道有多长）</summary>
    private async void ScrollToBottom()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInsideTree() || closing)
            return;
        scroll.ScrollVertical = (int)scroll.GetVScrollBar().MaxValue;
    }

    // ==================== 幽灵打字（第六章"手滑"） ====================

    /// <summary>已经表演过幽灵打字的会话（每个会话只演一次）</summary>
    private static readonly HashSet<string> ghostPlayedChats = new();

    /// <summary>
    /// 幽灵打字：输入框自己一个字一个字打出「最近还好吗」，
    /// 停一会儿，再一个字一个字删掉——像玩家的手自己动了。
    /// 只在带 ghostTyping 数据的会话里演，且每个会话只演一次。
    ///
    /// 【第十一轮 B3】以前只是往输入框里塞字，玩家很容易看不见。
    /// 现在加了三样东西：①冷蓝的"不是我的字"配色 + 输入框发亮，
    /// ②整条输入栏一下一下地呼吸，③每敲一个字都有一记很轻的键盘声。
    /// </summary>
    private void MaybePlayGhostTyping()
    {
        var drafts = GhostDrafts();
        if (drafts.Count == 0 || ghostPlayedChats.Contains(currentContact.Id))
            return;
        ghostPlayedChats.Add(currentContact.Id);

        string cid = currentContact.Id;
        ghostTween?.Kill();
        var tw = CreateTween();
        ghostTween = tw;

        for (int i = 0; i < drafts.Count; i++)
            AppendGhostDraft(tw, drafts[i], cid, first: i == 0);
    }

    /// <summary>
    /// 把"打了又删"的剧本收成一张清单：
    /// 单条 ghostTyping（第六章那份旧聊天）和多条 drafts（第十章的三条草稿）走同一条路。
    /// </summary>
    private List<GhostTypingData> GhostDrafts()
    {
        var list = new List<GhostTypingData>();
        var data = currentChatData;
        if (data == null)
            return list;
        if (data.Drafts is { Count: > 0 })
            list.AddRange(data.Drafts.FindAll(d => d != null && !string.IsNullOrEmpty(d.Text)));
        else if (data.GhostTyping != null && !string.IsNullOrEmpty(data.GhostTyping.Text))
            list.Add(data.GhostTyping);
        return list;
    }

    /// <summary>往 tween 上接一条"打字 → 停 → 逐字删掉"。first = 这一串里的第一条（要先给玩家留神的时间）</summary>
    private void AppendGhostTweenTail(Tween tw, GhostTypingData g, string cid)
    {
        tw.TweenCallback(Callable.From(ExitGhostMode));
        if (!string.IsNullOrEmpty(g.AfterToast))
        {
            tw.TweenCallback(Callable.From(() =>
            {
                if (currentContact?.Id == cid && IsInsideTree())
                    ShowToast(g.AfterToast);
            }));
        }
    }

    private void AppendGhostDraft(Tween tw, GhostTypingData g, string cid, bool first)
    {
        if (first)
            tw.TweenInterval(g.StartDelay); // 先让玩家自己安静看一会儿聊天记录
        else
            tw.TweenInterval(Mathf.Max(0.6f, g.StartDelay * 0.45f)); // 下一条草稿之间不用重新等那么久

        // 开场先把视线拉到输入框：滚到底 + 输入栏亮起来
        tw.TweenCallback(Callable.From(() =>
        {
            if (currentContact?.Id != cid || !IsInsideTree())
                return;
            ScrollToBottom();
            EnterGhostMode();
        }));
        tw.TweenInterval(0.45);

        string full = g.Text;
        string shown = "";
        foreach (char ch in full)
        {
            shown += ch;
            string snapshot = shown;
            tw.TweenCallback(Callable.From(() =>
            {
                if (currentContact?.Id == cid && IsInsideTree())
                {
                    inputField.Text = snapshot;
                    // 每落一个字，一声很轻的键盘（第十一轮 B3）
                    AudioManager.Instance?.PlaySfx(AudioManager.SfxKeyboard, -16f, 0.14f);
                }
            }));
            tw.TweenInterval(g.TypeSpeed);
        }
        tw.TweenInterval(g.Hold); // 停多久写在数据里：最后一条草稿可以停得久一点
        for (int len = full.Length - 1; len >= 0; len--)
        {
            string snapshot = full.Substring(0, len);
            tw.TweenCallback(Callable.From(() =>
            {
                if (currentContact?.Id == cid && IsInsideTree())
                {
                    inputField.Text = snapshot;
                    // 删字：同一把键盘，更轻一点，像犹豫着往回退格
                    AudioManager.Instance?.PlaySfx(AudioManager.SfxKeyboard, -22f, 0.20f);
                }
            }));
            tw.TweenInterval(g.DeleteSpeed);
        }
        AppendGhostTweenTail(tw, g, cid);
    }

    /// <summary>进入"幽灵态"：输入框换成冷蓝配色 + 整条输入栏轻轻呼吸</summary>
    private void EnterGhostMode()
    {
        if (inputField == null || inputNormalStyle == null)
            return;

        var ghost = new StyleBoxFlat { BgColor = new Color(0.90f, 0.92f, 0.97f) };
        ghost.SetCornerRadiusAll(10);
        ghost.SetBorderWidthAll(2);
        ghost.BorderColor = new Color(0.52f, 0.60f, 0.86f, 0.85f);
        ghost.ContentMarginLeft = 20;
        ghost.ContentMarginRight = 20;
        ghost.ContentMarginTop = 12;
        ghost.ContentMarginBottom = 12;

        inputField.AddThemeStyleboxOverride("normal", ghost);
        inputField.AddThemeStyleboxOverride("focus", ghost);
        inputField.AddThemeStyleboxOverride("read_only", ghost);
        inputField.AddThemeColorOverride("font_color", GhostFont);
        inputField.AddThemeColorOverride("caret_color", GhostFont);

        // 呼吸：输入栏自己一明一暗；减弱动效只定在略淡，不脉冲
        ghostPulseTween?.Kill();
        if (GameSettings.Instance?.ReduceMotion == true)
        {
            inputField.Modulate = new Color(1f, 1f, 1f, 0.88f);
        }
        else
        {
            ghostPulseTween = CreateTween();
            ghostPulseTween.SetLoops(-1);
            ghostPulseTween.TweenProperty(inputField, "modulate:a", 0.80f, 0.45f)
                .SetTrans(Tween.TransitionType.Sine);
            ghostPulseTween.TweenProperty(inputField, "modulate:a", 1.0f, 0.45f)
                .SetTrans(Tween.TransitionType.Sine);
        }
    }

    /// <summary>退出"幽灵态"：把输入框的样子全部交还给玩家</summary>
    private void ExitGhostMode()
    {
        if (inputField == null || inputNormalStyle == null)
            return;

        ghostPulseTween?.Kill();
        ghostPulseTween = null;
        inputField.Modulate = Colors.White;
        inputField.AddThemeStyleboxOverride("normal", inputNormalStyle);
        inputField.AddThemeStyleboxOverride("focus", inputNormalStyle);
        inputField.AddThemeStyleboxOverride("read_only", inputNormalStyle);
        inputField.AddThemeColorOverride("font_color", TextColor);
        inputField.AddThemeColorOverride("caret_color", TextColor);
    }

    /// <summary>
    /// 手机框内底部横条：home 指示条 + "放下手机"按钮。
    /// 收起入口放进手机框里，手机外面的世界完全不可交互（第六轮反馈）。
    /// </summary>
    private void BuildBottomBar()
    {
        var bar = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.90f, 0.90f, 0.915f),
            CornerRadiusBottomLeft = 28,
            CornerRadiusBottomRight = 28,
        };
        style.BorderWidthTop = 1;
        style.BorderColor = new Color(0, 0, 0, 0.06f);
        bar.AddThemeStyleboxOverride("panel", style);
        bar.AnchorTop = 1;
        bar.AnchorRight = 1;
        bar.AnchorBottom = 1;
        bar.OffsetTop = -56;
        bar.GrowHorizontal = GrowDirection.Both;
        bar.GrowVertical = GrowDirection.Begin;
        phonePanel.AddChild(bar);

        var box = new Control { MouseFilter = MouseFilterEnum.Ignore };
        box.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        bar.AddChild(box);

        // home 指示条（真手机底部的那根小横线）
        var home = new ColorRect { Color = new Color(0, 0, 0, 0.18f), MouseFilter = MouseFilterEnum.Ignore };
        home.AnchorLeft = 0.5f;
        home.AnchorRight = 0.5f;
        home.OffsetLeft = -60;
        home.OffsetRight = 60;
        home.OffsetTop = 7;
        home.OffsetBottom = 11;
        home.GrowHorizontal = GrowDirection.Both;
        box.AddChild(home);

        var closeBtn = new Button
        {
            Text = DataStore.Text("chat.put_down"),
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        closeBtn.AddThemeFontSizeOverride("font_size", 22);
        closeBtn.AddThemeColorOverride("font_color", new Color(0.38f, 0.38f, 0.42f));
        var hover = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.06f) };
        hover.SetCornerRadiusAll(12);
        var pressed = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.12f) };
        pressed.SetCornerRadiusAll(12);
        closeBtn.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        closeBtn.AddThemeStyleboxOverride("hover", hover);
        closeBtn.AddThemeStyleboxOverride("pressed", pressed);
        closeBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        // 第十五轮：收起按钮挪到右下角，"主屏"小钮占左下角（中间留 home 指示条）
        closeBtn.AnchorLeft = 1f;
        closeBtn.AnchorRight = 1f;
        closeBtn.OffsetLeft = -180;
        closeBtn.OffsetRight = -20;
        closeBtn.OffsetTop = 15;
        closeBtn.OffsetBottom = 50;
        closeBtn.GrowHorizontal = GrowDirection.Begin;
        closeBtn.Pressed += Close;
        box.AddChild(closeBtn);

        // "主屏"小钮：任何页面一键回桌面（锁屏/桌面上不显示，SetPage 管）
        homeChip = new Button
        {
            Text = DataStore.Text("phone.home"),
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            Visible = false,
        };
        homeChip.AddThemeFontSizeOverride("font_size", 22);
        homeChip.AddThemeColorOverride("font_color", new Color(0.38f, 0.38f, 0.42f));
        homeChip.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        homeChip.AddThemeStyleboxOverride("hover", hover);
        homeChip.AddThemeStyleboxOverride("pressed", pressed);
        homeChip.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        homeChip.OffsetLeft = 20;
        homeChip.OffsetRight = 180;
        homeChip.OffsetTop = 15;
        homeChip.OffsetBottom = 50;
        homeChip.Pressed += ShowDesktop;
        box.AddChild(homeChip);
    }

    /// <summary>＋ 面板里的一格（演示版：点了弹提示）</summary>
    private void AddPlusItem(HBoxContainer grid, string name)
    {
        var btn = new Button
        {
            Text = name,
            CustomMinimumSize = new Vector2(112, 100),
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        var normal = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.95f) };
        normal.SetCornerRadiusAll(12);
        var hover = new StyleBoxFlat { BgColor = new Color(0.93f, 0.93f, 0.94f) };
        hover.SetCornerRadiusAll(12);
        var pressed = new StyleBoxFlat { BgColor = new Color(0.87f, 0.87f, 0.88f) };
        pressed.SetCornerRadiusAll(12);
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeFontSizeOverride("font_size", 26);
        btn.AddThemeColorOverride("font_color", new Color(0.32f, 0.32f, 0.36f));
        btn.Pressed += () => ShowToast(DataStore.Text("chat.plus_demo_toast", name));
        grid.AddChild(btn);
    }

    private void TogglePlusPanel()
    {
        if (ActiveReadOnly)
        {
            ShowToast(DataStore.Text("chat.readonly_plus_toast"));
            return;
        }
        plusPanel.Visible = !plusPanel.Visible;
    }

    private void HidePlusPanel()
    {
        if (plusPanel != null)
            plusPanel.Visible = false;
    }

    /// <summary>
    /// 只读会话（第九轮 / 第十轮扩展）：实验群围观、文件传输助手、第六章的旧聊天——
    /// 输入框禁言，发送和＋面板改成 toast，聊天记录保持纯观赏。
    /// 第十轮起剧本级 readOnly 时，占位文字和点按 toast 都可以从 JSON 取。
    /// </summary>
    private void ApplyReadOnlyMode(ContactData contact)
    {
        bool readOnly = ActiveReadOnly;
        inputField.Editable = !readOnly;
        if (!readOnly)
        {
            inputField.PlaceholderText = DataStore.Text("chat.input_placeholder");
            return;
        }
        if (contact.Kind == "group")
            inputField.PlaceholderText = DataStore.Text("chat.readonly_group_placeholder");
        else if (!string.IsNullOrEmpty(currentChatData?.ReadOnlyHint))
            inputField.PlaceholderText = currentChatData.ReadOnlyHint;
        else
            inputField.PlaceholderText = DataStore.Text("chat.readonly_placeholder");
    }

    /// <summary>输入框/发送按钮：把文字作为我的气泡发出去（自由输入不影响数值）</summary>
    private void SendFromInput()
    {
        if (ActiveReadOnly)
        {
            if (currentContact.Kind == "group")
                ShowToast(DataStore.Text("chat.readonly_group_toast"));
            else if (!string.IsNullOrEmpty(currentChatData?.ReadOnlyToast))
                ShowToast(currentChatData.ReadOnlyToast);
            else
                ShowToast(DataStore.Text("chat.readonly_toast"));
            return;
        }

        string text = inputField.Text.Trim();
        if (text.Length == 0)
        {
            ShowToast(DataStore.Text("chat.empty_input_toast"));
            return;
        }

        inputField.Text = "";
        HidePlusPanel();
        AppendMessage(new ChatMessageData { Sender = "me", Text = text });
        // 第二十四轮 F20：自由打字也算"真的发出去过一句话"——
        // 第十章的推进判定走 WasQuickReplyUsed，v1.2 加自由输入时漏了记账，
        // 结果玩家用键盘发的消息不算数，主线永远不推进。预设/自由从此同权。
        usedQuickReplies.Add(currentContact.Id);
        SchedulePersonaReply(currentContact.Id, text);
    }

    // ==================== 人设回复引擎 ====================

    /// <summary>"对方正在输入…"指示</summary>
    private void ShowTypingChip(string contactId)
    {
        if (currentContact?.Id == contactId && !closing && quickBar is { Visible: false })
        {
            if (contactId == "jie" && typingChip.GetChildCount() > 0 && typingChip.GetChild(0) is Label typingLabel)
                typingLabel.Text = DelayedEchoes.TypingHint();
            typingChip.Visible = true;
        }
    }

    private void HideTypingChip()
    {
        if (typingChip != null)
            typingChip.Visible = false;
    }

    /// <summary>
    /// 人设回复引擎入口：把玩家消息交给 ReplyEngine 按关键词归类挑话，
    /// 按人设延迟回复（金艮秒回、导师隔半天），回复前亮出"对方正在输入…"。
    /// 手机就算已经放下，回复也会先落到会话数据里，下次打开照还在。
    /// 回复不影响好感/勇气——数值仍由剧情选择控制，防止刷分。
    /// </summary>
    private void SchedulePersonaReply(string contactId, string text)
    {
        if (!ReplyEngine.HasProfile(contactId))
            return;
        var decision = ReplyEngine.OnPlayerMessage(contactId, text);
        if (decision == null)
            return;

        // 回复温度的前导词（暖：她随即应一声 / 冷：她慢半拍才搭理）：
        // 比主回复先落一条，语气和主回复怎么接都由人设说了算。
        if (!string.IsNullOrEmpty(decision.PreLine))
        {
            float preDelay = Mathf.Max(0.15f, decision.PreDelay);
            GetTree().CreateTimer(preDelay).Timeout += () =>
            {
                var pre = new ChatMessageData { Sender = "other", Text = decision.PreLine };
                StoreIncoming(contactId, pre);
                if (!GodotObject.IsInstanceValid(this))
                    return;
                if (currentContact != null && currentContact.Id == contactId && !closing)
                {
                    rows.AddChild(MakeMessageRow(pre));
                    ScrollToBottom();
                }
            };
        }

        float delay = Mathf.Max(0.6f, decision.Delay);

        // 回复前先亮"对方正在输入…"；回复慢的人设只在最后 3 秒亮，更像真的在打字
        float typingAt = delay > 4.5f ? delay - 3.0f : 0.2f;
        GetTree().CreateTimer(typingAt).Timeout += () =>
        {
            if (GodotObject.IsInstanceValid(this))
                ShowTypingChip(contactId);
        };

        GetTree().CreateTimer(delay).Timeout += () =>
        {
            var msg = new ChatMessageData { Sender = "other", Text = decision.Line };
            StoreIncoming(contactId, msg); // 数据先落库（static），手机关了也不丢

            if (!GodotObject.IsInstanceValid(this))
                return;
            HideTypingChip();
            if (currentContact != null && currentContact.Id == contactId && !closing)
            {
                rows.AddChild(MakeMessageRow(msg));
                ScrollToBottom();
            }
        };
    }

    /// <summary>
    /// 往会话记录里补一条消息（只动 static 数据；UI 由调用方按需刷新）。
    /// 返回"是否真的落库"——带 LiveEventId 的消息天然去重（补投递不会重复落库/重复计数）。
    /// </summary>
    internal static bool StoreIncoming(string contactId, ChatMessageData msg)
    {
        if (!extraMessages.TryGetValue(contactId, out var list))
        {
            list = new List<ChatMessageData>();
            extraMessages[contactId] = list;
        }
        if (!string.IsNullOrEmpty(msg.LiveEventId))
        {
            foreach (var m in list)
            {
                if (m.LiveEventId == msg.LiveEventId)
                    return false; // 这条动态事件早就投过了
            }
        }
        list.Add(msg);
        ReplyEngine.NoteContactMessage(contactId); // 记下"她最近一次说话"（回复温度用）
        return true;
    }

    /// <summary>某会话在本局内新到的最新一条文字消息预览（"我：xxx"/"xxx"；没有则返回空，会话列表用）</summary>
    internal static string LastMessagePreview(string contactId)
    {
        if (string.IsNullOrEmpty(contactId) || !extraMessages.TryGetValue(contactId, out var list))
            return "";
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var m = list[i];
            if (m.Type == "recall")
                return string.IsNullOrEmpty(m.Text) ? DataStore.Text("chat.recall_notice") : m.Text;
            if (m.Type == "voice")
                return DataStore.Text("chat.voice_preview");
            if (m.Type == "text" && !string.IsNullOrEmpty(m.Text))
                return m.Sender == "me" ? DataStore.Text("chat.me_prefix") + m.Text : m.Text;
        }
        return "";
    }

    /// <summary>
    /// 这个会话在本局里被点开过吗（第十八轮：第十章要判断"他真的去翻她了吗"）。
    /// 传联系人 id（jie）或会话文件名（ch10_jie）都算，章节脚本不用关心微信内部怎么匹配。
    /// </summary>
    public static bool WasChatOpened(string contactOrChatId) =>
        !string.IsNullOrEmpty(contactOrChatId) && openedChats.Contains(contactOrChatId);

    /// <summary>这个人身上的预设回复用过了吗 —— 也就是"他真的发出去过一句话"（数值已由 ChatOverlay 当场结算）</summary>
    public static bool WasQuickReplyUsed(string contactId) =>
        !string.IsNullOrEmpty(contactId) && usedQuickReplies.Contains(contactId);

    /// <summary>往当前会话追加一条消息（本局内重开手机也还在）</summary>
    private void AppendMessage(ChatMessageData msg)
    {
        if (!extraMessages.TryGetValue(currentContact.Id, out var list))
        {
            list = new List<ChatMessageData>();
            extraMessages[currentContact.Id] = list;
        }
        list.Add(msg);

        rows.AddChild(MakeMessageRow(msg));
        ScrollToBottom();
    }

    /// <summary>预设回复条：标题 + 若干候选回复（选哪条会影响好感/勇气 → 影响结局）</summary>
    private void BuildQuickBar(List<QuickReplyData> replies)
    {
        foreach (var child in quickBar.GetChildren())
            child.QueueFree();

        var title = new Label
        {
            Text = DataStore.Text("chat.quick_title"),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        title.AddThemeFontSizeOverride("font_size", 22);
        title.AddThemeColorOverride("font_color", new Color(0.45f, 0.45f, 0.5f));
        quickBar.AddChild(title);
        quickBar.AddChild(BuildTimingPills());

        foreach (var q in replies)
        {
            var chip = new Button
            {
                Text = q.Text,
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                SizeFlagsHorizontal = SizeFlags.ExpandFill, // 整条宽，单行居中（不开自动换行，避免被压成竖条）
                CustomMinimumSize = new Vector2(0, 56),
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            };
            var normal = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.97f) };
            normal.SetCornerRadiusAll(18);
            normal.SetBorderWidthAll(1);
            normal.BorderColor = new Color(0.34f, 0.42f, 0.58f, 0.35f);
            normal.ContentMarginLeft = 24;
            normal.ContentMarginRight = 24;
            normal.ContentMarginTop = 12;
            normal.ContentMarginBottom = 12;
            normal.ShadowColor = new Color(0, 0, 0, 0.12f);
            normal.ShadowSize = 6;
            normal.ShadowOffset = new Vector2(0, 2);
            var hover = (StyleBoxFlat)normal.Duplicate();
            hover.BgColor = new Color(0.93f, 0.95f, 0.99f);
            var pressedSb = (StyleBoxFlat)normal.Duplicate();
            pressedSb.BgColor = new Color(0.87f, 0.9f, 0.96f);
            chip.AddThemeStyleboxOverride("normal", normal);
            chip.AddThemeStyleboxOverride("hover", hover);
            chip.AddThemeStyleboxOverride("pressed", pressedSb);
            chip.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            chip.AddThemeFontSizeOverride("font_size", 24);
            chip.AddThemeColorOverride("font_color", new Color(0.34f, 0.42f, 0.58f));
            chip.Pressed += () => OnQuickReply(q);
            quickBar.AddChild(chip);
        }

        quickBar.Visible = true;
        var back = chatPage?.GetNodeOrNull<ColorRect>("QuickBarBack");
        if (back != null)
            back.Visible = true;
        if (scroll != null)
            scroll.OffsetBottom = -104 - 400;
        ScrollToBottom();
    }

    private Control BuildTimingPills()
    {
        selectedReplyTiming = string.IsNullOrEmpty(NarrativeLedger.Timing.DefaultTiming)
            ? "now"
            : NarrativeLedger.Timing.DefaultTiming;
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        var pills = NarrativeLedger.Timing.Pills;
        if (pills == null || pills.Count == 0)
        {
            pills = new List<NarrativeLedger.TimingPill>
            {
                new() { Id = "now", Label = "马上回" },
                new() { Id = "later", Label = "晚点回" },
                new() { Id = "read", Label = "已读不回" },
            };
        }
        var buttons = new List<Button>();
        foreach (var pill in pills)
        {
            var captured = pill;
            var btn = new Button
            {
                Text = pill.Label,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 40),
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            buttons.Add(btn);
            btn.Pressed += () =>
            {
                selectedReplyTiming = captured.Id;
                foreach (var other in buttons)
                    StyleTimingPill(other, other.Text == captured.Label);
            };
            StyleTimingPill(btn, pill.Id == selectedReplyTiming);
            row.AddChild(btn);
        }
        return row;
    }

    private static void StyleTimingPill(Button btn, bool on)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = on ? new Color(0.34f, 0.42f, 0.58f) : new Color(1, 1, 1, 0.92f),
            BorderColor = new Color(0.34f, 0.42f, 0.58f, 0.45f),
        };
        sb.SetCornerRadiusAll(16);
        sb.SetBorderWidthAll(1);
        btn.AddThemeStyleboxOverride("normal", sb);
        btn.AddThemeStyleboxOverride("hover", sb);
        btn.AddThemeStyleboxOverride("pressed", sb);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeFontSizeOverride("font_size", 18);
        btn.AddThemeColorOverride("font_color", on ? Colors.White : new Color(0.34f, 0.42f, 0.58f));
    }

    private void HideQuickBar()
    {
        if (quickBar == null)
            return;
        quickBar.Visible = false;
        var back = chatPage?.GetNodeOrNull<ColorRect>("QuickBarBack");
        if (back != null)
            back.Visible = false;
        if (scroll != null)
            scroll.OffsetBottom = -104;
        foreach (var child in quickBar.GetChildren())
            child.QueueFree();
    }

    /// <summary>
    /// 选了某条预设回复：发出去 → 加数值（飘字）→ 她隔一小会儿回一句。
    /// 数值进 GameManager，结局判定（好感/勇气档位）就会因此不同。
    /// </summary>
    private void OnQuickReply(QuickReplyData q)
    {
        usedQuickReplies.Add(currentContact.Id);
        HideQuickBar();
        HidePlusPanel();

        string timing = string.IsNullOrEmpty(selectedReplyTiming) ? "now" : selectedReplyTiming;
        string chatFile = currentContact.ActiveChatFile ?? currentContact.Id;
        NarrativeLedger.RecordTiming(chatFile, timing);
        if (!string.IsNullOrEmpty(currentContact.Id) && currentContact.Id != chatFile)
            NarrativeLedger.RecordTiming(currentContact.Id, timing);

        // 脚本回复也算"我发的消息"：连聊不重复演回复温度（新一轮判定用）
        ReplyEngine.NotePlayerMessage(currentContact.Id);

        string follow = NarrativeLedger.ResolveFollowup(chatFile, q.Text, timing, q.Reply);
        string divider = NarrativeLedger.TimingDivider(timing);
        float replyWait = timing == "later" ? 1.8f : timing == "read" ? 1.4f : 0.9f;

        void ApplyStats()
        {
            if (q.Affection != 0) GameManager.Instance.AddAffection(q.Affection);
            if (q.Courage != 0) GameManager.Instance.AddCourage(q.Courage);
            if (q.Affection != 0 || q.Courage != 0)
                DialogueManager.Instance?.ShowStatToast(q.Affection, q.Courage);
        }

        void DeliverFollowup()
        {
            if (!string.IsNullOrEmpty(divider))
            {
                var div = new ChatMessageData { Type = "divider", Text = divider };
                AppendMessage(div);
            }
            if (string.IsNullOrEmpty(follow))
                return;
            GetTree().CreateTimer(replyWait).Timeout += () =>
            {
                var msg = new ChatMessageData
                {
                    Sender = "other",
                    Text = follow,
                    SenderName = q.ReplySender,
                };
                StoreIncoming(currentContact.Id, msg);
                if (!IsInsideTree() || closing || currentContact == null)
                    return;
                rows.AddChild(MakeMessageRow(msg));
                ScrollToBottom();
            };
        }

        if (timing == "read")
        {
            NarrativeLedger.KeepDraft(
                $"draft_read_{chatFile}",
                "已读未回",
                q.Text,
                "刚才",
                "wechat_read");
            ApplyStats();
            DeliverFollowup();
            return;
        }

        // 第十九轮（F14）：预设回复不再凭空弹出——
        // 文字先逐字打进输入框，停半拍，再化成气泡飞出去。
        PlayInputTyping(q.Text, () =>
        {
            AppendMessage(new ChatMessageData { Sender = "me", Text = q.Text });
            ApplyStats();
            DeliverFollowup();
        });
    }

    /// <summary>
    /// 输入框打字演出（第十九轮 F14）：text 逐字打进输入框（每字一记很轻的键盘声），
    /// 停半拍，清空输入框，然后回调（气泡飞出去）。
    /// 和幽灵打字的区别：幽灵是"打了又删"的犹豫（冷蓝），这个是"打了就发"的笃定（普通暖色）。
    /// 演出期间输入框临时只读，玩家的抢点不会把演出搅乱；结束后恢复原状。
    /// </summary>
    private void PlayInputTyping(string text, Action onSent)
    {
        if (string.IsNullOrEmpty(text) || inputField == null)
        {
            onSent?.Invoke();
            return;
        }

        string cid = currentContact?.Id ?? "";
        bool wasEditable = inputField.Editable;
        inputField.Editable = false;
        inputField.Text = "";

        var tw = CreateTween();
        string shown = "";
        foreach (char ch in text)
        {
            shown += ch;
            string snapshot = shown;
            tw.TweenCallback(Callable.From(() =>
            {
                if (currentContact?.Id != cid || !IsInsideTree())
                    return;
                inputField.Text = snapshot;
                inputField.CaretColumn = snapshot.Length;
                AudioManager.Instance?.PlaySfx(AudioManager.SfxKeyboard, -18f, 0.14f);
            }));
            tw.TweenInterval(0.055);
        }
        tw.TweenInterval(0.38); // 按下发送前的最后一眼
        tw.TweenCallback(Callable.From(() =>
        {
            if (currentContact?.Id != cid || !IsInsideTree())
                return;
            inputField.Text = "";
            inputField.Editable = wasEditable;
            onSent?.Invoke();
        }));
    }

    /// <summary>玩家一滑动 → 提示气泡淡出（只触发一次）</summary>
    private void OnScrolled(double value)
    {
        if (!hintArmed || closing || !hintChip.Visible)
            return;

        var tween = CreateTween();
        tween.TweenProperty(hintChip, "modulate:a", 0f, 0.4);
        tween.TweenCallback(Callable.From(() => hintChip.Visible = false));
    }

    // ==================== 消息行生成 ====================

    private Control MakeMessageRow(ChatMessageData msg)
    {
        if (msg.Type == "divider")
        {
            lastRowWasTimeInfo = true;
            // 相对日期分隔线（第十八轮清遗留③）：带 rel 的按故事时钟现算
            // 「今天/昨天/周X/M月D日」，不再把"今天 22:07"写死在 JSON 里到处穿帮。
            return MakeDivider(msg.Rel.HasValue
                ? StoryClock.RelativeStampText(msg.Rel.Value, msg.Time)
                : msg.Text);
        }

        if (msg.Type == "recall")
            return MakeRecallRow(msg);

        // 每 3 条消息插入一个时间戳（模拟微信的时间显示；上一行已是分割线/时间戳就不叠）
        if (messageIndex > 0 && messageIndex % 3 == 0 && !lastRowWasTimeInfo)
        {
            rows.AddChild(MakeTimestamp());
            lastRowWasTimeInfo = true;
        }
        else
        {
            lastRowWasTimeInfo = false;
        }
        messageIndex++;

        bool mine = msg.Sender == "me";
        bool isGroup = currentContact != null && currentContact.Kind == "group";
        bool isSticker = msg.Type == "sticker"; // 第二十轮 F3：表情包无气泡无尾巴

        var row = new HBoxContainer();
        row.Name = "Row";
        row.AddThemeConstantOverride("separation", 0); // 间距做进尾巴控件里，保证尾巴贴着气泡
        row.MouseFilter = MouseFilterEnum.Ignore;

        Control avatar = mine
            ? MakePhotoAvatar(WeChatData.MyAvatarPath, 84)
            : isGroup && !string.IsNullOrEmpty(msg.SenderName)
                ? MakeGroupMemberAvatar(msg.SenderName, 84)
                : MakeContactAvatar(currentContact, 84);

        string bubbleText = msg.Text;
        if (msg.IsEcho && !string.IsNullOrEmpty(bubbleText) && !bubbleText.Contains("因你说过"))
            bubbleText += "\n（因你说过）";
        Control bubble = msg.Type == "image"
            ? MakeImageBubble(msg.Image)
            : isSticker
                ? MakeStickerBubble(msg.Image)
                : msg.Type == "voice"
                    ? MakeVoiceBubble(msg, mine)
                    : MakeTextBubble(bubbleText, mine);

        // 小尾巴：独立控件，紧贴气泡靠头像那一侧（不能放进气泡容器里，会被拉伸）
        // 表情包没有尾巴（微信大表情也是光秃秃贴着）
        Control tail = isSticker ? null : new BubbleTail(mine ? MyBubbleColor : HerBubbleColor, mine);

        if (mine)
        {
            // 我：气泡靠右，尾巴在气泡右侧，头像最右
            row.AddChild(MakeHorizontalExpander());
            row.AddChild(bubble);
            if (tail != null) row.AddChild(tail);
            row.AddChild(avatar);
        }
        else if (isGroup && !string.IsNullOrEmpty(msg.SenderName))
        {
            // 群聊：头像 + [昵称 / (尾巴+气泡)] 两列，昵称浮在气泡上方
            row.AddChild(avatar);
            var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            col.AddThemeConstantOverride("separation", 8);
            col.AddChild(MakeSenderName(msg.SenderName));
            var inner = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            inner.AddThemeConstantOverride("separation", 0);
            if (tail != null) inner.AddChild(tail);
            inner.AddChild(bubble);
            col.AddChild(inner);
            row.AddChild(col);
            row.AddChild(MakeHorizontalExpander());
        }
        else
        {
            // 对方：头像最左，尾巴在气泡左侧
            row.AddChild(avatar);
            if (tail != null) row.AddChild(tail);
            row.AddChild(bubble);
            row.AddChild(MakeHorizontalExpander());
        }
        return row;
    }

    /// <summary>群聊气泡上方的发言人昵称（微信式蓝灰小字；跟随微信备注，F17）</summary>
    private static Control MakeSenderName(string name)
    {
        var member = WeChatData.FindByName(name);
        string shown = member != null ? WeChatData.DisplayName(member) : name;
        var label = new Label { Text = shown, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", 22);
        label.AddThemeColorOverride("font_color", new Color(0.42f, 0.48f, 0.62f));
        var margin = UiKit.WrapMargin(label, 12, 0, 0, 0);
        return margin;
    }

    /// <summary>群成员头像：昵称能对上联系人就用 ta 的照片，否则首字色块</summary>
    private static Control MakeGroupMemberAvatar(string name, float size)
    {
        if (name == "我")
            return MakePhotoAvatar(WeChatData.MyAvatarPath, size);
        var member = WeChatData.FindByName(name);
        if (member != null)
            return MakeContactAvatar(member, size);
        var avatar = new InitialAvatar(name, size);
        avatar.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        return avatar;
    }

    /// <summary>撤回演出：先闪一下没发出去的话，再换成「对方撤回了一条消息」。</summary>
    private Control MakeRecallRow(ChatMessageData msg)
    {
        lastRowWasTimeInfo = true;
        string notice = string.IsNullOrEmpty(msg.Text) ? DataStore.Text("chat.recall_notice") : msg.Text;
        string key = (currentContact?.ActiveChatFile ?? currentContact?.Id ?? "") + "|" + (msg.RecallText ?? "") + "|" + notice;
        bool flash = !string.IsNullOrEmpty(msg.RecallText) && !recallPlayed.Contains(key);
        recallPlayed.Add(key);

        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 8);
        if (flash)
        {
            var ghost = MakeTextBubble(msg.RecallText, msg.Sender == "me");
            ghost.Modulate = new Color(1, 1, 1, 0.72f);
            var ghostRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            if (msg.Sender == "me")
            {
                ghostRow.AddChild(MakeHorizontalExpander());
                ghostRow.AddChild(ghost);
            }
            else
            {
                ghostRow.AddChild(ghost);
                ghostRow.AddChild(MakeHorizontalExpander());
            }
            box.AddChild(ghostRow);
            GetTree().CreateTimer(paceSkip ? 0.12 : 0.85).Timeout += () =>
            {
                if (!GodotObject.IsInstanceValid(this) || !GodotObject.IsInstanceValid(ghostRow))
                    return;
                ghostRow.QueueFree();
            };
        }
        box.AddChild(MakeDivider(notice));
        return box;
    }

    /// <summary>语音条：时长、波形、可展开转写。有音频文件就播，没有就只演波形。</summary>
    private Control MakeVoiceBubble(ChatMessageData msg, bool mine)
    {
        float seconds = msg.Duration > 0.2f ? msg.Duration : 3f;
        string transcript = !string.IsNullOrEmpty(msg.Transcript) ? msg.Transcript : msg.Text;
        float width = Mathf.Clamp(120f + seconds * 18f, 160f, 320f);

        var bubble = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            CustomMinimumSize = new Vector2(width, 0),
        };
        var style = new StyleBoxFlat { BgColor = mine ? MyBubbleColor : HerBubbleColor };
        style.SetCornerRadiusAll(16);
        if (mine) style.CornerRadiusTopRight = 4;
        else style.CornerRadiusTopLeft = 4;
        bubble.AddThemeStyleboxOverride("panel", style);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 6);
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        margin.AddChild(col);
        bubble.AddChild(margin);

        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        top.AddThemeConstantOverride("separation", 10);
        var wave = new VoiceWave { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(width - 78f, 28f) };
        var dur = new Label
        {
            Text = $"{Mathf.CeilToInt(seconds)}\"",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        dur.AddThemeFontSizeOverride("font_size", 22);
        dur.AddThemeColorOverride("font_color", TextColor);
        if (mine)
        {
            top.AddChild(dur);
            top.AddChild(wave);
        }
        else
        {
            top.AddChild(wave);
            top.AddChild(dur);
        }
        col.AddChild(top);

        var transcriptLabel = new Label
        {
            Text = transcript,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        transcriptLabel.AddThemeFontSizeOverride("font_size", 22);
        transcriptLabel.AddThemeColorOverride("font_color", new Color(0.22f, 0.22f, 0.26f));
        col.AddChild(transcriptLabel);

        bool playing = false;
        bubble.GuiInput += e =>
        {
            if (e is not InputEventMouseButton mb || !mb.Pressed || mb.ButtonIndex != MouseButton.Left)
                return;
            bubble.AcceptEvent();
            transcriptLabel.Visible = true;
            if (playing)
                return;
            playing = true;
            wave.Play(seconds);
            if (voicePlayer != null)
            {
                string chatKey = currentContact?.ActiveChatFile ?? currentContact?.Id ?? "";
                VoiceClip.TryPlay(voicePlayer, msg.Audio, string.IsNullOrEmpty(chatKey) ? "" : chatKey + "_voice");
            }
            GetTree().CreateTimer(seconds).Timeout += () => playing = false;
        };
        return bubble;
    }

    /// <summary>日期分割线（居中灰字）</summary>
    private static Control MakeDivider(string text)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 22);
        label.AddThemeColorOverride("font_color", DividerColor);
        return label;
    }

    /// <summary>微信风格时间戳（居中灰色小字，如 "晚上 9:32"）</summary>
    private static Control MakeTimestamp()
    {
        // 跟着故事时钟走：锁屏上写着"上午 11:35"，聊天里就不该冒出"晚上 10:15"。
        // （以前是从 chat.demo_times 里随机抽一个演示时刻，章节一换、时段一换就穿帮。）
        string time = StoryClock.StampText();

        var label = new Label
        {
            Text = time,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 22);
        label.AddThemeColorOverride("font_color", TimestampColor);
        return label;
    }

    /// <summary>文字气泡（不对称圆角 + 微阴影；尾巴是行内独立控件）</summary>
    private Control MakeTextBubble(string text, bool mine)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", FontSize);
        label.AddThemeColorOverride("font_color", TextColor);
        label.AddThemeConstantOverride("line_spacing", 6);

        // 量一下文字宽度，给气泡一个合适的"自然宽度"（超宽就换行）
        float textWidth = GetThemeDefaultFont()
            .GetStringSize(text, HorizontalAlignment.Left, -1, FontSize).X;
        label.CustomMinimumSize = new Vector2(Mathf.Min(textWidth + 4f, MaxTextBubbleWidth), 0);

        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 20);
        margin.AddThemeConstantOverride("margin_right", 20);
        margin.AddThemeConstantOverride("margin_top", 14);
        margin.AddThemeConstantOverride("margin_bottom", 14);
        margin.AddChild(label);

        var bubble = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            // 第十五轮：高度交还给内容——短消息不再被拉成和头像等高的大方块，顶边与头像对齐
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
        };
        var style = new StyleBoxFlat { BgColor = mine ? MyBubbleColor : HerBubbleColor };

        // 微信风格不对称圆角：远离头像的三角大圆角(16)，靠近头像的角小圆角(4)
        style.SetCornerRadiusAll(16);
        if (mine)
            style.CornerRadiusTopRight = 4; // 我的气泡：右上角小（靠近头像）
        else
            style.CornerRadiusTopLeft = 4;  // 对方气泡：左上角小（靠近头像）

        // 微阴影
        style.ShadowColor = new Color(0, 0, 0, 0.08f);
        style.ShadowSize = 3;
        style.ShadowOffset = new Vector2(0, 1);

        bubble.AddThemeStyleboxOverride("panel", style);
        bubble.AddChild(margin);
        return bubble;
    }

    /// <summary>
    /// 表情包气泡（第二十轮 F3）：微信大表情的样子——无底框无尾巴，
    /// 小方图直接贴在聊天流里。图片缺失时退回一个文字气泡，不空块。
    /// </summary>
    private Control MakeStickerBubble(string path)
    {
        var tex = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        if (tex == null)
            return MakeTextBubble("[表情]", true);

        const float size = 190f;
        var img = new TextureRect
        {
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(size, size),
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        return img;
    }

    /// <summary>图片气泡（圆角、按原比例缩放）</summary>
    private Control MakeImageBubble(string path)
    {
        var tex = GD.Load<Texture2D>(path);
        float height = ImageBubbleWidth * tex.GetHeight() / tex.GetWidth();

        var img = new TextureRect
        {
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            CustomMinimumSize = new Vector2(ImageBubbleWidth, height),
            // 第十五轮：短图不跟着行高拉伸（Scale 模式被拉会变形），顶部对齐头像
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        img.Material = MakeMaskMaterial(ImageBubbleWidth, height, 12);
        return img;
    }

    /// <summary>照片头像（固定方形，圆角遮罩）</summary>
    private static Control MakePhotoAvatar(string path, float size)
    {
        var avatar = new TextureRect
        {
            Texture = GD.Load<Texture2D>(path),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            TextureFilter = TextureFilterEnum.LinearWithMipmaps,
            CustomMinimumSize = new Vector2(size, size),
            SizeFlagsVertical = SizeFlags.ShrinkBegin, // 顶部对齐气泡
            MouseFilter = MouseFilterEnum.Ignore,
        };
        avatar.Material = MakeMaskMaterial(size, size, 12);
        return avatar;
    }

    /// <summary>对方头像：系统账号用图标块，联系人有图用图，没图用首字色块</summary>
    private static Control MakeContactAvatar(ContactData c, float size)
    {
        // 第二十四轮 F23 / 第三轮 F3：照片优先；加载失败打日志（此前字块头像问题反复出现，
        // 无法判断是「文件没加载」还是「跑的是旧构建」——这行日志一次定位）
        if (c != null && !string.IsNullOrEmpty(c.Avatar))
        {
            if (ResourceLoader.Exists(c.Avatar))
                return MakePhotoAvatar(c.Avatar, size);
            GD.PrintErr($"[头像] 联系人 {c.Id} 的头像文件不存在: {c.Avatar}——回退字块");
        }
        else if (c != null)
        {
            // 【第三轮反馈 10】联系人没配头像时，先去角色卡找同一张脸（"小米师妹"这类只在
            // 角色卡里配了头像），再退系统图标 / 首字色块——少一个紫方块就是少一次出戏。
            string fromCard = DataStore.CharacterBySpeaker(WeChatData.DisplayName(c))?.Avatar ?? "";
            if (!string.IsNullOrEmpty(fromCard) && ResourceLoader.Exists(fromCard))
                return MakePhotoAvatar(fromCard, size);
            GD.PrintErr($"[头像] 联系人 {c.Id} 没配 avatar 字段——回退字块");
        }
        if (c != null && !string.IsNullOrEmpty(c.Icon))
            return WeChatMainPage.MakeListAvatar(c, size);
        var avatar = new InitialAvatar(c == null ? "?" : WeChatData.DisplayName(c), size);
        avatar.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        return avatar;
    }

    /// <summary>撑满剩余空间的透明控件（把气泡推到左边或右边）</summary>
    private static Control MakeHorizontalExpander()
    {
        return new Control
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
    }

    /// <summary>圆角遮罩材质（把方形图裁成圆角，见 rounded_mask.gdshader）</summary>
    public static ShaderMaterial MakeMaskMaterial(float width, float height, float radius)
    {
        roundedMaskShader ??= GD.Load<Shader>("res://assets/shaders/rounded_mask.gdshader");
        var material = new ShaderMaterial { Shader = roundedMaskShader };
        material.SetShaderParameter("rect_size", new Vector2(width, height));
        material.SetShaderParameter("radius", radius);
        return material;
    }

    // ==================== 数据加载 ====================

    /// <summary>
    /// 兜底联系人：会话列表里找不到 chatId 时（requiresFriend 没加好友、数据错位等异常路径），
    /// 从聊天数据里读第一个真实发言人当显示名——绝不冒充成宝宝的名字和头像。
    /// 读不到名字才显示 chatId 本身（方便排障，好过冒充别人）。
    /// </summary>
    private static ContactData ContactFromChatFile(string chatId)
    {
        var fallback = new ContactData { Id = chatId, ChatFile = chatId };
        var chat = LoadChatData(chatId);
        if (chat != null)
        {
            // 【第三轮反馈 4】先认聊天自己的标题——ch06_old_chat.json 里写着"宝宝（前女友）"，
            // 旧代码却不看它，标题栏直接显示 ch06_old_chat，头像退化成首字母 "c"。
            if (!string.IsNullOrEmpty(chat.Title))
                fallback.Name = chat.Title;

            foreach (var m in chat.Messages)
            {
                if (m.Sender != "me" && !string.IsNullOrEmpty(m.SenderName))
                { fallback.Name = m.SenderName; break; }
            }
        }
        if (string.IsNullOrEmpty(fallback.Name))
            fallback.Name = chatId;

        // 【第三轮反馈 4/10】头像四级兜底：标题里含哪个联系人 → 用它的头像；再退到角色卡；
        // 都没有才交给首字色块（不再一上来就是紫色方块）。
        fallback.Avatar = ResolveAvatarByName(fallback.Name);
        return fallback;
    }

    /// <summary>
    /// 按"显示名"找头像：先用联系人（"宝宝（前女友）"里含"宝宝"），
    /// 再用角色卡 data/characters.json 的 avatar。找不到返回空串（调用方退回色块）。
    /// </summary>
    private static string ResolveAvatarByName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return "";

        ContactData best = null;
        foreach (var c in WeChatData.LoadContacts().Contacts)
        {
            if (string.IsNullOrEmpty(c.Avatar) || string.IsNullOrEmpty(c.Name))
                continue;
            // 只认"名字被标题包含"（"宝宝（前女友）"→"宝宝"），且名字至少两个字，避免"妈""爸"乱配
            bool hit = c.Name == name || (c.Name.Length >= 2 && name.Contains(c.Name));
            if (!hit)
                continue;
            if (best == null || c.Name.Length > best.Name.Length)
                best = c;
        }
        if (best != null)
            return best.Avatar;

        var card = DataStore.CharacterBySpeaker(name);
        return card?.Avatar ?? "";
    }

    /// <summary>读取 data/chat/{chatId}.json（和对话系统同一套 JSON 流派）</summary>
    public static ChatScriptData LoadChatData(string chatId)
    {
        string path = $"res://data/chat/{chatId}.json";
        if (!FileAccess.FileExists(path))
        {
            GD.PrintErr($"[聊天] 找不到聊天文件：{path}");
            return new ChatScriptData();
        }

        string json = FileAccess.GetFileAsString(path);
        try
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var data = JsonSerializer.Deserialize<ChatScriptData>(json, options);
            data?.EnsureInitialized();
            return data ?? new ChatScriptData();
        }
        catch (Exception e)
        {
            GD.PrintErr($"[聊天] JSON 解析失败 {path}：{e.Message}");
            return new ChatScriptData();
        }
    }
}

// ==================== 聊天数据结构 ====================

/// <summary>一份聊天记录（对应一个 JSON 文件）</summary>
public class ChatScriptData
{
    public string Title { get; set; } = "";
    public List<ChatMessageData> Messages { get; set; }

    /// <summary>预设回复候选（浮在输入栏上方；选哪条加不同数值 → 影响结局）</summary>
    public List<QuickReplyData> QuickReplies { get; set; }

    // ---------- 第六章：旧聊天的"只读 + 幽灵打字" ----------

    /// <summary>剧本级只读：输入框禁言（与联系人级 ReadOnly 任一成立即生效）</summary>
    public bool ReadOnly { get; set; }

    /// <summary>只读时输入框里的占位文字（留空 = 用默认的"只读消息，无法回复"）</summary>
    public string ReadOnlyHint { get; set; } = "";

    /// <summary>只读时点输入框弹的 toast（留空 = 不弹）</summary>
    public string ReadOnlyToast { get; set; } = "";

    /// <summary>幽灵打字：输入框自己打字又删掉（留空 = 不演）</summary>
    public GhostTypingData GhostTyping { get; set; }

    /// <summary>
    /// 多条草稿版幽灵打字（第十章）：打了删、删了再打、再删。
    /// 非空时优先于 ghostTyping，按数组顺序一条条演下来。
    /// </summary>
    public List<GhostTypingData> Drafts { get; set; }

    public void EnsureInitialized()
    {
        Messages ??= new();
    }
}

/// <summary>幽灵打字剧本：打出 text → 停 hold 秒 → 一个字一个字删掉 → 弹 afterToast</summary>
public class GhostTypingData
{
    public string Text { get; set; } = "";
    public float StartDelay { get; set; } = 1.8f;
    public float TypeSpeed { get; set; } = 0.16f;
    public float Hold { get; set; } = 1.2f;
    public float DeleteSpeed { get; set; } = 0.07f;
    public string AfterToast { get; set; } = "";
}

/// <summary>一条预设回复：文案 + 好感/勇气增量 + 她的回应</summary>
public class QuickReplyData
{
    public string Text { get; set; } = "";
    public int Affection { get; set; }
    public int Courage { get; set; }
    public string Reply { get; set; } = "";

    /// <summary>
    /// 回应人的昵称（群聊用）：群里不是一个人在说话，
    /// 谁接你这句话就写谁——气泡上方的蓝灰小字靠它显示。私聊留空。
    /// </summary>
    public string ReplySender { get; set; } = "";
}

/// <summary>一条聊天消息</summary>
public class ChatMessageData
{
    public string Sender { get; set; } = "other"; // other（对方）/ me（我）/ divider（分割线）
    public string Type { get; set; } = "text";    // text / image / sticker / divider / voice / recall
    public string Text { get; set; } = "";        // 文字内容（divider 用 text 存日期）
    public string Image { get; set; } = "";       // 图片路径（type = image / sticker 时用）

    /// <summary>群聊里的发言人昵称（非空 = 气泡上方显示昵称 + 用该联系人的头像）</summary>
    public string SenderName { get; set; } = "";

    /// <summary>来自哪条"手机活起来"动态事件（非空 = 补投递时用它去重，同一条只落一次）</summary>
    public string LiveEventId { get; set; } = "";

    /// <summary>G6：选择回声消息（会话气泡可再标一次）</summary>
    public bool IsEcho { get; set; }

    /// <summary>
    /// 相对日期分隔线（第十八轮清遗留③）：rel = 往前数几天（0 = 今天），time = "HH:mm" 可选。
    /// JSON 里写 { "type": "divider", "rel": 7 } 就会按当前故事时间显示"7 天前的周几"。
    /// </summary>
    public int? Rel { get; set; }

    /// <summary>相对分隔线的时刻（"HH:mm"）；配合 rel 生成"今天 下午 10:07"这样的完整戳</summary>
    public string Time { get; set; } = "";

    /// <summary>
    /// 幕门控钥匙（第十一章）：非空时，这条消息要等 GameManager 里记下同名选择/钥匙才会渲染。
    /// 章节脚本在合适的幕开始时 RecordChoice(钥匙, 0) 解锁。
    /// </summary>
    public string GateChoice { get; set; } = "";

    /// <summary>这条消息出现前等待的秒数。0 = 立刻出现。</summary>
    public float Delay { get; set; }

    /// <summary>等待期间亮「对方正在输入…」。</summary>
    public bool Typing { get; set; }

    /// <summary>语音条时长（秒）。type = voice 时用。</summary>
    public float Duration { get; set; }

    /// <summary>语音转写。点开语音条后展开；没有实录时也能读。</summary>
    public string Transcript { get; set; } = "";

    /// <summary>可选语音文件。空则只播波形，留给 Module 5 换实录。</summary>
    public string Audio { get; set; } = "";

    /// <summary>撤回前闪过的那句没发出去的话。空 = 只显示撤回提示。</summary>
    public string RecallText { get; set; } = "";
}

/// <summary>
/// 气泡小尾巴：气泡靠头像那一侧的小三角形。
///
/// 【重要】它必须是"行里的兄弟节点"，不能放进气泡容器——
/// PanelContainer 会把所有子节点拉伸到整个气泡大小，尾巴就会变成
/// 一个盖住文字的大三角（第四轮的红框 bug 就是这么来的）。
/// 控件宽 26 = 14（头像间距，透明）+ 12（三角形本体），行间距设为 0，
/// 这样三角形刚好贴着气泡边缘，头像间距也保持不变。
/// </summary>
public partial class BubbleTail : Control
{
    private const float Gap = 14f;      // 透明间距（顶替原来的行间距）
    private const float TailWidth = 12f;
    private const float TailTop = 14f;  // 三角形顶端 y（和气泡内边距对齐）
    private const float TailHeight = 12f;

    private readonly Color tailColor;
    private readonly bool onRight; // true = 尾巴在右边（我的消息）

    public BubbleTail(Color color, bool onRightSide)
    {
        tailColor = color;
        onRight = onRightSide;
        CustomMinimumSize = new Vector2(Gap + TailWidth, TailTop + TailHeight + 4);
        SizeFlagsVertical = SizeFlags.ShrinkBegin; // 贴在行顶部
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2[] points;
        if (onRight)
        {
            // 我的消息：三角形在控件左侧 12px，指向右（贴气泡右边缘外侧？不——贴气泡左？)
            // 行顺序是 [气泡][尾巴][头像]：三角形要靠控件左边缘贴住气泡，尖端朝右没意义，
            // 实际微信里我的气泡尾巴在气泡右侧朝右指。这里控件在气泡右边，
            // 所以三角形 = 靠左的 12px，尖端朝右外指会被头像间距吃掉——
            // 正确画法：底边贴控件左缘（= 气泡右边缘），尖端朝右。
            points = new Vector2[]
            {
                new Vector2(0, TailTop),
                new Vector2(TailWidth, TailTop + TailHeight * 0.45f),
                new Vector2(0, TailTop + TailHeight),
            };
        }
        else
        {
            // 对方消息：控件在气泡左边，透明间距在左、三角形靠右缘贴住气泡，尖端朝左
            points = new Vector2[]
            {
                new Vector2(Gap + TailWidth, TailTop),
                new Vector2(Gap, TailTop + TailHeight * 0.45f),
                new Vector2(Gap + TailWidth, TailTop + TailHeight),
            };
        }
        DrawColoredPolygon(points, tailColor);
    }
}

/// <summary>语音条上的简易波形。播放时柱子跟着跳，停了就回到静默高度。</summary>
public partial class VoiceWave : Control
{
    private readonly float[] bars = { 0.35f, 0.7f, 0.45f, 0.9f, 0.55f, 0.75f, 0.4f, 0.85f, 0.5f };
    private bool playing;
    private double t;

    public void Play(float seconds)
    {
        playing = true;
        t = 0;
        GetTree().CreateTimer(Mathf.Max(0.4f, seconds)).Timeout += () =>
        {
            playing = false;
            QueueRedraw();
        };
    }

    public override void _Process(double delta)
    {
        if (!playing)
            return;
        t += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = Size.X;
        float h = Size.Y;
        if (w <= 1f || h <= 1f)
            return;
        float gap = 4f;
        float bw = Mathf.Max(3f, (w - gap * (bars.Length - 1)) / bars.Length);
        for (int i = 0; i < bars.Length; i++)
        {
            float amp = bars[i];
            if (playing)
                amp = 0.25f + 0.75f * Mathf.Abs(Mathf.Sin((float)t * 8f + i));
            float bh = Mathf.Max(4f, h * amp);
            float x = i * (bw + gap);
            float y = (h - bh) * 0.5f;
            DrawRect(new Rect2(x, y, bw, bh), new Color(0.18f, 0.18f, 0.22f, 0.85f));
        }
    }
}

using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// 朋友圈页：封面 + 动态流，可点赞、可评论（引擎绘制，数据在 data/moments.json）
///
/// 结构：
///   顶栏（返回 + "朋友圈"）
///   └ 滚动区
///      ├ 封面大图 + 右下角自己的头像/名字（和真朋友圈一样压在封面上）
///      └ 动态列表：头像 / 昵称 / 正文 / 配图 / 时间 / 赞·评论按钮 / 社交灰条 / 评论输入行
/// </summary>
public partial class MomentsPage : Control
{
    /// <summary>点返回（回主框架"发现"页）</summary>
    public event Action BackPressed;

    private static readonly Color NameBlue = new Color(0.34f, 0.42f, 0.58f); // 微信昵称蓝 #576B95
    private static readonly Color TextDark = new Color(0.11f, 0.11f, 0.13f);
    private static readonly Color TextGray = new Color(0.55f, 0.55f, 0.58f);
    private static readonly Color SocialBg = new Color(0.965f, 0.965f, 0.97f);

    private const float HeaderHeight = 96f;

    private VBoxContainer feed;
    private MomentsData data;

    /// <summary>一条动态在界面上的句柄（点赞/评论时局部刷新用）</summary>
    private class PostUi
    {
        public MomentPost Post;
        public VBoxContainer SocialBox;   // 赞 + 评论灰条
        public Control InputRow;          // 评论输入行
        public LineEdit Input;
        public Button LikeBtn;
    }

    private readonly List<PostUi> postUis = new();

    /// <summary>已经回过的评论回复（动态id+文案），避免同一句回复复读机</summary>
    private static readonly HashSet<string> usedCommentLines = new();

    /// <summary>
    /// "你不在场时攒下的新互动"：评论回复在玩家没看朋友圈时落地 → 发现页红点亮起，进朋友圈看掉。
    /// 章节推进带来的新动态也走同一颗红点（见 WeChatMainPage.MomentsDotOn）。
    /// </summary>
    public static bool SocialPingPending { get; private set; }

    // ==================== 玩家发表（第二十轮 F7） ====================

    /// <summary>玩家发过的动态（落盘；读档恢复）</summary>
    private static readonly List<MomentPost> userPosts = new();

    /// <summary>发过的文案组 id：同一组只发一次，发过就从相机面板里消失（落盘）</summary>
    private static readonly HashSet<string> publishedGroups = new();

    public static System.Collections.Generic.List<string> PublishedGroupIds()
    {
        var list = new System.Collections.Generic.List<string>();
        foreach (var id in publishedGroups)
            list.Add(id);
        return list;
    }

    public static System.Collections.Generic.List<MomentUserPostSave> ExportUserPosts()
    {
        var list = new System.Collections.Generic.List<MomentUserPostSave>();
        foreach (var p in userPosts)
            list.Add(new MomentUserPostSave { Id = p.Id, Text = p.Text, Time = p.Time });
        return list;
    }

    public static void ImportPublished(System.Collections.Generic.List<string> groups,
        System.Collections.Generic.List<MomentUserPostSave> posts)
    {
        publishedGroups.Clear();
        userPosts.Clear();
        if (groups != null)
            foreach (var id in groups)
                if (!string.IsNullOrEmpty(id))
                    publishedGroups.Add(id);
        if (posts != null)
            foreach (var p in posts)
            {
                if (p == null || string.IsNullOrEmpty(p.Text))
                    continue;
                userPosts.Add(new MomentPost
                {
                    Id = string.IsNullOrEmpty(p.Id) ? $"user_{userPosts.Count}" : p.Id,
                    Author = DataStore.Text("wx.tab_me"),
                    Avatar = WeChatData.MyAvatarPath,
                    Time = string.IsNullOrEmpty(p.Time) ? "早些时候" : p.Time,
                    Text = p.Text,
                });
            }
    }

    public static void ClearPublished()
    {
        publishedGroups.Clear();
        userPosts.Clear();
    }

    public static void ResetSessionState()
    {
        usedCommentLines.Clear();
        SocialPingPending = false;
    }

    private PanelContainer publishPanel; // 底部滑出的发表面板

    // ==================== 搭建 ====================

    public void Build(MomentsData moments)
    {
        data = moments;
        postUis.Clear();

        // 进了朋友圈 = 都看过了：红点清掉，并记下"看到哪一章了"
        SocialPingPending = false;
        var gmOpen = GameManager.Instance;
        if (gmOpen != null)
        {
            gmOpen.MarkPageSeen("moments");
            gmOpen.RecordChoice("moments_seen_ch", gmOpen.StoryChapter);
            // 首次进朋友圈提一句；作品集演示每次进都可再提
            bool showcase = GameSettings.Instance?.ShowcaseHints == true;
            bool firstTip = !gmOpen.HasChoice("moments_social_hint");
            if (firstTip || showcase)
            {
                if (firstTip)
                    gmOpen.RecordChoice("moments_social_hint", 1);
                DialogueManager.Instance?.ShowMetaToast(
                    DataStore.Text("moments.hint_title"),
                    DataStore.Text("moments.hint_body"));
            }
        }
        MouseFilter = MouseFilterEnum.Stop;

        // ---- 顶栏 ----
        var header = new Control { MouseFilter = MouseFilterEnum.Ignore };
        header.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        header.OffsetBottom = HeaderHeight;
        AddChild(header);

        var backBtn = new Button
        {
            Text = "‹",
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        backBtn.AddThemeFontSizeOverride("font_size", 44);
        backBtn.AddThemeColorOverride("font_color", TextDark);
        ApplyEmptyStyle(backBtn);
        backBtn.OffsetLeft = 20;
        backBtn.OffsetTop = 10;
        backBtn.OffsetRight = 80;
        backBtn.OffsetBottom = 90;
        backBtn.Pressed += () => BackPressed?.Invoke();
        header.AddChild(backBtn);

        var title = new Label
        {
            Text = DataStore.Text("wx.moments"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        title.AddThemeFontSizeOverride("font_size", 32);
        title.AddThemeColorOverride("font_color", TextDark);
        title.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        header.AddChild(title);

        // 相机按钮（第二十轮 F7）：微信朋友圈右上角那颗相机，点开发表
        var cameraBtn = new Button
        {
            Text = "📷",
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        cameraBtn.AddThemeFontSizeOverride("font_size", 38);
        ApplyEmptyStyle(cameraBtn);
        cameraBtn.AnchorLeft = 1;
        cameraBtn.AnchorRight = 1;
        cameraBtn.OffsetLeft = -88;
        cameraBtn.OffsetTop = 10;
        cameraBtn.OffsetRight = -20;
        cameraBtn.OffsetBottom = 90;
        cameraBtn.Pressed += OnCameraPressed;
        header.AddChild(cameraBtn);

        var headerLine = new ColorRect
        {
            Color = new Color(0, 0, 0, 0.07f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        headerLine.AnchorRight = 1;
        headerLine.OffsetTop = HeaderHeight;
        headerLine.OffsetBottom = HeaderHeight + 2;
        AddChild(headerLine);

        // ---- 滚动区 ----
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.AnchorRight = 1;
        scroll.AnchorBottom = 1;
        scroll.OffsetTop = HeaderHeight + 2;
        AddChild(scroll);

        feed = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        feed.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        feed.AddThemeConstantOverride("separation", 0);
        scroll.AddChild(feed);

        feed.AddChild(BuildCover());

        // 玩家发过的动态压在预置流最上面（最新的在最前）
        for (int i = userPosts.Count - 1; i >= 0; i--)
            feed.AddChild(BuildPost(userPosts[i]));

        foreach (var post in data.Posts)
            feed.AddChild(BuildPost(post));
    }

    // ==================== 玩家发表（第二十轮 F7） ====================

    /// <summary>相机按钮：有可发的组就弹面板，没有就轻轻回一句</summary>
    private void OnCameraPressed()
    {
        var groups = AvailableGroups();
        if (groups.Count == 0)
        {
            ToastPublished(DataStore.Text("moments.camera_toast"));
            return;
        }
        ShowPublishPanel(groups);
    }

    /// <summary>当前能发的组：章节到了、还没发过</summary>
    private List<MomentPublishGroup> AvailableGroups()
    {
        int chapter = GameManager.Instance?.StoryChapter ?? 0;
        var list = new List<MomentPublishGroup>();
        foreach (var g in data.PublishGroups ?? new List<MomentPublishGroup>())
        {
            if (g.AfterChapter > chapter || publishedGroups.Contains(g.Id))
                continue;
            list.Add(g);
        }
        return list;
    }

    /// <summary>Toast 事件由 ChatOverlay 接管（同占位条目那套）</summary>
    public event Action<string> ToastRequested;

    private void ToastPublished(string text) => ToastRequested?.Invoke(text);

    /// <summary>底部滑出的发表面板：每组一个场景标题，下面三条候选文案</summary>
    private void ShowPublishPanel(List<MomentPublishGroup> groups)
    {
        ClosePublishPanel();

        publishPanel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        var style = new StyleBoxFlat { BgColor = new Color(0.97f, 0.97f, 0.98f) };
        style.SetCornerRadiusAll(24);
        style.ShadowColor = new Color(0, 0, 0, 0.25f);
        style.ShadowSize = 18;
        style.ShadowOffset = new Vector2(0, -4);
        publishPanel.AddThemeStyleboxOverride("panel", style);
        publishPanel.AnchorTop = 1;
        publishPanel.AnchorRight = 1;
        publishPanel.AnchorBottom = 1;
        publishPanel.GrowHorizontal = GrowDirection.Both;
        publishPanel.GrowVertical = GrowDirection.Begin;
        publishPanel.ZIndex = 30;

        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 4);
        publishPanel.AddChild(UiKit.WrapMargin(box, 28, 20, 28, 24));

        var title = new Label
        {
            Text = DataStore.Text("moments.publish_title"),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        title.AddThemeFontSizeOverride("font_size", 28);
        title.AddThemeColorOverride("font_color", TextDark);
        box.AddChild(title);
        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10), MouseFilter = MouseFilterEnum.Ignore });

        foreach (var g in groups)
        {
            var groupLabel = new Label { Text = DataStore.Text("moments.group_hint"), MouseFilter = MouseFilterEnum.Ignore };
            groupLabel.AddThemeFontSizeOverride("font_size", 20);
            groupLabel.AddThemeColorOverride("font_color", TextGray);
            box.AddChild(groupLabel);

            foreach (var opt in g.Options)
            {
                var capturedGroup = g;
                var btn = new Button
                {
                    Text = opt.Text,
                    MouseFilter = MouseFilterEnum.Stop,
                    MouseDefaultCursorShape = CursorShape.PointingHand,
                };
                btn.AddThemeFontSizeOverride("font_size", 25);
                var normal = new StyleBoxFlat { BgColor = Colors.White };
                normal.SetCornerRadiusAll(14);
                normal.SetBorderWidthAll(1);
                normal.BorderColor = new Color(0, 0, 0, 0.08f);
                normal.ContentMarginLeft = 20;
                normal.ContentMarginRight = 20;
                normal.ContentMarginTop = 14;
                normal.ContentMarginBottom = 14;
                var hoverSb = (StyleBoxFlat)normal.Duplicate();
                hoverSb.BgColor = new Color(0.945f, 0.955f, 0.985f);
                btn.AddThemeStyleboxOverride("normal", normal);
                btn.AddThemeStyleboxOverride("hover", hoverSb);
                btn.AddThemeStyleboxOverride("pressed", hoverSb);
                btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
                btn.Pressed += () => Publish(capturedGroup, opt);
                box.AddChild(btn);
            }
        }

        var cancel = new Button
        {
            Text = DataStore.Text("moments.cancel"),
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        cancel.AddThemeFontSizeOverride("font_size", 26);
        var cancelStyle = new StyleBoxEmpty();
        cancelStyle.ContentMarginTop = 12;
        cancelStyle.ContentMarginBottom = 6;
        cancel.AddThemeStyleboxOverride("normal", cancelStyle);
        cancel.AddThemeStyleboxOverride("hover", cancelStyle);
        cancel.AddThemeStyleboxOverride("pressed", cancelStyle);
        cancel.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        cancel.AddThemeColorOverride("font_color", TextGray);
        cancel.Pressed += ClosePublishPanel;
        box.AddChild(cancel);

        AddChild(publishPanel);

        // 底部滑入
        publishPanel.ResetSize();
        publishPanel.Position = new Vector2(0, Size.Y);
        var tw = publishPanel.CreateTween();
        tw.TweenProperty(publishPanel, "position:y", Size.Y - publishPanel.Size.Y, 0.22)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    private void ClosePublishPanel()
    {
        if (publishPanel != null && GodotObject.IsInstanceValid(publishPanel))
            publishPanel.QueueFree();
        publishPanel = null;
    }

    /// <summary>
    /// 发出去：新动态插到流顶（时间"刚刚"），面板收起，
    /// 然后好友的反应按节奏浮出——点赞和头一条评论约 3 秒，第二条约 6 秒。
    /// </summary>
    private void Publish(MomentPublishGroup group, MomentPublishOption opt)
    {
        publishedGroups.Add(group.Id);
        ClosePublishPanel();

        // 旅行选择改回复：同组文案，她的第二句随拌粉/下一趟/贝壳轻变
        var likes = new List<string>(opt.Likes);
        var comments = new List<MomentComment>();
        foreach (var c in opt.Comments)
            comments.Add(new MomentComment { Author = c.Author, Text = c.Text });
        ApplyTravelReplyTint(group.Id, comments);

        var post = new MomentPost
        {
            Id = $"user_{group.Id}",
            Author = DataStore.Text("wx.tab_me"),
            Avatar = WeChatData.MyAvatarPath,
            Time = DataStore.Text("moments.just_now"),
            Text = opt.Text,
        };
        userPosts.Add(post);
        GameManager.Instance?.SaveGame();

        RebuildFeed();
        ScrollToTop();

        // 好友反应（延迟浮出）：局外计时器，页面重建也不影响数据本身
        var tree = GetTree();
        if (tree == null)
            return;
        string pid = post.Id;
        tree.CreateTimer(2.8).Timeout += () =>
        {
            foreach (var like in likes)
                if (!post.Likes.Contains(like))
                    post.Likes.Add(like);
            if (comments.Count > 0)
                post.Comments.Add(comments[0]);
            RefreshPostSocial(pid);
        };
        if (comments.Count > 1)
            tree.CreateTimer(6.2).Timeout += () =>
            {
                post.Comments.Add(comments[1]);
                RefreshPostSocial(pid);
            };
    }

    /// <summary>后段可发动态：按旅行选择改一句她的回复（不泄新条件）</summary>
    private static void ApplyTravelReplyTint(string groupId, List<MomentComment> comments)
    {
        var gm = GameManager.Instance;
        if (gm == null || comments == null || comments.Count == 0)
            return;
        int jieIdx = comments.FindIndex(c => c.Author == "江晚萤");
        if (jieIdx < 0)
            jieIdx = 0;
        if (groupId == "pub_ch19")
        {
            int powder = gm.GetChoice("ch19_powder");
            if (powder == 0)
                comments[jieIdx].Text = "微辣就好。你那天选得对。";
            else if (powder == 2)
                comments[jieIdx].Text = "特辣那碗，我还记得你灌水的样子。";
        }
        else if (groupId == "pub_ch21")
        {
            int next = gm.GetChoice("ch20_next");
            int shell = gm.GetChoice("ch21_shell");
            if (shell == 1)
                comments[jieIdx].Text = "放回去的那对，潮水会替我们看着。";
            else if (next == 0)
                comments[jieIdx].Text = "长大的地方还欠一趟。海边先兑现了。";
            else if (next == 2)
                comments[jieIdx].Text = "照片贴墙上了，海也去过了。齐的。";
        }
    }

    /// <summary>按动态 id 找到界面句柄，只刷它的社交灰条（点赞/评论浮出的动画感）</summary>
    private void RefreshPostSocial(string postId)
    {
        foreach (var ui in postUis)
        {
            if (ui.Post.Id != postId)
                continue;
            RebuildSocial(ui);
            return;
        }
    }

    /// <summary>整层动态流重铺（发表后调用；cover + 我的动态 + 预置流）</summary>
    private void RebuildFeed()
    {
        if (feed == null)
            return;
        postUis.Clear();
        foreach (var child in feed.GetChildren())
            child.QueueFree();
        feed.AddChild(BuildCover());
        for (int i = userPosts.Count - 1; i >= 0; i--)
            feed.AddChild(BuildPost(userPosts[i]));
        foreach (var post in data.Posts)
            feed.AddChild(BuildPost(post));
    }

    private void ScrollToTop()
    {
        if (feed?.GetParent() is ScrollContainer sc)
            sc.ScrollVertical = 0;
    }

    /// <summary>封面 + 压角的自己</summary>
    private Control BuildCover()
    {
        var cover = new Control { MouseFilter = MouseFilterEnum.Ignore };
        cover.CustomMinimumSize = new Vector2(0, 340);

        if (!string.IsNullOrEmpty(data.Cover) && ResourceLoader.Exists(data.Cover))
        {
            var tex = new TextureRect
            {
                Texture = GD.Load<Texture2D>(data.Cover),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            tex.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            tex.Material = ChatOverlay.MakeMaskMaterial(760, 340, 24);
            cover.AddChild(tex);
        }

        // 自己的头像压在封面右下角（往下探出一点）
        var myAvatar = new TextureRect
        {
            Texture = GD.Load<Texture2D>(WeChatData.MyAvatarPath),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            TextureFilter = TextureFilterEnum.LinearWithMipmaps,
            CustomMinimumSize = new Vector2(112, 112),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        myAvatar.Material = ChatOverlay.MakeMaskMaterial(112, 112, 14);
        myAvatar.AnchorLeft = 1;
        myAvatar.AnchorRight = 1;
        myAvatar.OffsetLeft = -140;
        myAvatar.OffsetTop = 268;
        myAvatar.OffsetRight = -28;
        myAvatar.OffsetBottom = 380;
        cover.AddChild(myAvatar);

        var myName = new Label
        {
            Text = DataStore.Text("wx.tab_me"),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        myName.AddThemeFontSizeOverride("font_size", 30);
        myName.AddThemeColorOverride("font_color", Colors.White);
        myName.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.45f));
        myName.AddThemeConstantOverride("outline_size", 6);
        myName.AnchorLeft = 0;
        myName.AnchorRight = 1;
        myName.OffsetLeft = 24;
        myName.OffsetTop = 300;
        myName.OffsetRight = -156;
        myName.OffsetBottom = 340;
        cover.AddChild(myName);

        return cover;
    }

    /// <summary>一条动态</summary>
    private Control BuildPost(MomentPost post)
    {
        var ui = new PostUi { Post = post };

        var wrap = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        wrap.AddThemeConstantOverride("separation", 0);

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 18);
        wrap.AddChild(UiKit.WrapMargin(row, 24, 24, 24, 0));

        // 头像
        row.AddChild(MakeAuthorAvatar(post, 84));

        // 右侧内容列
        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        col.AddThemeConstantOverride("separation", 10);
        row.AddChild(col);

        var name = new Label { Text = ShownWeChatName(post.Author), MouseFilter = MouseFilterEnum.Ignore };
        name.AddThemeFontSizeOverride("font_size", 26);
        name.AddThemeColorOverride("font_color", NameBlue);
        col.AddChild(name);

        if (!string.IsNullOrEmpty(post.Text))
        {
            // B4：选择回声进朋友圈——因你的选择才刷出来的，标一句
            string bodyText = post.Text;
            if (!string.IsNullOrEmpty(post.RequiresChoice))
                bodyText += "\n（因你说过 · 选择回声）";
            var text = new Label
            {
                Text = bodyText,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            text.AddThemeFontSizeOverride("font_size", 26);
            text.AddThemeColorOverride("font_color", TextDark);
            text.AddThemeConstantOverride("line_spacing", 4);
            col.AddChild(text);
        }

        // 配图（横排，最多 3 张）
        if (post.Images.Count > 0)
        {
            var imgs = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            imgs.AddThemeConstantOverride("separation", 8);
            col.AddChild(imgs);
            int n = Math.Min(post.Images.Count, 3);
            float imgSize = n == 1 ? 340 : 200;
            for (int i = 0; i < n; i++)
            {
                var path = post.Images[i];
                if (!ResourceLoader.Exists(path)) continue;
                var tex = new TextureRect
                {
                    Texture = GD.Load<Texture2D>(path),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                    CustomMinimumSize = new Vector2(imgSize, imgSize),
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                tex.Material = ChatOverlay.MakeMaskMaterial(imgSize, imgSize, 8);
                imgs.AddChild(tex);
            }
        }

        // 时间 + 赞/评论按钮
        var meta = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        meta.AddThemeConstantOverride("separation", 14);
        col.AddChild(meta);

        var time = new Label { Text = post.Time, MouseFilter = MouseFilterEnum.Ignore };
        time.AddThemeFontSizeOverride("font_size", 22);
        time.AddThemeColorOverride("font_color", TextGray);
        meta.AddChild(time);

        var expander = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        meta.AddChild(expander);

        ui.LikeBtn = MakeSmallActionBtn(post.Likes.Contains("我") ? DataStore.Text("moments.unlike") : DataStore.Text("moments.like"));
        ui.LikeBtn.Pressed += () => ToggleLike(ui);
        meta.AddChild(ui.LikeBtn);

        var commentBtn = MakeSmallActionBtn(DataStore.Text("moments.comment"));
        commentBtn.Pressed += () =>
        {
            ui.InputRow.Visible = !ui.InputRow.Visible;
            if (ui.InputRow.Visible) ui.Input.GrabFocus();
        };
        meta.AddChild(commentBtn);

        // 社交灰条（赞 + 评论）
        ui.SocialBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddChild(ui.SocialBox);
        RebuildSocial(ui);

        // 评论输入行（默认隐藏）
        ui.InputRow = BuildInputRow(ui);
        ui.InputRow.Visible = false;
        col.AddChild(ui.InputRow);

        postUis.Add(ui);

        // 动态之间的细分隔线
        var divider = new ColorRect { Color = new Color(0, 0, 0, 0.05f), MouseFilter = MouseFilterEnum.Ignore };
        divider.CustomMinimumSize = new Vector2(0, 1);
        wrap.AddChild(divider);

        return wrap;
    }

    /// <summary>赞列表 + 评论列表（灰条内容，局部刷新）</summary>
    private void RebuildSocial(PostUi ui)
    {
        foreach (var child in ui.SocialBox.GetChildren())
            child.QueueFree();

        bool hasContent = ui.Post.Likes.Count > 0 || ui.Post.Comments.Count > 0;
        if (!hasContent)
        {
            ui.SocialBox.Visible = false;
            return;
        }
        ui.SocialBox.Visible = true;

        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = SocialBg, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6 });
        ui.SocialBox.AddChild(panel);

        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 6);
        panel.AddChild(UiKit.WrapMargin(box, 14, 10, 14, 10));

        if (ui.Post.Likes.Count > 0)
        {
            var likes = new Label
            {
                Text = "♥ " + string.Join("，", ShownLikes(ui.Post.Likes)),
                MouseFilter = MouseFilterEnum.Ignore,
            };
            likes.AddThemeFontSizeOverride("font_size", 24);
            likes.AddThemeColorOverride("font_color", NameBlue);
            box.AddChild(likes);
        }

        foreach (var c in ui.Post.Comments)
        {
            var line = new RichTextLabel
            {
                BbcodeEnabled = true,
                FitContent = true,
                ScrollActive = false,
                MouseFilter = MouseFilterEnum.Ignore,
                Text = $"[color=#576B95]{EscapeBbcode(ShownWeChatName(c.Author))}[/color]：{EscapeBbcode(c.Text)}",
            };
            line.AddThemeFontSizeOverride("normal_font_size", 24);
            line.AddThemeColorOverride("default_color", TextDark); // RichTextLabel 默认白字，浅灰底上看不清
            line.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            box.AddChild(line);
        }
    }

    /// <summary>点赞切换</summary>
    private void ToggleLike(PostUi ui)
    {
        bool liking = !ui.Post.Likes.Contains("我");
        if (liking)
            ui.Post.Likes.Add("我");
        else
            ui.Post.Likes.Remove("我");
        ui.LikeBtn.Text = liking ? DataStore.Text("moments.unlike") : DataStore.Text("moments.like");
        RebuildSocial(ui);
        if (liking)
        {
            SpawnHearts(ui.LikeBtn); // 只有点赞有特效，取消赞安安静静
            string who = ShownWeChatName(ui.Post.Author);
            ToastPublished($"{who} 那边亮了一下。");
        }
    }

    /// <summary>
    /// 点赞爱心特效：从"赞"按钮迸出 4~5 颗小爱心，四散上浮、随机大小角度、淡出（约 0.7 秒）。
    /// </summary>
    private void SpawnHearts(Control anchor)
    {
        // 锚点全局位置 → 本页局部位置（手机可能被整体缩放，坐标要除掉缩放系数）
        Vector2 globalCenter = anchor.GetGlobalRect().GetCenter();
        Vector2 origin = GetGlobalRect().Position;
        float s = GetGlobalTransform().Scale.X;
        if (s < 0.0001f) s = 1f;
        Vector2 start = (globalCenter - origin) / s;

        var colors = new[] { new Color("#ff5b7a"), new Color("#ff8a9e"), new Color("#ff4d6d") };
        int count = 4 + (int)(GD.Randi() % 2);
        for (int i = 0; i < count; i++)
        {
            var heart = new Label { Text = "♥", MouseFilter = MouseFilterEnum.Ignore, ZIndex = 10 };
            heart.AddThemeFontSizeOverride("font_size", (int)GD.RandRange(26, 42));
            heart.AddThemeColorOverride("font_color", colors[GD.Randi() % colors.Length]);
            heart.AddThemeColorOverride("font_outline_color", Colors.White);
            heart.AddThemeConstantOverride("outline_size", 4);
            heart.Position = start;
            AddChild(heart);

            var tween = heart.CreateTween();
            tween.SetParallel(true);
            var drift = new Vector2((float)GD.RandRange(-95, 95), (float)GD.RandRange(-150, -70));
            tween.TweenProperty(heart, "position", start + drift, 0.7)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(heart, "rotation_degrees", (float)GD.RandRange(-28, 28), 0.7);
            tween.TweenProperty(heart, "modulate:a", 0f, 0.45).SetDelay(0.25);
            tween.Chain().TweenCallback(Callable.From(heart.QueueFree));
        }
    }

    /// <summary>评论输入行</summary>
    private Control BuildInputRow(PostUi ui)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 12);

        ui.Input = new LineEdit
        {
            PlaceholderText = DataStore.Text("moments.comment_placeholder"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 64),
        };
        ui.Input.AddThemeFontSizeOverride("font_size", 24);
        var inputStyle = new StyleBoxFlat
        {
            BgColor = Colors.White,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
        };
        inputStyle.SetBorderWidthAll(1);
        inputStyle.BorderColor = new Color(0.85f, 0.85f, 0.87f, 0.6f);
        inputStyle.ContentMarginLeft = 16;
        inputStyle.ContentMarginRight = 16;
        ui.Input.AddThemeStyleboxOverride("normal", inputStyle);
        ui.Input.AddThemeStyleboxOverride("focus", inputStyle);
        row.AddChild(ui.Input);

        var send = new Button
        {
            Text = DataStore.Text("common.send"),
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(96, 64),
        };
        send.AddThemeFontSizeOverride("font_size", 24);
        send.AddThemeColorOverride("font_color", Colors.White);
        send.AddThemeStyleboxOverride("normal", new StyleBoxFlat
        {
            BgColor = new Color(0.30f, 0.65f, 0.40f),
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
        });
        send.AddThemeStyleboxOverride("hover", new StyleBoxFlat
        {
            BgColor = new Color(0.34f, 0.70f, 0.44f),
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
        });
        send.AddThemeStyleboxOverride("pressed", new StyleBoxFlat
        {
            BgColor = new Color(0.24f, 0.55f, 0.34f),
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
        });
        send.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        row.AddChild(send);

        void Submit()
        {
            string t = ui.Input.Text.Trim();
            if (t.Length == 0) return;
            ui.Post.Comments.Add(new MomentComment { Author = "我", Text = t });
            ui.Input.Text = "";
            ui.InputRow.Visible = false;
            RebuildSocial(ui);
            ScheduleCommentReply(ui, t);
        }
        send.Pressed += Submit;
        ui.Input.TextSubmitted += _ => Submit();

        return row;
    }

    // ==================== 评论延迟回复（混合模式） ====================

    /// <summary>
    /// 玩家评论后，动态作者"过了好一会儿"才回：
    /// 15~40 秒随机延迟。手机开着且停在朋友圈 → 回复浮出来；已经放下手机/翻走了 →
    /// 回复先落到数据里（朋友圈数据是全局缓存的），下次打开自然已经躺在评论列表里。
    /// 回复内容按"这条动态 + 你的评论关键词"从 data/moments.json 的 commentReplies 里挑。
    /// </summary>
    private void ScheduleCommentReply(PostUi ui, string comment)
    {
        var post = ui.Post;

        // 性格化回复概率（第二十四轮 F34）：叶冰玉这类看心情的人，已读不回才是本体
        if (GD.Randf() > post.ReplyChance)
            return;

        double delay = GD.RandRange(8.0, 22.0);
        GetTree().CreateTimer(delay).Timeout += () =>
        {
            string line = PickCommentReply(post, comment);
            if (line == null)
                return;
            post.Comments.Add(new MomentComment { Author = post.Author, Text = line });

            // 手机还开着且正停在朋友圈 → 立刻刷新出来；否则数据已落库，
            // 再给「发现」页挂个红点——下次打开手机就知道有人回你了
            if (GodotObject.IsInstanceValid(this) && Visible && postUis.Contains(ui))
            {
                RebuildSocial(ui);
                ToastPublished($"{ShownWeChatName(post.Author)} 回你了。");
            }
            else
                SocialPingPending = true;
        };
    }

    /// <summary>按评论关键词挑回复：先看 commentReplies 规则，都不中走兜底池；同一条回复不重复使用</summary>
    private static string PickCommentReply(MomentPost post, string comment)
    {
        if (post.CommentReplies != null)
        {
            for (int i = 0; i < post.CommentReplies.Count; i++)
            {
                var rule = post.CommentReplies[i];
                if (rule?.Lines is not { Count: > 0 })
                    continue;
                bool hit = rule.Keywords != null && rule.Keywords.Exists(k =>
                    !string.IsNullOrEmpty(k) && comment.Contains(k, System.StringComparison.OrdinalIgnoreCase));
                if (hit)
                    return PickUnusedLine($"{post.Id}/rule{i}", rule.Lines) ?? PickUnusedLine($"{post.Id}/fallback", post.CommentFallback);
            }
        }
        return PickUnusedLine($"{post.Id}/fallback", post.CommentFallback);
    }

    /// <summary>池子里抽一条没用过的（全用过就重置）；池子为空返回 null</summary>
    private static string PickUnusedLine(string key, List<string> pool)
    {
        if (pool is not { Count: > 0 })
            return null;
        var fresh = pool.FindAll(l => !usedCommentLines.Contains(key + "/" + l));
        if (fresh.Count == 0)
            fresh = pool;
        string line = fresh[(int)(GD.Randi() % fresh.Count)];
        usedCommentLines.Add(key + "/" + line);
        return line;
    }

    // ==================== 小工具 ====================

    /// <summary>朋友圈里的名字走微信显示名。没改备注时，江晚萤显示成网名。</summary>
    private static string ShownWeChatName(string name)
    {
        if (string.IsNullOrEmpty(name) || name == "我")
            return name;
        var contact = WeChatData.FindByName(name);
        return contact == null ? name : WeChatData.DisplayName(contact);
    }

    private static List<string> ShownLikes(List<string> likes)
    {
        var shown = new List<string>();
        foreach (var like in likes)
            shown.Add(ShownWeChatName(like));
        return shown;
    }

    /// <summary>动态作者头像：有图用图，没图首字色块</summary>
    private static Control MakeAuthorAvatar(MomentPost post, float size)
    {
        if (!string.IsNullOrEmpty(post.Avatar) && ResourceLoader.Exists(post.Avatar))
        {
            var tex = new TextureRect
            {
                Texture = GD.Load<Texture2D>(post.Avatar),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                TextureFilter = TextureFilterEnum.LinearWithMipmaps,
                CustomMinimumSize = new Vector2(size, size),
                SizeFlagsVertical = SizeFlags.ShrinkBegin, // 顶对齐，别被动态高度拉成竖条
                MouseFilter = MouseFilterEnum.Ignore,
            };
            tex.Material = ChatOverlay.MakeMaskMaterial(size, size, 12);
            return tex;
        }
        var initial = new InitialAvatar(post.Author, size);
        initial.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        return initial;
    }

    private static Button MakeSmallActionBtn(string text)
    {
        var btn = new Button
        {
            Text = text,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        btn.AddThemeFontSizeOverride("font_size", 22);
        btn.AddThemeColorOverride("font_color", NameBlue);
        var empty = new StyleBoxEmpty();
        btn.AddThemeStyleboxOverride("normal", empty);
        btn.AddThemeStyleboxOverride("hover", empty);
        btn.AddThemeStyleboxOverride("focus", empty);
        return btn;
    }

    private static void ApplyEmptyStyle(Button btn)
    {
        var empty = new StyleBoxEmpty();
        btn.AddThemeStyleboxOverride("normal", empty);
        btn.AddThemeStyleboxOverride("hover", empty);
        btn.AddThemeStyleboxOverride("focus", empty);
    }

    /// <summary>防止文案里的方括号被当成 BBCode</summary>
    private static string EscapeBbcode(string s)
    {
        return s.Replace("[", "[lb]").Replace("]", "[rb]");
    }
}

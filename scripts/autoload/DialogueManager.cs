using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// 对话管理器（自动加载单例）
///
/// 负责把 JSON 里的剧情文字一句一句显示出来：
///   - 打字机效果（DialogueBox 负责）
///   - 点击/空格推进到下一条
///   - 选项面板弹出与回调
///   - 属性变化自动应用（选项数据里带着好感度/勇气值变化）
///
/// 【知识点 - 数据驱动设计】
/// 剧情文字放在 data/dialogues/章节名.json 里，
/// 改台词只需要改 JSON 文件，不用碰代码！
/// </summary>
public partial class DialogueManager : CanvasLayer
{
	public static DialogueManager Instance { get; private set; }

	// 对话状态机
	private enum State
	{
		Idle,            // 空闲（没有对话进行中）
		Typing,          // 正在逐字显示
		WaitingAdvance,  // 显示完了，等玩家点击继续
		WaitingChoice,   // 等玩家做选择
		Holding          // 留白中（关键句出现前的静默，对话框收起、谁也别打扰）
	}

	private State state = State.Idle;

	private DialogueBox dialogueBox;
	private ChoicePanel choicePanel;
	private HeartChips heartChips;
	private ReadCard readCard;
	private StatToast statToast;

	/// <summary>当前正在播放的章节 id（心声微选择记录用）</summary>
	private string currentChapterId = "";

	private string currentSequenceId = "";
	private int currentLineIndex;
	private string currentChoiceGroupId = "";
	private ChapterProgressSave resumeCursor;
	private readonly List<DialogueLine> currentSequenceLines = new();

	public string CurrentSequenceId => currentSequenceId ?? "";
	public int CurrentLineIndex => currentLineIndex;
	public string CurrentChoiceGroupId => currentChoiceGroupId ?? "";

	public void ArmResume(ChapterProgressSave progress)
	{
		resumeCursor = progress;
	}

	public bool ResumeArmed => resumeCursor != null;

	/// <summary>当前章节 id 只读暴露（故事时钟 / 内容 gating 用）</summary>
	public string CurrentChapterId => currentChapterId;

	/// <summary>序章试看：信纸对话框。离开序章时要关掉，避免后面的章节跟着变。</summary>
	public void SetPaperDialogue(bool on) => dialogueBox?.SetPaperStyle(on);

	/// <summary>设置页调对话框透明度要直接摸到 Box</summary>
	public DialogueBox DialogueBoxNode => dialogueBox;

	// 全屏模态界面（比如手机微信）打开时的"输入抑制"：
	// 对话管理器不再抢点击/键盘，对话框也暂时藏起来，
	// 否则玩家点手机屏幕的按钮时，点击会被这里当成"推进对话"吃掉
	// （第六轮红框反馈"手机交互偏差、外面还能点"的根因）。
	private int uiSuppressCount;
	private int cornerHudHideCount;
	private string lastSpeaker = "";
	private string lastText = "";
	private string lastPortrait;

	/// <summary>是否有全屏模态界面（手机等）开着——章节里的散装热点用它挡误触</summary>
	public bool IsUiSuppressed => uiSuppressCount > 0;

	/// <summary>
	/// 打开/关闭全屏模态界面时调用（引用计数）：
	/// 背包再叠确认框时，取消确认不会提前放掉输入锁。
	/// 抑制期间本管理器不吃任何输入、对话框隐藏；计数归零时把当前对白原样显示回来。
	/// </summary>
	public void SetUiSuppressed(bool value)
	{
		bool was = uiSuppressCount > 0;
		if (value)
			uiSuppressCount++;
		else if (uiSuppressCount > 0)
			uiSuppressCount--;
		bool now = uiSuppressCount > 0;
		if (was == now)
			return;

		if (now)
		{
			dialogueBox?.HideBox();
		}
		else if (state == State.Typing || state == State.WaitingAdvance || state == State.WaitingChoice)
		{
			dialogueBox?.ShowLine(lastSpeaker, lastText, instant: true, portraitId: lastPortrait);
			dialogueBox?.SetContinueHintVisible(state == State.WaitingAdvance);
		}
	}

	/// <summary>
	/// 纸笺全屏局：隐藏 CanvasLayer(85) 上的背包/返回，避免点穿。
	/// 台球等要保留角落钮的玩法不要调用。引用计数，可叠层。
	/// </summary>
	public void SetCornerHudHidden(bool hide)
	{
		bool was = cornerHudHideCount > 0;
		if (hide)
			cornerHudHideCount++;
		else if (cornerHudHideCount > 0)
			cornerHudHideCount--;
		bool now = cornerHudHideCount > 0;
		if (was == now)
			return;
		ApplyCornerHudVisibility(!now);
	}

	private void ApplyCornerHudVisibility(bool visible)
	{
		var tree = GetTree();
		if (tree == null)
			return;
		foreach (var n in new[] { "BagButton", "BackButton", "ChapterObjectiveHud", "ChapterTipHud", "TipButton" })
		{
			var node = tree.Root.FindChild(n, recursive: true, owned: false);
			if (node is CanvasItem ci)
				ci.Visible = visible;
		}
		if (!visible)
		{
			ChapterObjectiveHud.SetVisibleGlobal(false);
			ChapterTipHud.SetVisibleGlobal(false);
		}
		else
		{
			ChapterObjectiveHud.SetVisibleGlobal(true);
			ChapterTipHud.SetVisibleGlobal(true);
		}
	}

	/// <summary>数值飘字（选项之外的地方加了好感/勇气时也能提示玩家）</summary>
	public void ShowStatToast(int affectionDelta, int courageDelta)
	{
		statToast?.ShowDeltas(affectionDelta, courageDelta);
	}

	/// <summary>
	/// 取某组选项里第 index 个的文字（结束页"选择回顾"要用，也方便调试）。
	/// 心声微选择（heart_ 开头）会落到 hearts 字典里查。
	/// 找不到就返回空字符串，调用方自己决定怎么兜底。
	/// </summary>
	public string GetChoiceOptionText(string chapterId, string groupId, int index)
	{
		var opt = GetChoiceOption(chapterId, groupId, index);
		return opt?.Text ?? "";
	}

	/// <summary>回顾因果用：取选项好感/勇气增量（不向玩家飘数字）。</summary>
	public (int Aff, int Cou) GetChoiceOptionDeltas(string chapterId, string groupId, int index)
	{
		var opt = GetChoiceOption(chapterId, groupId, index);
		return opt == null ? (0, 0) : (opt.Affection, opt.Courage);
	}

	private ChoiceOptionData GetChoiceOption(string chapterId, string groupId, int index)
	{
		var data = LoadChapterData(chapterId);
		if (data == null || groupId == null)
			return null;

		// 心声微选择：choice id 形如 ch02_heart_window → 组名是 heart_window
		if (groupId.StartsWith("heart_"))
		{
			string heartId = groupId.Substring("heart_".Length);
			if (data.Hearts.TryGetValue(heartId, out var heart)
				&& heart.Options != null && index >= 0 && index < heart.Options.Count)
			{
				// 心声选项无数值，包一层空增量
				return new ChoiceOptionData { Text = heart.Options[index].Text };
			}
			return null;
		}

		if (!data.Choices.TryGetValue(groupId, out var group))
			return null;
		if (group.Options == null || index < 0 || index >= group.Options.Count)
			return null;
		return group.Options[index];
	}

	// 当前播放的语句队列
	private Queue<DialogueLine> lineQueue = new();
	private Action onSequenceFinished;

	// JSON 数据缓存：章节编号 → 解析好的数据（避免重复读文件）
	private readonly Dictionary<string, ChapterDialogueData> cache = new();

	/// <summary>是否有对话/选择正在进行（章节脚本用它防止重复触发）</summary>
	public bool IsBusy => state != State.Idle;

	/// <summary>调试/自检用：当前状态名（Idle / Typing / WaitingAdvance / WaitingChoice）</summary>
	public string DebugState => state.ToString();

	/// <summary>自检/无障碍用：推进一句（等价于点一下屏幕）</summary>
	public void AdvanceFromDebug()
	{
		if (IsUiSuppressed)
			return;
		if (state == State.Typing)
			dialogueBox?.CompleteTyping();
		else if (state == State.WaitingAdvance)
			ShowNextLine();
	}

	// ==================== 第十一轮：快进 / 自动播放 / 优先点击 ====================

	/// <summary>
	/// "对话进行中也要能点"的控件白名单（各章节的返回按钮会注册进来）。
	/// 背景：_Input 比 GUI 更早收到事件，原来对话期间所有点击都被"推进对白"吃掉，
	/// 玩家点右上角的返回按钮怎么点都没反应（第十轮试玩反馈 B2）。
	/// </summary>
	private static readonly List<Control> priorityControls = new();

	/// <summary>把某个控件加入白名单（章节基类自动调用，不用手写）</summary>
	public static void RegisterPriorityControl(Control control)
	{
		if (control != null && !priorityControls.Contains(control))
			priorityControls.Add(control);
	}

	/// <summary>把某个控件移出白名单（场景销毁时自动调用）</summary>
	public static void UnregisterPriorityControl(Control control)
	{
		priorityControls.Remove(control);
	}

	/// <summary>这个点是不是落在白名单控件上？是的话返回那个控件</summary>
	private static Control FindPriorityControl(Vector2 globalPos)
	{
		for (int i = priorityControls.Count - 1; i >= 0; i--)
		{
			var c = priorityControls[i];
			if (!GodotObject.IsInstanceValid(c) || !c.IsVisibleInTree())
			{
				priorityControls.RemoveAt(i); // 场景已切走，顺手清掉
				continue;
			}
			// 外扩 14px：窗口缩放后按钮在屏幕上只有几十像素，点偏一点也算数
			// （实机试玩时 8px 容差下连点两次都落空，被当成"推进对白"吃掉了）
			if (c.GetGlobalRect().Grow(14).HasPoint(globalPos))
				return c;
		}
		return null;
	}

	/// <summary>自动播放开关（Tab 切换）</summary>
	public bool AutoPlay { get; private set; }

	/// <summary>已读跳过开关（S 切换）：读过的句子自动快进，遇到没读过的句子或选项自动停下</summary>
	public bool SkipRead { get; private set; }

	private string currentLineKey = "";
	private bool currentLineSeen;

	private AchievementToast metaToast;

	// 对白回想：这一局说过的话（选项也记一行），H 打开面板。
	// 每行带上章节 id，面板里能按章筛着看
	private readonly List<(string Chapter, string Speaker, string Text)> history = new();
	private BacklogPanel backlogPanel;
	private bool backlogOpen;

	/// <summary>记一行回想（上限 300 行，老的挤掉）</summary>
	private void RecordHistory(string speaker, string text)
	{
		if (string.IsNullOrEmpty(text))
			return;
		history.Add((currentChapterId ?? "", speaker ?? "", text));
		if (history.Count > 300)
			history.RemoveAt(0);
	}

	/// <summary>开/合对白回想面板</summary>
	public void ToggleBacklog()
	{
		backlogOpen = !backlogOpen;
		if (backlogOpen)
			backlogPanel?.Open(history);
		else
			backlogPanel?.ClosePanel();
		AudioManager.Instance?.PlaySfx(AudioManager.SfxClick, -16f);
	}

	/// <summary>切换已读跳过</summary>
	public void ToggleSkipRead()
	{
		SkipRead = !SkipRead;
		holdTimer = 0;
		dialogueBox?.SetSkipBadgeVisible(SkipRead);
		AudioManager.Instance?.PlaySfx(AudioManager.SfxClick, -16f);
		// H6：提醒跳过对白不等于关掉系统层
		if (SkipRead && GameManager.Instance?.HasChoice("skip_read_systems_tip") != true)
		{
			GameManager.Instance?.RecordChoice("skip_read_systems_tip", 1);
			ShowMetaToast("系统还在", "已读跳过只快进句子。左上目标、角落可点、背包手机都还在。");
		}
		GD.Print($"[对话] 已读跳过：{(SkipRead ? "开" : "关")}");
	}

	/// <summary>元系统提示（成就 / 抉择重写）：外部系统转发到这里显示</summary>
	public void ShowMetaToast(string title, string body) => metaToast?.Show(title, body);

	/// <summary>章切淡入 / 约会余韵对白：暂压成就与「这一章走完了」等纸卡。</summary>
	public void HoldMetaToasts(float seconds) => metaToast?.HoldFor(seconds);

	/// <summary>某次选择记账后：记进回想，并检查是不是玩家从回顾页回来重演的那一处</summary>
	private void NotifyChoiceRecorded(string choiceId, string optionText = "")
	{
		if (!string.IsNullOrEmpty(optionText))
			RecordHistory("我", $"（选了）{optionText}");
		if (string.IsNullOrEmpty(GameManager.ReplayTargetChoice) || GameManager.ReplayTargetChoice != choiceId)
			return;
		GameManager.ReplayTargetChoice = "";
		GameManager.ReplayTargetChapterId = "";
		GameManager.Instance.RecordChoice("replay_done", 1);
		ShowMetaToast("抉择重写", "这一处，你选了另一条路。之后的回响，会跟着变。");
	}

	/// <summary>按住 Ctrl = 快进（字瞬间出全，句与句之间几乎不停）</summary>
	private const double FastForwardDwell = 0.18;

	// 自动播放 / 快进的停留计时器
	private double holdTimer;

	public void ToggleAutoPlay()
	{
		AutoPlay = !AutoPlay;
		holdTimer = 0;
		dialogueBox?.SetAutoBadgeVisible(AutoPlay);
		AudioManager.Instance?.PlaySfx(AudioManager.SfxClick, -16f);
		GD.Print($"[对话] 自动播放：{(AutoPlay ? "开" : "关")}");
	}

	/// <summary>
	/// 每帧驱动：① 按住 Ctrl 快进；② 开了自动播放就按语速自动往下走。
	/// 手机/确认弹窗打开时（uiSuppressed）一律不插手，免得和模态界面抢输入。
	/// </summary>
	public override void _Process(double delta)
	{
		if (IsUiSuppressed)
			return;

		if (backlogOpen)
			return; // 回想面板开着：自动播放/快进/已读跳过全停

		// 还在逐字显示：按住 Ctrl 就把这一句全部显示出来
		if (state == State.Typing && Input.IsKeyPressed(Key.Ctrl))
		{
			dialogueBox.CompleteTyping();
			return;
		}

		// 已读跳过：读过的句子不等打字机
		if (state == State.Typing && SkipRead && currentLineSeen)
		{
			dialogueBox.CompleteTyping();
			return;
		}

		if (state != State.WaitingAdvance)
		{
			holdTimer = 0;
			return;
		}

		// 已读跳过：这一句读过 → 几乎不停地翻过去；没读过 → 自动关掉开关，把句子留给玩家
		if (SkipRead)
		{
			if (!currentLineSeen)
			{
				SkipRead = false;
				dialogueBox?.SetSkipBadgeVisible(false);
				holdTimer = 0;
				GD.Print("[对话] 已读跳过：遇到新句子，停下");
				return;
			}
			holdTimer += delta;
			if (holdTimer >= 0.12)
			{
				holdTimer = 0;
				ShowNextLine();
			}
			return;
		}

		bool fastForward = Input.IsKeyPressed(Key.Ctrl);
		if (!fastForward && !AutoPlay)
		{
			holdTimer = 0;
			return;
		}

		holdTimer += delta;
		double dwell = fastForward
			? FastForwardDwell
			: GameSettings.Instance?.AutoAdvanceDelay(lastText?.Length ?? 0) ?? 2.0;

		if (holdTimer >= dwell)
		{
			holdTimer = 0;
			ShowNextLine();
		}
	}

	public override void _Ready()
	{
		Instance = this;
		Layer = 50; // 在游戏画面之上、过渡黑幕(100)和调试面板(99)之下

		// 实例化对话框 UI
		var boxScene = GD.Load<PackedScene>("res://scenes/ui/dialogue_box/dialogue_box.tscn");
		dialogueBox = boxScene.Instantiate<DialogueBox>();
		AddChild(dialogueBox);
		dialogueBox.TypewriterFinished += OnTypewriterFinished;

		// 实例化选项面板 UI
		var choiceScene = GD.Load<PackedScene>("res://scenes/ui/choice_panel/choice_panel.tscn");
		choicePanel = choiceScene.Instantiate<ChoicePanel>();
		AddChild(choicePanel);

		// 心声微选择的小纸片（第十二轮）：纯代码搭建，和选项面板同层（两者不会同时出现）
		// （纯代码 new 出来的节点默认叫 "@Control@N"，显式命名方便调试与自动化测试查找）
		heartChips = new HeartChips();
		heartChips.Name = "HeartChips";
		AddChild(heartChips);

		// 内心解读（第十八轮·第十一章）：她的原话 + 三张解读纸片，和选项面板同层（不会同时出现）
		readCard = new ReadCard();
		readCard.Name = "ReadCard";
		AddChild(readCard);

		// 实例化数值飘字 UI（加在最后 → 显示在最上层）
		var toastScene = GD.Load<PackedScene>("res://scenes/ui/stat_toast/stat_toast.tscn");
		statToast = toastScene.Instantiate<StatToast>();
		AddChild(statToast);

		// 元系统提示浮层（成就解锁 / 抉择重写）：GameManager 只发信号，这里负责显示
		metaToast = new AchievementToast { Name = "AchievementToast" };
		AddChild(metaToast);
		GameManager.MetaToast += ShowMetaToast;

		// 对白回想面板（H 打开）
		backlogPanel = new BacklogPanel { Name = "BacklogPanel" };
		AddChild(backlogPanel);

		// 设置里勾了"自动播放默认打开"：这一局从第一句起就自己往下走（Tab 随时可关）
		if (GameSettings.Instance?.AutoDefault == true)
		{
			AutoPlay = true;
			dialogueBox.SetAutoBadgeVisible(true);
		}

		GD.Print("[对话系统] 已加载");
	}

	// ==================== 对外 API（章节脚本调用这两个方法） ====================

	/// <summary>
	/// 播放一段剧情序列。
	/// </summary>
	/// <param name="chapterId">章节名，对应 data/dialogues/{chapterId}.json</param>
	/// <param name="sequenceId">序列名，对应 JSON 里 sequences 下的键</param>
	/// <param name="onFinished">播完后要做的事（可省略）</param>
	public void PlaySequence(string chapterId, string sequenceId, Action onFinished = null)
	{
		PlaySequenceFrom(chapterId, sequenceId, 0, onFinished);
	}

	/// <summary>从指定行接着播。读档续玩与正常开播共用这一条。</summary>
	public void PlaySequenceFrom(string chapterId, string sequenceId, int startLine, Action onFinished = null)
	{
		var data = LoadChapterData(chapterId);
		if (data == null || !data.Sequences.TryGetValue(sequenceId, out var lines))
		{
			GD.PrintErr($"[对话] 找不到序列：{chapterId} / {sequenceId}");
			onFinished?.Invoke();
			return;
		}

		if (TrySkipForResume(chapterId, sequenceId, lines, onFinished))
			return;

		currentChapterId = chapterId;
		currentSequenceId = sequenceId;
		currentChoiceGroupId = "";
		currentSequenceLines.Clear();
		currentSequenceLines.AddRange(lines);
		int skip = Math.Max(0, startLine);
		if (resumeCursor != null
			&& resumeCursor.chapter == ChapterIndexOf(chapterId)
			&& resumeCursor.sequenceId == sequenceId)
		{
			skip = Math.Max(skip, resumeCursor.lineIndex);
			resumeCursor = null;
		}
		currentLineIndex = skip;
		var remain = new List<DialogueLine>();
		for (int i = skip; i < lines.Count; i++)
			remain.Add(lines[i]);
		lineQueue = new Queue<DialogueLine>(remain);
		onSequenceFinished = onFinished;

		if (chapterId is "ch10" or "ch11" or "ch12")
		{
			var gmLong = GameManager.Instance;
			if (gmLong != null && !gmLong.HasChoice("long_chapter_hint"))
			{
				gmLong.RecordChoice("long_chapter_hint", 1);
				// 压到开场对白立住之后，别和章标题抢
				HoldMetaToasts(3.2f);
				ShowMetaToast("这一段会久一点", "手机和赶路连着来。读过的句子，按 S 可以跳过。");
			}
		}

		// 抉择重演：从回顾页点进这一章时，自动打开已读跳过——一路翻到那处抉择再停下
		if (!string.IsNullOrEmpty(GameManager.ReplayTargetChoice)
			&& GameManager.ReplayTargetChapterId == chapterId && !SkipRead)
		{
			SkipRead = true;
			dialogueBox?.SetSkipBadgeVisible(true);
			ShowMetaToast("重演这一处", "已读对白会自动快进，到那一处抉择会停下来。");
		}

		ShowNextLine();
	}

	private bool TrySkipForResume(string chapterId, string sequenceId, List<DialogueLine> lines, Action onFinished)
	{
		if (resumeCursor == null || resumeCursor.chapter != ChapterIndexOf(chapterId))
			return false;
		if (resumeCursor.sequenceId == sequenceId)
			return false;
		if (string.IsNullOrEmpty(resumeCursor.sequenceId) && string.IsNullOrEmpty(resumeCursor.choiceGroupId))
			return false;
		if (!SequenceFullySeen(chapterId, lines))
			return false;
		onFinished?.Invoke();
		return true;
	}

	private bool SequenceFullySeen(string chapterId, List<DialogueLine> lines)
	{
		var gm = GameManager.Instance;
		if (gm == null || lines == null || lines.Count == 0)
			return false;
		foreach (var line in lines)
		{
			if (!string.IsNullOrEmpty(line.HeartChoice))
			{
				if (!gm.HasChoice($"{chapterId}_heart_{line.HeartChoice}"))
					return false;
				continue;
			}
			string speaker = WeChatData.ResolveSpeaker(line.Speaker);
			string key = $"{chapterId}|{speaker}|{line.Text}";
			if (!gm.IsLineSeen(key))
				return false;
		}
		return true;
	}

	private static int ChapterIndexOf(string chapterId)
	{
		if (chapterId == "prologue")
			return 0;
		if (!string.IsNullOrEmpty(chapterId) && chapterId.StartsWith("ch")
			&& int.TryParse(chapterId.Substring(2), out int n))
			return n;
		return -1;
	}

	/// <summary>
	/// 直接播一小组对白（第十二轮"点万物有回应"用）：
	/// 章节外的散装对白不存在 JSON 序列里，调用方自己拿着行列表进来。
	/// </summary>
	public void PlayLines(List<DialogueLine> lines, Action onFinished = null)
	{
		if (lines == null || lines.Count == 0)
		{
			onFinished?.Invoke();
			return;
		}

		lineQueue = new Queue<DialogueLine>(lines);
		onSequenceFinished = onFinished;
		ShowNextLine();
	}

	/// <summary>
	/// 弹出一组选项。提示语显示在对话框里，选项按钮显示在选项面板上。
	/// 玩家选择后：自动应用属性变化、记录选择、然后调用回调。
	/// </summary>
	/// <param name="chapterId">章节名</param>
	/// <param name="choiceGroupId">选项组名，对应 JSON 里 choices 下的键</param>
	/// <param name="onSelected">选完后要做的事，参数是选了第几个（从 0 开始）</param>
	/// <param name="timeoutSec">>0 = 到时没选也算一种回答（第三轮：真正的选择也可以在选项之外）</param>
	/// <param name="onTimeout">超时回调（面板会先关掉）</param>
	public void ShowChoice(string chapterId, string choiceGroupId, Action<int> onSelected = null,
						   float timeoutSec = 0f, Action onTimeout = null, string timeoutHint = null)
	{
		var data = LoadChapterData(chapterId);
		if (data == null || !data.Choices.TryGetValue(choiceGroupId, out var group))
		{
			GD.PrintErr($"[对话] 找不到选项组：{chapterId} / {choiceGroupId}");
			onSelected?.Invoke(0);
			return;
		}

		state = State.WaitingChoice;
		currentChapterId = chapterId;
		currentChoiceGroupId = choiceGroupId;
		currentSequenceId = "";

		string fullChoiceId = $"{chapterId}_{choiceGroupId}";
		if (resumeCursor != null
			&& GameManager.Instance?.HasChoice(fullChoiceId) == true
			&& (resumeCursor.choiceGroupId != choiceGroupId
				|| !string.IsNullOrEmpty(resumeCursor.sequenceId)))
		{
			int picked = GameManager.Instance.GetChoice(fullChoiceId);
			state = State.Idle;
			currentChoiceGroupId = "";
			if (picked == 99)
				onTimeout?.Invoke();
			else
				onSelected?.Invoke(picked);
			return;
		}
		if (resumeCursor != null && resumeCursor.choiceGroupId == choiceGroupId)
			resumeCursor = null;

		// 第三轮：空等也是一种选择——到点还没动，她自己走 / 河水继续流
		if (timeoutSec > 0f)
		{
			var timer = GetTree().CreateTimer(timeoutSec);
			timer.Timeout += () =>
			{
				if (state != State.WaitingChoice)
					return; // 玩家已经选了
				state = State.Idle;
				choicePanel?.Hide();
				readCard?.HideAll();
				GD.Print("[对话] 选项超时——没有选择，也是一种选择");
				onTimeout?.Invoke();
			};
		}

		// 提示语直接显示（不做打字机，等玩家看选项）
		string promptSpeaker = WeChatData.ResolveSpeaker(group.PromptSpeaker); // 第十九轮（F17）：备注一致
		lastSpeaker = promptSpeaker;
		lastText = group.Prompt;
		lastPortrait = group.PromptPortrait;
		dialogueBox.ShowLine(promptSpeaker, group.Prompt, instant: true, portraitId: group.PromptPortrait);
		dialogueBox.SetContinueHintVisible(false); // 选项阶段不需要"点击继续"

		// 内心解读（第十一章）：带原话引用的选择走 ReadCard——
		// 她的原话气泡浮出来，三张"读法"纸片跟在下面。同样是主线选择：记数值、记回顾。
		if (!string.IsNullOrEmpty(group.Quote))
		{
			readCard.ShowCards(group.Quote, group.Options, index =>
			{
				var option = group.Options[index];
				string fullId = $"{chapterId}_{choiceGroupId}";
				// 只挡本周目重答。跨周目的 triedChoices 留给「还没走过」，不能拿来吞掉二周目数值。
				bool firstAnswer = GameManager.Instance?.HasChoice(fullId) != true;
				if (firstAnswer)
				{
					if (option.Affection != 0) GameManager.Instance.AddAffection(option.Affection);
					if (option.Courage != 0) GameManager.Instance.AddCourage(option.Courage);
					statToast?.ShowDeltas(option.Affection, option.Courage);
					SoftFeedbackFx.Play(this, option.Affection, option.Courage);
				}

				GameManager.Instance.RecordChoice(fullId, index);
				NotifyChoiceRecorded(fullId, option.Text);

				state = State.Idle;
				onSelected?.Invoke(index);
			});
			return;
		}

		// 「还没走过」角标：这一题以前答过、这一项从没点过（跨周目账在 GameManager）
		bool[] untriedMask = null;
		{
			var gmTry = GameManager.Instance;
			string fullId = $"{chapterId}_{choiceGroupId}";
			if (gmTry != null && gmTry.HasAnsweredChoice(fullId))
			{
				untriedMask = new bool[group.Options.Count];
				for (int i = 0; i < group.Options.Count; i++)
					untriedMask[i] = !gmTry.HasTriedChoice(fullId, i);
			}
		}

		choicePanel.ShowChoices(group.Options, index =>
		{
			var option = group.Options[index];
			string fullId = $"{chapterId}_{choiceGroupId}";
			bool firstAnswer = GameManager.Instance?.HasChoice(fullId) != true;
			if (firstAnswer)
			{
				if (option.Affection != 0) GameManager.Instance.AddAffection(option.Affection);
				if (option.Courage != 0) GameManager.Instance.AddCourage(option.Courage);
				statToast?.ShowDeltas(option.Affection, option.Courage);
				SoftFeedbackFx.Play(this, option.Affection, option.Courage);
			}

			GameManager.Instance.RecordChoice(fullId, index);
			NotifyChoiceRecorded(fullId, option.Text);

			state = State.Idle;
			onSelected?.Invoke(index);
		}, timeoutSec, untriedMask, timeoutHint);
	}

	/// <summary>
	/// 强制停止所有对话（场景切换、返回菜单时调用）
	/// </summary>
	public void Stop()
	{
		holdGen++; // 还在等留白的那一行作废，别追到下个场景去
		lineQueue.Clear();
		onSequenceFinished = null;
		state = State.Idle;
		currentSequenceId = "";
		currentLineIndex = 0;
		currentChoiceGroupId = "";
		resumeCursor = null;
		if (backlogOpen)
		{
			backlogOpen = false;
			backlogPanel?.ClosePanel();
		}
		dialogueBox?.HideBox();
		choicePanel?.Hide();
		heartChips?.HideAll();
		readCard?.HideAll();
		statToast?.HideToast();
		uiSuppressCount = 0;
	}

	// ==================== 内部逻辑 ====================

	/// <summary>
	/// 显示队列里的下一条；队列空了就结束序列。
	/// 行里带着 heartChoice 时：先弹心声小纸片，选完再把玩家选的分支对白插回队列前面。
	/// </summary>
	private void ShowNextLine()
	{
		if (lineQueue.Count == 0)
		{
			state = State.Idle;
			dialogueBox.HideBox();
			currentSequenceId = "";
			currentLineIndex = 0;
			currentChoiceGroupId = "";

			var callback = onSequenceFinished;
			onSequenceFinished = null;
			callback?.Invoke();
			return;
		}

		var line = lineQueue.Dequeue();
		if (currentSequenceLines.Count > 0)
			currentLineIndex = currentSequenceLines.Count - lineQueue.Count - 1;

		// 心声微选择：这一步不是"一句话"，而是一个小小的岔路口
		if (!string.IsNullOrEmpty(line.HeartChoice))
		{
			StartHeartChoice(line.HeartChoice);
			return;
		}

		// 留白：这一行出现之前先静默 Hold 秒（对话框收起，只留画面和环境音）
		if (line.Hold > 0f)
		{
			state = State.Holding;
			dialogueBox.HideBox();
			int gen = ++holdGen;
			HoldThenShow(line, gen);
			return;
		}

		ShowLineNow(line);
	}

	// 留白结束的代数令牌：Stop/切章会让它失效，避免人已经走了台词还追出来
	private int holdGen;

	private async void HoldThenShow(DialogueLine line, int gen)
	{
		await ToSignal(GetTree().CreateTimer(line.Hold), SceneTreeTimer.SignalName.Timeout);
		if (gen != holdGen || !IsInsideTree())
			return;
		ShowLineNow(line);
	}

	/// <summary>真正把一行显示出来（留白结束/普通行共用）</summary>
	private void ShowLineNow(DialogueLine line)
	{
		state = State.Typing;
		// 第十九轮（F17）：说话人标签跟随微信备注——玩家在第 8 章给江洁改了备注
		// 「三点水」，之后所有章节的字幕上她就都叫「三点水」，不再两个名字两个人。
		string speakerShown = WeChatData.ResolveSpeaker(line.Speaker);
		lastSpeaker = speakerShown;
		lastText = line.Text;
		lastPortrait = line.Portrait;

		// 已读标记：先查这一句读过没有，再记下"这一遍也读了"（已读跳过靠它认路）
		currentLineKey = $"{currentChapterId}|{speakerShown}|{line.Text}";
		currentLineSeen = GameManager.Instance?.IsLineSeen(currentLineKey) ?? false;
		GameManager.Instance?.MarkLineSeen(currentLineKey);

		RecordHistory(speakerShown, line.Text);
		dialogueBox.ShowLine(speakerShown, line.Text, portraitId: line.Portrait);
	}

	/// <summary>
	/// 心声微选择：提示语进对话框，选项做成底部的小纸片。
	/// 选择不改好感/勇气（防止微选择变成刷分工具），只记录 + 播分支对白。
	/// </summary>
	private void StartHeartChoice(string heartId)
	{
		var data = LoadChapterData(currentChapterId);
		if (data == null || !data.Hearts.TryGetValue(heartId, out var heart) || heart.Options is not { Count: > 0 })
		{
			GD.PrintErr($"[对话] 找不到心声选择:{currentChapterId} / {heartId}");
			ShowNextLine();
			return;
		}

		state = State.WaitingChoice;

		string speaker = string.IsNullOrEmpty(heart.PromptSpeaker) ? "我" : heart.PromptSpeaker;
		speaker = WeChatData.ResolveSpeaker(speaker); // 第十九轮（F17）：同上，备注一致
		lastSpeaker = speaker;
		lastText = heart.Prompt;
		lastPortrait = null;
		dialogueBox.ShowLine(speaker, heart.Prompt, instant: true);
		dialogueBox.SetContinueHintVisible(false);

		string heartKey = $"{currentChapterId}_heart_{heartId}";
		if (resumeCursor != null && GameManager.Instance?.HasChoice(heartKey) == true)
		{
			int picked = GameManager.Instance.GetChoice(heartKey);
			picked = Mathf.Clamp(picked, 0, heart.Options.Count - 1);
			var option = heart.Options[picked];
			heartChips.HideAll();
			HeartChosen?.Invoke(currentChapterId, heartId, picked);
			var restSkip = lineQueue;
			lineQueue = new Queue<DialogueLine>(option.Lines ?? new List<DialogueLine>());
			foreach (var l in restSkip)
				lineQueue.Enqueue(l);
			ShowNextLine();
			return;
		}

		heartChips.ShowChoices(heart.Options, index =>
		{
			var option = heart.Options[index];

			// 记录这条心声（结束页"选择回顾"会用到），但不加好感/勇气
			GameManager.Instance.RecordChoice($"{currentChapterId}_heart_{heartId}", index);
			NotifyChoiceRecorded($"{currentChapterId}_heart_{heartId}", option.Text);
			heartChips.HideAll();

			// 第二十四轮 F32：章节可以监听心声选择，挂配套演出（如第二章窗玻璃写字）
			HeartChosen?.Invoke(currentChapterId, heartId, index);

			// 玩家选的分支对白插到剩余队列的最前面，接着往下播
			var rest = lineQueue;
			lineQueue = new Queue<DialogueLine>(option.Lines ?? new List<DialogueLine>());
			foreach (var l in rest)
				lineQueue.Enqueue(l);

			ShowNextLine();
		});
	}

	/// <summary>心声选择事件（第二十四轮 F32）：章节脚本订阅它挂配套演出</summary>
	public event Action<string, string, int> HeartChosen;

	/// <summary>
	/// 打字机播完一行的回调
	/// </summary>
	private void OnTypewriterFinished()
	{
		if (state == State.Typing)
		{
			state = State.WaitingAdvance;
		}
	}

	/// <summary>
	/// 全局输入：对话进行中时，点击/空格/回车 = 推进
	/// 【知识点 - _Input 与 SetInputAsHandled】
	/// _Input 比 UI 按钮更早收到事件；
	/// SetInputAsHandled() 表示"这个事件我处理了，别再传给按钮"，
	/// 这样对话时点击不会误触场景里的热点。
	///
	/// 【第十一轮】两条新规矩：
	///   1) Tab 随时可以切换自动播放（打字机太磨人的玩家福音）；
	///   2) 白名单控件（返回按钮）所在的点击不"吃"，直接触发它 ——
	///      这样对话播到一半也能点返回，不会再出现"怎么点都没反应"。
	/// </summary>
	public override void _Input(InputEvent @event)
	{
		// ---- F12：随时截图（存 user://screenshots，文件名带时间）----
		if (@event is InputEventKey shotKey
			&& shotKey.Pressed && !shotKey.Echo && shotKey.Keycode == Key.F12)
		{
			GetViewport().SetInputAsHandled();
			ShareShot.Capture(this, null, "shot", path =>
				ShowMetaToast("截图已保存", string.IsNullOrEmpty(path) ? "保存失败，再试一次" : path));
			return;
		}

		if (IsUiSuppressed) // 手机等全屏模态界面打开时，输入全部交给它们
			return;

		// 回想面板开着：H/Esc/左键合上，滚轮放给列表，其余输入不推进对白
		if (backlogOpen)
		{
			if (@event is InputEventKey bk && bk.Pressed && !bk.Echo
				&& (bk.Keycode == Key.H || bk.Keycode == Key.Escape))
			{
				GetViewport().SetInputAsHandled();
				ToggleBacklog();
			}
			else if (@event is InputEventMouseButton bm && bm.Pressed && bm.ButtonIndex == MouseButton.Left)
			{
				GetViewport().SetInputAsHandled();
				ToggleBacklog();
			}
			return;
		}

		// ---- H：对白回想（任何时候都能翻回去看）----
		if (@event is InputEventKey hKey
			&& hKey.Pressed && !hKey.Echo && hKey.Keycode == Key.H)
		{
			GetViewport().SetInputAsHandled();
			ToggleBacklog();
			return;
		}

		// ---- Tab：切换自动播放（任何对话状态下都可以）----
		if (@event is InputEventKey tabKey
			&& tabKey.Pressed && !tabKey.Echo && tabKey.Keycode == Key.Tab)
		{
			GetViewport().SetInputAsHandled();
			ToggleAutoPlay();
			return;
		}

		// ---- S：切换已读跳过（读过的句子自动翻过，新句子和选项会停下）----
		if (@event is InputEventKey skipKey
			&& skipKey.Pressed && !skipKey.Echo && skipKey.Keycode == Key.S)
		{
			GetViewport().SetInputAsHandled();
			ToggleSkipRead();
			return;
		}

		if (state == State.Idle)
			return;

		// 留白期间：点击只吞掉，不推进——让静默完整地待满
		if (state == State.Holding)
		{
			if (@event is InputEventMouseButton || @event is InputEventKey)
				GetViewport().SetInputAsHandled();
			return;
		}

		// ---- 白名单控件优先：点到了就直接"按下"它，不当成推进对白 ----
		if (@event is InputEventMouseButton pm && pm.Pressed
			&& pm.ButtonIndex == MouseButton.Left)
		{
			var priority = FindPriorityControl(pm.Position);
			if (priority != null)
			{
				GetViewport().SetInputAsHandled();
				// 相当于玩家真的用鼠标按了一下这个按钮
				priority.EmitSignal(BaseButton.SignalName.Pressed);
				return;
			}
		}

		// 选择阶段：点在选项按钮 / 心声小纸片上就"放行"，让按钮自己收到这一击；
		// 只有点空白处才吞掉，防止误触场景里的热点。
		// （第十二轮修的回归 bug：这里原来一律吞掉 —— 在 Godot 里 _Input 比 GUI 按钮先拿到事件，
		//   结果所有选项都点不动、只能靠键盘或代码兜底。真点击必须放给按钮。）
		if (state == State.WaitingChoice)
		{
			if (@event is InputEventMouseButton blank && blank.Pressed
				&& blank.ButtonIndex == MouseButton.Left
				&& !choicePanel.HasButtonAt(blank.Position)
				&& !(readCard != null && readCard.HasCardAt(blank.Position))
				&& !(heartChips != null && heartChips.HasChipAt(blank.Position)))
				GetViewport().SetInputAsHandled();
			return;
		}

		bool advance = false;

		if (@event is InputEventMouseButton mouse
			&& mouse.Pressed && mouse.ButtonIndex == MouseButton.Left)
		{
			advance = true;
		}
		else if (@event is InputEventKey key
			&& key.Pressed && !key.Echo
			&& (key.Keycode == Key.Space || key.Keycode == Key.Enter))
		{
			advance = true;
		}

		if (!advance) return;

		GetViewport().SetInputAsHandled();

		// 推进对话的"咔"声
		AudioManager.Instance?.PlaySfx(AudioManager.SfxClick, -14f);

		if (state == State.Typing)
		{
			// 还没显示完 → 直接跳到全文（省时间）
			dialogueBox.CompleteTyping();
		}
		else
		{
			// 显示完了 → 下一句
			ShowNextLine();
		}
	}

	/// <summary>
	/// 读取并解析章节的剧情 JSON（带缓存）
	/// </summary>
	private ChapterDialogueData LoadChapterData(string chapterId)
	{
		if (cache.TryGetValue(chapterId, out var cached))
			return cached;

		string path = $"res://data/dialogues/{chapterId}.json";
		if (!FileAccess.FileExists(path))
		{
			GD.PrintErr($"[对话] 找不到剧情文件：{path}");
			return null;
		}

		string json = FileAccess.GetFileAsString(path);

		try
		{
			var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
			var data = JsonSerializer.Deserialize<ChapterDialogueData>(json, options);
			data?.EnsureInitialized();
			if (data != null)
			{
				if (chapterId == "ch17")
					MergeEndingSequences(data, options);
				cache[chapterId] = data;
			}
			return data;
		}
		catch (Exception e)
		{
			GD.PrintErr($"[对话] JSON 解析失败 {path}：{e.Message}");
			return null;
		}
	}

	/// <summary>第十七章终章拆在 endings/ 下，读档与跳章都并进同一份 sequences。</summary>
	private static void MergeEndingSequences(ChapterDialogueData data, JsonSerializerOptions options)
	{
		string[] files =
		{
			"res://data/dialogues/endings/ch17_sunny.json",
			"res://data/dialogues/endings/ch17_south.json",
			"res://data/dialogues/endings/ch17_hermit.json",
			"res://data/dialogues/endings/ch17_hidden.json",
		};
		foreach (string path in files)
		{
			if (!FileAccess.FileExists(path))
			{
				GD.PrintErr($"[对话] 找不到终章文件：{path}");
				continue;
			}
			try
			{
				var extra = JsonSerializer.Deserialize<ChapterDialogueData>(FileAccess.GetFileAsString(path), options);
				extra?.EnsureInitialized();
				if (extra?.Sequences == null)
					continue;
				foreach (var kv in extra.Sequences)
					data.Sequences[kv.Key] = kv.Value;
			}
			catch (Exception e)
			{
				GD.PrintErr($"[对话] 终章 JSON 解析失败 {path}：{e.Message}");
			}
		}
	}
}

// ==================== 剧情数据结构 ====================

/// <summary>一条对话</summary>
public class DialogueLine
{
	public string Speaker { get; set; } = ""; // 说话人（空 = 旁白）
	public string Text { get; set; } = "";    // 文字内容

	// 立绘编号（比如 "roommate_smile"）。
	// JSON 里不写 = null → 保持当前立绘；写 "" = 收起立绘；写编号 = 换立绘
	public string Portrait { get; set; } = null;

	// 心声微选择：非空时这一"行"不是台词，而是一个小小的岔路口（值对应 hearts 里的键）
	public string HeartChoice { get; set; } = "";

	// 留白秒数：>0 时这一行先静默这么久再出现（对话框收起，只剩画面与环境音）
	public float Hold { get; set; } = 0f;
}

/// <summary>一个章节的全部剧情数据（对应一个 JSON 文件）</summary>
public class ChapterDialogueData
{
	public Dictionary<string, List<DialogueLine>> Sequences { get; set; }
	public Dictionary<string, ChoiceGroupData> Choices { get; set; }

	/// <summary>心声微选择（第十二轮）：小岔路口，不影响好感/勇气，只记录 + 分支对白</summary>
	public Dictionary<string, HeartChoiceData> Hearts { get; set; }

	public void EnsureInitialized()
	{
		Sequences ??= new();
		Choices ??= new();
		Hearts ??= new();
	}
}

/// <summary>一组心声微选择：一句提示 + 两三个小纸片</summary>
public class HeartChoiceData
{
	public string Prompt { get; set; } = "";         // 提示语（显示在对话框里）
	public string PromptSpeaker { get; set; } = "";  // 提示语说话人（不写 = "我"）
	public List<HeartOptionData> Options { get; set; } = new();
}

/// <summary>一片心声小纸片：文案 + 选完要播的分支对白</summary>
public class HeartOptionData
{
	public string Text { get; set; } = "";
	public List<DialogueLine> Lines { get; set; } = new();
}

/// <summary>一组选项</summary>
public class ChoiceGroupData
{
	public string Prompt { get; set; } = "";        // 提示语（显示在对话框里）
	public string PromptSpeaker { get; set; } = ""; // 提示语说话人
	public string PromptPortrait { get; set; } = null; // 提示语立绘（不写 = 保持当前）
	public string Quote { get; set; } = "";         // 原话引用（第十一章「内心解读」；非空 = 走 ReadCard 演出）
	public List<ChoiceOptionData> Options { get; set; } = new();
}

/// <summary>一个选项</summary>
public class ChoiceOptionData
{
	public string Text { get; set; } = "";   // 选项文字
	public string Sub { get; set; } = "";    // 副行小字（ReadCard 用：这种读法会怎么回）
	public int Affection { get; set; } = 0;  // 好感度变化
	public int Courage { get; set; } = 0;    // 勇气值变化
}

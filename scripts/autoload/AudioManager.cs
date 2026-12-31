using Godot;
using System.Collections.Generic;

/// <summary>
/// 音频管理器（自动加载单例）
/// 负责背景音乐 + 各种音效：游戏一启动就开始工作，切换场景不中断
///
/// 【知识点 - 自动加载单例的好处】
/// 播放器挂在自动加载节点上，切场景时不会被销毁，
/// 所以音乐可以跨章节连续播放，不需要每个场景各自管理。
///
/// 【知识点 - 音效播放池】
/// 音效可能同时响好几个（打字机 + 点击），
/// 所以准备一小组播放器轮流用（轮盘制），
/// 谁空闲用谁，避免"一句话只配一个播放器，新音效掐掉旧音效"。
///
/// 【第十一轮新增】
///   1) 音量受设置页控制：玩家设置的 音乐/音效 音量会换算成分贝叠加上去；
///   2) 换 BGM 支持交叉淡入淡出（双播放器轮流上），第三章/第六章不再共用一首；
///   3) 补了 6 个新音效（卡片飞入、放上天平、天平吱呀、金属轻碰、键盘、柔和确定）。
/// </summary>
public partial class AudioManager : Node
{
	public static AudioManager Instance { get; private set; }

	private AudioStreamPlayer bgmA;
	private AudioStreamPlayer bgmB;      // 交叉淡入淡出用的第二个播放器
	private AudioStreamPlayer bgmActive; // 当前正在响的那个
	private Tween bgmTween;

	// 音效播放池（6 个播放器轮流用；第十一轮加了新音效，4 个容易互相掐断）
	private readonly List<AudioStreamPlayer> sfxPool = new();
	private int sfxCursor;
	private const int SfxPoolSize = 6;

	// 音效文件路径集中放这里，改声音只改这一个地方
	public const string SfxClick = "res://assets/audio/sfx/ui_click.ogg";           // 推进对话 / 通用点击
	public const string SfxConfirm = "res://assets/audio/sfx/ui_confirm.ogg";       // 选项确定
	public const string SfxHover = "res://assets/audio/sfx/ui_hover.ogg";           // 悬停
	public const string SfxTick = "res://assets/audio/sfx/ui_tick.ogg";             // 打字机
	public const string SfxWaterSkip = "res://assets/audio/sfx/sfx_water_skip.ogg"; // 打水漂落水
	public const string SfxCardFly = "res://assets/audio/sfx/sfx_card_fly.ogg";     // 记忆卡片飞出去（翻书声）
	public const string SfxItemPlace = "res://assets/audio/sfx/sfx_item_place.ogg"; // 东西落到托盘上
	public const string SfxScaleCreak = "res://assets/audio/sfx/sfx_scale_creak.ogg"; // 天平受力吱呀
	public const string SfxMetalTap = "res://assets/audio/sfx/sfx_metal_tap.ogg";   // 金属轻碰（碰托盘）
	public const string SfxKeyboard = "res://assets/audio/sfx/sfx_keyboard.ogg";    // 幽灵打字的键盘声
	public const string SfxConfirmSoft = "res://assets/audio/sfx/sfx_confirm_soft.ogg"; // 轻一点的确认（放补偿物）
	public const string SfxPour = "res://assets/audio/sfx/sfx_pour.wav";            // 倒酒（第八章）
	public const string SfxClink = "res://assets/audio/sfx/sfx_clink.wav";          // 碰杯（第八章）
	public const string SfxBallClack = "res://assets/audio/sfx/sfx_ball_clack.wav";     // 台球撞击（第九章）
	public const string SfxPocketDrop = "res://assets/audio/sfx/sfx_pocket_drop.wav";   // 球落袋（第九章）
	public const string SfxMahjongLoop = "res://assets/audio/sfx/sfx_mahjong_loop.wav"; // 麻将声无缝循环（第九章）
	public const string SfxWeddingCrowdLoop = "res://assets/audio/sfx/sfx_wedding_crowd_loop.wav"; // 婚宴人声鼎沸无缝循环（第十章）
	public const string SfxPartyPopper = "res://assets/audio/sfx/sfx_party_popper.wav"; // 礼花筒拉响（第十一章）
	public const string SfxRiverWindLoop = "res://assets/audio/sfx/sfx_river_wind_loop.wav"; // 河堤风声无缝循环（第十一章）

	// ── 双主打（v1.25）：前女友 / 现女友小太阳；旧 Gym 系降为辅曲，详见 音乐说明.txt
	public const string BgmExTheme = "res://assets/audio/bgm/bgm_ex_theme_v1.mp3";       // 前女友主打（Reminiscing）
	public const string BgmExDark = "res://assets/audio/bgm/bgm_ex_dark_v1.mp3";         // 撕裂深夜暗版（Past Sadness）
	public const string BgmSunTheme = "res://assets/audio/bgm/bgm_sun_theme_v1.mp3";     // 现女友小太阳（暖钢琴垫；成曲可覆盖同路径）
	public const string BgmSunDate = "res://assets/audio/bgm/bgm_sun_date_v1.mp3";       // 约会近版（Smoother Move）
	public const string BgmSunTravel = "res://assets/audio/bgm/bgm_sun_travel_v1.mp3";   // 旅行开阔（Carefree）
	public const string BgmCombat = "res://assets/audio/bgm/bgm_combat_v1.mp3";           // 冷场独立气氛（Thinking Music）

	// 辅曲 / 旧库存（菜单回声、兼容别名；主流程尽量不再抢戏）
	public const string BgmGym1 = "res://assets/audio/bgm/gymnopedie_no1.ogg"; // 菜单 / 旧物极轻回声
	public const string BgmGym2 = "res://assets/audio/bgm/gymnopedie_no2.ogg";
	public const string BgmGym3 = "res://assets/audio/bgm/gymnopedie_no3.ogg";
	public const string BgmRoad = BgmSunTravel; // 兼容旧调用 → 旅行开阔
	public const string BgmSadTrio = "res://assets/audio/bgm/bgm_sad_trio.mp3";
	public const string BgmHeartbreaking = "res://assets/audio/bgm/bgm_heartbreaking.mp3";
	public const string BgmWarm = BgmSunTheme;
	public const string BgmRelease = BgmSunTheme;
	public const string BgmPianoBetween = "res://assets/audio/bgm/bgm_piano_between.mp3";

	/// <summary>当前 BGM 的"基础音量"（不含设置页偏移），设置页改音量时要用它重算</summary>
	private float bgmBaseDb = -14f;

	/// <summary>
	/// 【第三轮试玩反馈 · 混音配比】全局微调：BGM 抬 2dB、环境音压 5dB。
	/// 各章自己写的 -14/-15/-16（BGM）、-27（环境音）一个有调，只在这里统一校正——
	/// 想再调手感就动这两个常数，不用回去改十几处调用。
	/// </summary>
	private const float BgmTrimDb = 2f;
	private const float AmbTrimDb = -5f;

	/// <summary>
	/// 逐曲响度修正（2026-12-02 实测各文件 mean volume 后定的）：
	/// 各首 BGM 的文件响度最多差 18dB（sad_trio 均值 -39.7，gym3 -21.2），
	/// 全局一个 Trim 拉不平。这里按"均值拉到约 -27 一带"给每首补增益，
	/// 稀疏的钢琴曲不硬拉满，留动态。环境音同理（风声文件本身极轻）。
	/// </summary>
	private static readonly System.Collections.Generic.Dictionary<string, float> TrackTrim = new()
	{
		[BgmExTheme] = 4f,
		[BgmExDark] = 6f,
		// 小太阳系略抬，减轻 ch10→11 / 暗版→现女友线切曲时的掉响
		[BgmSunTheme] = 4f,
		[BgmSunDate] = 3f,
		[BgmSunTravel] = 2f,
		[BgmCombat] = 1f,
		[BgmSadTrio] = 12f,
		[BgmHeartbreaking] = 9f,
		[BgmGym1] = 4f,
		[BgmGym3] = -2f,
		[BgmPianoBetween] = -1f,
		[AmbWind] = 10f,
		[AmbNight] = 3f,
		[AmbMarket] = -3f,
	};

	private static float TrackTrimDb(string path) =>
		path != null && TrackTrim.TryGetValue(path, out float db) ? db : 0f;

	/// <summary>
	/// BGM 让位偏移（第十五轮）：手机里的音乐 App 放歌时压到 -60dB（听不见），
	/// 暂停 / 收起手机再调回 0——不用记住章节 BGM 是哪首，还的时候自然还原。
	/// </summary>
	private float bgmDuckDb;
	private float phoneDuckDb; // 翻手机时轻压章节曲；与音乐 App 的 bgmDuckDb 叠加

	// 默认：菜单轻辅曲；进章后由 BgmFor 接管主打
	private const string DefaultBgmPath = BgmGym1;

	public override void _Ready()
	{
		Instance = this;

		bgmA = new AudioStreamPlayer();
		bgmB = new AudioStreamPlayer();
		AddChild(bgmA);
		AddChild(bgmB);
		bgmActive = bgmA;

		// 建音效播放池
		for (int i = 0; i < SfxPoolSize; i++)
		{
			var p = new AudioStreamPlayer();
			AddChild(p);
			sfxPool.Add(p);
		}

		// 环境音播放器（第三轮沉浸感 S2：常驻垫底循环，与 BGM 互不干扰）
		ambPlayer = new AudioStreamPlayer { VolumeDb = -80f };
		AddChild(ambPlayer);
		ambPlayer.Finished += OnAmbienceFinished; // wav 循环靠重播实现，不依赖导入设置

		GD.Print("[音频] 已加载（双 BGM 播放器 + 音效池 + 环境音层）");
		PlayBgm(DefaultBgmPath);
	}

	// ==================== 环境音（第三轮 S2） ====================
	// 每个场景都有自己的「空间声」：雨/风/深夜虫鸣/街道。
	// 音量压得很低（-20dB 上下），叠在 BGM 底下垫底——你没有它不会注意，有了就回不去了。
	private AudioStreamPlayer ambPlayer;
	private Tween ambTween;
	private string currentAmbience = "";
	private float ambBaseDb = -20f; // 本次环境音的基准音量（设置页改第四轨时要能立刻重算）

	public const string AmbRain = "res://assets/audio/ambience/amb_rain_loop.wav";
	public const string AmbWind = "res://assets/audio/ambience/amb_wind_loop.wav";
	public const string AmbNight = "res://assets/audio/ambience/amb_night_loop.wav";
	public const string AmbStreet = "res://assets/audio/ambience/amb_street_loop.wav";
	// 夜市：街道底噪 + 远处人声 + 零星碗碟碰撞（第八章《放过自己》专用）
	public const string AmbMarket = "res://assets/audio/ambience/amb_market_loop.wav";

	/// <summary>
	/// 把音频丢到后台线程解（2026-10-19 切章卡顿）：下一章的 BGM / 环境音提前热起来，
	/// 真到那一章 PlayBgm 时 GD.Load 命中缓存，不再在主线程读整首 mp3。
	/// 传空串或加载失败的路径会被安静跳过，不影响正常播放。
	/// </summary>
	public void PrefetchStreams(params string[] paths)
	{
		foreach (var p in paths)
		{
			if (string.IsNullOrEmpty(p))
				continue;
			if (ResourceLoader.LoadThreadedGetStatus(p) == ResourceLoader.ThreadLoadStatus.InProgress)
				continue;
			ResourceLoader.LoadThreadedRequest(p);
		}
	}

	/// <summary>切环境音（同一路径不重复切轨；同轨仍可按 fade 缓到新音量）</summary>
	public void PlayAmbience(string path, float volumeDb = -20f, float fadeSeconds = 2.5f)
	{
		if (path == currentAmbience)
		{
			if (string.IsNullOrEmpty(path) || ambPlayer == null)
				return;
			ambBaseDb = volumeDb;
			float sameTarget = volumeDb + AmbTrimDb + TrackTrimDb(path) + AmbVolDb;
			if (fadeSeconds > 0.05f)
			{
				ambTween?.Kill();
				ambTween = CreateTween();
				ambTween.TweenProperty(ambPlayer, "volume_db", sameTarget, fadeSeconds)
					.SetTrans(Tween.TransitionType.Sine);
			}
			else
				ambPlayer.VolumeDb = sameTarget;
			return;
		}
		currentAmbience = path;

		ambTween?.Kill();
		if (string.IsNullOrEmpty(path))
		{
			// 淡出后停
			ambTween = CreateTween();
			ambTween.TweenProperty(ambPlayer, "volume_db", -80f, fadeSeconds);
			ambTween.TweenCallback(Callable.From(() => ambPlayer.Stop()));
			return;
		}

		var stream = GD.Load<AudioStream>(path);
		if (stream == null)
		{
			GD.PrintErr($"[音频] 找不到环境音：{path}");
			return;
		}
		ambBaseDb = volumeDb;
		ambPlayer.Stream = stream;
		ambPlayer.Play();
		ambTween = CreateTween();
		ambTween.TweenProperty(ambPlayer, "volume_db", volumeDb + AmbTrimDb + TrackTrimDb(path) + AmbVolDb, fadeSeconds)
			.SetTrans(Tween.TransitionType.Sine);
	}

	private void OnAmbienceFinished()
	{
		// 无缝循环（首尾已在生成时做了交叉淡化）
		if (!string.IsNullOrEmpty(currentAmbience))
			ambPlayer.Play();
	}


	/// <summary>玩家设置的音量（分贝偏移），设置没加载时用 0（不影响默认音量）</summary>
	private static float MusicVolDb => GameSettings.Instance?.MusicDb(0f) ?? 0f;
	private static float SfxVolDb => GameSettings.Instance?.SfxDb(0f) ?? 0f;
	/// <summary>环境音第四轨（设置页独立滑条；静音时压到听不见）</summary>
	private static float AmbVolDb
	{
		get
		{
			var gs = GameSettings.Instance;
			if (gs == null)
				return 0f;
			if (gs.AmbienceMuted)
				return -80f;
			return Mathf.LinearToDb(Mathf.Max(0.0001f, gs.AmbienceVolume));
		}
	}

	/// <summary>
	/// 播放背景音乐（已经在放同一首就什么都不做）
	/// </summary>
	/// <param name="path">音乐文件路径</param>
	/// <param name="volumeDb">基础音量（还会再叠加设置页的音乐音量）</param>
	/// <param name="fadeSeconds">交叉淡入淡出时长，0 = 立刻切</param>
	public void PlayBgm(string path, float volumeDb = -14f, float fadeSeconds = 0f)
	{
		// 空路径是各章用来“把音乐停掉”的约定（她的视角、碎照片、放手长镜头）。
		// 不能拿去 Load，否则引擎会报 res:// 找不到。
		if (string.IsNullOrWhiteSpace(path))
		{
			FadeOutBgm(fadeSeconds);
			return;
		}

		if (!ResourceLoader.Exists(path))
		{
			GD.PrintErr($"[音频] 找不到音乐文件：{path}");
			return;
		}

		var stream = GD.Load<AudioStream>(path);
		if (stream == null)
		{
			GD.PrintErr($"[音频] 找不到音乐文件：{path}");
			return;
		}

		if (bgmActive?.Stream == stream && bgmActive?.Playing == true)
		{
			// 同曲再调音量：用淡入接到目标，避免章切时瞬间抽一下
			bgmBaseDb = volumeDb;
			float sameTarget = volumeDb + MusicVolDb + bgmDuckDb + phoneDuckDb + BgmTrimDb + TrackTrimDb(path);
			if (fadeSeconds > 0.05f)
			{
				bgmTween?.Kill();
				bgmTween = CreateTween();
				bgmTween.TweenProperty(bgmActive, "volume_db", sameTarget, fadeSeconds)
					.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
			}
			else
				bgmActive.VolumeDb = sameTarget;
			return;
		}

		// 让音乐循环播放（ogg 和 mp3 两种格式都处理）
		if (stream is AudioStreamOggVorbis ogg)
			ogg.Loop = true;
		else if (stream is AudioStreamMP3 mp3)
			mp3.Loop = true;

		float targetDb = volumeDb + MusicVolDb + bgmDuckDb + phoneDuckDb + BgmTrimDb + TrackTrimDb(path);
		bgmBaseDb = volumeDb;

		// 不淡入淡出：直接换
		if (fadeSeconds <= 0f)
		{
			bgmTween?.Kill();
			bgmB.Stop();
			bgmA.Stop();
			bgmActive = bgmA;
			bgmA.Stream = stream;
			bgmA.VolumeDb = targetDb;
			bgmA.Play();
			GD.Print($"[音频] 播放背景音乐：{path}");
			return;
		}

		// 交叉淡入淡出：另一个播放器从静音淡入，当前这个淡出后停掉
		var incoming = bgmActive == bgmA ? bgmB : bgmA;
		var outgoing = bgmActive;

		bgmTween?.Kill();
		incoming.Stream = stream;
		incoming.VolumeDb = -60f;
		incoming.Play();
		bgmActive = incoming;

		bgmTween = CreateTween();
		bgmTween.SetParallel(true);
		bgmTween.TweenProperty(incoming, "volume_db", targetDb, fadeSeconds);
		if (outgoing != null && outgoing.Playing)
		{
			bgmTween.TweenProperty(outgoing, "volume_db", -60f, fadeSeconds);
			bgmTween.Chain().TweenCallback(Callable.From(outgoing.Stop));
		}
		GD.Print($"[音频] 淡入背景音乐：{path}（{fadeSeconds}s 交叉）");
	}

	/// <summary>停止背景音乐（两个播放器都停）</summary>
	public void StopBgm()
	{
		bgmTween?.Kill();
		bgmA?.Stop();
		bgmB?.Stop();
	}

	/// <summary>把正在放的音乐淡出后停下。没有在放的时候什么都不做。</summary>
	private void FadeOutBgm(float fadeSeconds)
	{
		bool playing = (bgmA != null && bgmA.Playing) || (bgmB != null && bgmB.Playing);
		if (!playing || fadeSeconds <= 0f)
		{
			StopBgm();
			GD.Print("[音频] 背景音乐已停");
			return;
		}

		bgmTween?.Kill();
		bgmTween = CreateTween();
		bgmTween.SetParallel(true);
		if (bgmA != null && bgmA.Playing)
			bgmTween.TweenProperty(bgmA, "volume_db", -60f, fadeSeconds);
		if (bgmB != null && bgmB.Playing)
			bgmTween.TweenProperty(bgmB, "volume_db", -60f, fadeSeconds);
		bgmTween.Chain().TweenCallback(Callable.From(StopBgm));
		GD.Print($"[音频] 背景音乐淡出（{fadeSeconds}s）");
	}

	/// <summary>留声机要标"正在放哪首"</summary>
	public string CurrentBgmPath => bgmActive?.Playing == true ? bgmActive.Stream?.ResourcePath ?? "" : "";

	/// <summary>设置页改了音量时调用：立刻作用到正在放的音乐上</summary>
	public void RefreshVolumes()
	{
		if (bgmActive != null && bgmActive.Playing)
			bgmActive.VolumeDb = bgmBaseDb + MusicVolDb + bgmDuckDb + phoneDuckDb + BgmTrimDb + TrackTrimDb(bgmActive.Stream?.ResourcePath);
		// 环境音也立刻跟上（杀掉正在跑的淡变免得互相打架）
		if (ambPlayer != null && ambPlayer.Playing && !string.IsNullOrEmpty(currentAmbience))
		{
			ambTween?.Kill();
			ambPlayer.VolumeDb = ambBaseDb + AmbTrimDb + TrackTrimDb(currentAmbience) + AmbVolDb;
		}
	}

	/// <summary>
	/// BGM 让位（第十五轮·手机音乐 App 用）：传 -60 就压到听不见，传 0 就还原。
	/// 用"偏移"而不是停播，是为了不动章节正在放的那首——还的时候什么都不用重新指定。
	/// </summary>
	public void SetBgmDuck(float dbOffset)
	{
		if (Mathf.IsEqualApprox(bgmDuckDb, dbOffset))
			return;
		bgmDuckDb = dbOffset;
		RefreshVolumes();
	}

	/// <summary>翻开手机时轻压章节曲（约 −8dB）；与音乐 App 深 duck 可叠加。</summary>
	public void SetPhoneDuck(bool on)
	{
		float next = on ? -8f : 0f;
		if (Mathf.IsEqualApprox(phoneDuckDb, next))
			return;
		phoneDuckDb = next;
		RefreshVolumes();
	}

	/// <summary>
	/// 播放一个音效
	/// </summary>
	/// <param name="path">音效文件路径（用 SfxClick 这些常量）</param>
	/// <param name="volumeDb">音量（还会再叠加设置页的音效音量）</param>
	/// <param name="pitchJitter">音高随机波动范围，比如 0.06 表示 ±6%（打字机音效错落有致的关键）</param>
	/// <param name="pitchBase">基准音高（默认 1.0；倒酒的酒线声想整体偏高就传 1.12 这种）</param>
	public void PlaySfx(string path, float volumeDb = -10f, float pitchJitter = 0f, float pitchBase = 1f)
	{
		if (sfxPool.Count == 0)
			return;

		var stream = GD.Load<AudioStream>(path);
		if (stream == null)
		{
			GD.PrintErr($"[音频] 找不到音效文件：{path}");
			return;
		}

		// 轮盘制：依次用下一个播放器，不会掐掉刚播放的音效
		var player = sfxPool[sfxCursor];
		sfxCursor = (sfxCursor + 1) % sfxPool.Count;

		player.Stream = stream;
		player.VolumeDb = volumeDb + SfxVolDb;
		float pitch = pitchBase;
		if (pitchJitter > 0f)
			pitch = (float)GD.RandRange(pitchBase - pitchJitter, pitchBase + pitchJitter);
		// 兜底：pitch_scale 必须 > 0，越界会让引擎每帧刷 ERROR（r13 run3 抓到过）
		player.PitchScale = Mathf.Clamp(pitch, 0.05f, 4f);
		player.Play();
	}
}

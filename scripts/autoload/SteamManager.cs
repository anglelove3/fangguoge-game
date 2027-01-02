using Godot;
using System;
using System.Collections.Generic;
using System.Reflection;

/// <summary>
/// Steam 成就桥（自动加载单例）。
///
/// 【口径】
/// 游戏内成就仍以 Achievements / GameManager 为准。本单例只负责：
/// 在 Steam 环境下把同一套 id 记到 Steamworks；itch / 独立包 / 编辑器里安静空转。
///
/// 【零外部依赖】
/// 编译期不引用 Steamworks.NET / Facepunch / GodotSteam 任何 DLL。
/// 运行时按顺序探测：GodotSteam 单例 → 已加载程序集里的 Steamworks API。
/// 探测失败就只打日志、把解锁排进本地队列，绝不抛到游戏循环。
///
/// Steamworks 后台的 API Name 与 <see cref="Achievements"/> 的 Id 一一对应。
/// </summary>
public partial class SteamManager : Node
{
    public static SteamManager Instance { get; private set; }

    /// <summary>
    /// 与 Achievements.All 同步的成就 id 清单。
    /// 启动时再对一次表，避免 Steam 后台漏配。
    /// </summary>
    public static readonly string[] AchievementIds =
    {
        "first_choice",
        "prologue_done",
        "farewell_done",
        "halfway_done",
        "cleared",
        "travel_done",
        "stage_hear",
        "stage_understand",
        "cold_s",
        "cold_cards",
        "hidden_3",
        "hidden_all",
        "bag_8",
        "endings_2",
        "endings_all",
        "replay_1",
        "jukebox_all",
        "night_owl",
        "billiard_pro",
        "endless_8",
        "daily_first",
        "share_3",
        "time_machine",
        "combo_all",
        "shared_pause",
        "scrapbook",
        "he_notes",
        "ride_south",
        "shop_once",
        "desk_half",
        "wallpaper_on",
        "bar_stage",
        "rain_letter",
    };

    private readonly HashSet<string> knownIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> queuedUnlocks = new(StringComparer.Ordinal);
    private readonly HashSet<string> pushedUnlocks = new(StringComparer.Ordinal);

    private bool steamLaunch;
    private bool steamReady;
    private string backend = "none";
    private GodotObject godotSteam;
    private Type steamUserStatsType;
    private MethodInfo setAchievementMethod;
    private MethodInfo storeStatsMethod;

    public bool IsSteamReady => steamReady;
    public int QueuedCount => queuedUnlocks.Count;

    public override void _Ready()
    {
        Instance = this;
        foreach (var id in AchievementIds)
            knownIds.Add(id);

        MirrorAchievementTable();
        steamLaunch = DetectSteamLaunch();
        TryBindSteamBackend();

        if (steamReady)
        {
            GD.Print($"[Steam] 已接通（{backend}），成就 {knownIds.Count} 枚可同步");
            FlushQueue();
        }
        else if (steamLaunch)
        {
            GD.Print("[Steam] 检测到 Steam 启动，但当前构建未挂 Steamworks；成就先记在本地队列");
        }
        else
        {
            GD.Print("[Steam] 独立 / itch / 编辑器模式，成就桥空转");
        }
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;
        TryShutdownSteamApi();
    }

    /// <summary>成就解锁（含读档静默补齐）时由 Achievements 调用。</summary>
    public static void NotifyUnlock(string id, bool silent = false)
    {
        if (string.IsNullOrEmpty(id))
            return;
        if (Instance == null)
        {
            GD.Print($"[Steam] 桥尚未就绪，跳过成就 {id}");
            return;
        }
        Instance.HandleUnlock(id, silent);
    }

    private void HandleUnlock(string id, bool silent)
    {
        if (!knownIds.Contains(id))
        {
            GD.PushWarning($"[Steam] 未登记的成就 id：{id}");
            return;
        }

        if (pushedUnlocks.Contains(id))
            return;

        if (!steamReady)
        {
            queuedUnlocks.Add(id);
            if (steamLaunch)
                GD.Print($"[Steam] 排队成就 {id}{(silent ? "（静默）" : "")}，队列 {queuedUnlocks.Count}");
            return;
        }

        if (TrySetAchievement(id))
        {
            pushedUnlocks.Add(id);
            TryStoreStats();
            GD.Print($"[Steam] 成就已提交：{id}{(silent ? "（静默）" : "")}");
        }
        else
        {
            queuedUnlocks.Add(id);
            GD.Print($"[Steam] 提交失败，成就 {id} 留在队列");
        }
    }

    private void FlushQueue()
    {
        if (!steamReady || queuedUnlocks.Count == 0)
            return;

        var pending = new List<string>(queuedUnlocks);
        queuedUnlocks.Clear();
        foreach (var id in pending)
            HandleUnlock(id, silent: true);
    }

    private void MirrorAchievementTable()
    {
        var live = new HashSet<string>(StringComparer.Ordinal);
        foreach (var def in Achievements.All)
        {
            if (!string.IsNullOrEmpty(def.Id))
                live.Add(def.Id);
        }

        foreach (var id in live)
        {
            if (!knownIds.Contains(id))
                GD.PushWarning($"[Steam] Achievements 有未镜像的 id：{id}");
        }
        foreach (var id in knownIds)
        {
            if (!live.Contains(id))
                GD.PushWarning($"[Steam] 镜像表多出 Achievements 没有的 id：{id}");
        }
    }

    private static bool DetectSteamLaunch()
    {
        if (!string.IsNullOrEmpty(OS.GetEnvironment("SteamAppId"))
            || !string.IsNullOrEmpty(OS.GetEnvironment("SteamGameId"))
            || !string.IsNullOrEmpty(OS.GetEnvironment("SteamOverlayGameId")))
            return true;

        foreach (var arg in OS.GetCmdlineArgs())
        {
            if (arg.Contains("steam", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        // 发行包旁边放 steam_appid.txt 是 Steamworks 本地调试惯例
        string exeDir = OS.GetExecutablePath().GetBaseDir();
        if (!string.IsNullOrEmpty(exeDir) && FileAccess.FileExists(exeDir.PathJoin("steam_appid.txt")))
            return true;

        return Engine.HasSingleton("Steam") || ClassDB.ClassExists("Steam");
    }

    private void TryBindSteamBackend()
    {
#if STEAMWORKS
        // 预留：日后若把 Steamworks.NET 编进工程，可在此走编译期 API。
        // 当前仓库不定义 STEAMWORKS，避免 CI 依赖外部 DLL。
#endif
        if (TryBindGodotSteam())
            return;
        TryBindSteamworksReflection();
    }

    private bool TryBindGodotSteam()
    {
        try
        {
            if (!Engine.HasSingleton("Steam"))
                return false;
            godotSteam = Engine.GetSingleton("Steam");
            if (godotSteam == null)
                return false;

            // GodotSteam：有的版本要先 steamInit / steamInitEx
            if (godotSteam.HasMethod("steamInitEx"))
                godotSteam.Call("steamInitEx");
            else if (godotSteam.HasMethod("steamInit"))
                godotSteam.Call("steamInit");

            if (!godotSteam.HasMethod("setAchievement"))
            {
                godotSteam = null;
                return false;
            }

            steamReady = true;
            backend = "GodotSteam";
            return true;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Steam] GodotSteam 探测失败：{ex.Message}");
            godotSteam = null;
            return false;
        }
    }

    private bool TryBindSteamworksReflection()
    {
        try
        {
            steamUserStatsType = FindLoadedType("Steamworks.SteamUserStats")
                ?? FindLoadedType("Steamworks.SteamUserStats, com.rlabrecque.steamworks.net");
            if (steamUserStatsType == null)
                return false;

            var steamApiType = FindLoadedType("Steamworks.SteamAPI")
                ?? FindLoadedType("Steamworks.SteamAPI, com.rlabrecque.steamworks.net");
            if (steamApiType != null)
            {
                var init = steamApiType.GetMethod("Init", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes);
                if (init != null)
                {
                    object result = init.Invoke(null, null);
                    if (result is bool ok && !ok)
                    {
                        GD.Print("[Steam] SteamAPI.Init 返回 false，成就桥保持离线");
                        return false;
                    }
                }
            }

            setAchievementMethod = steamUserStatsType.GetMethod("SetAchievement", BindingFlags.Public | BindingFlags.Static, new[] { typeof(string) });
            storeStatsMethod = steamUserStatsType.GetMethod("StoreStats", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes);
            if (setAchievementMethod == null)
                return false;

            steamReady = true;
            backend = "Steamworks.NET";
            return true;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Steam] Steamworks 反射探测失败：{ex.Message}");
            steamUserStatsType = null;
            setAchievementMethod = null;
            storeStatsMethod = null;
            return false;
        }
    }

    private bool TrySetAchievement(string id)
    {
        try
        {
            if (godotSteam != null)
            {
                godotSteam.Call("setAchievement", id);
                return true;
            }
            if (setAchievementMethod != null)
            {
                object result = setAchievementMethod.Invoke(null, new object[] { id });
                return result is not bool ok || ok;
            }
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Steam] SetAchievement({id}) 失败：{ex.Message}");
        }
        return false;
    }

    private void TryStoreStats()
    {
        try
        {
            if (godotSteam != null && godotSteam.HasMethod("storeStats"))
            {
                godotSteam.Call("storeStats");
                return;
            }
            storeStatsMethod?.Invoke(null, null);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Steam] StoreStats 失败：{ex.Message}");
        }
    }

    private void TryShutdownSteamApi()
    {
        try
        {
            var steamApiType = FindLoadedType("Steamworks.SteamAPI");
            var shutdown = steamApiType?.GetMethod("Shutdown", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes);
            shutdown?.Invoke(null, null);
        }
        catch
        {
            // 退出路径不再打扰玩家
        }
    }

    private static Type FindLoadedType(string typeName)
    {
        if (string.IsNullOrEmpty(typeName))
            return null;
        var direct = Type.GetType(typeName, throwOnError: false);
        if (direct != null)
            return direct;

        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                var t = asm.GetType(typeName, throwOnError: false);
                if (t != null)
                    return t;
            }
            catch
            {
                // 动态程序集枚举失败就跳过
            }
        }
        return null;
    }
}

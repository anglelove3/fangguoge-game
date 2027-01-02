using System.Collections.Generic;

/// <summary>
/// 录音机数据与账本。
/// 切片文案在 data/phone/voice_memories.json；已听 / 收藏进存档 voiceMemories。
/// 老档没有这个字段时按空账处理，不升存档版本。
/// </summary>
public static class VoiceRecorderData
{
    public class ClipEntry
    {
        public string Id { get; set; } = "";
        public int Chapter { get; set; }
        public string Title { get; set; } = "";
        public string RecordedAt { get; set; } = "";
        public string Location { get; set; } = "";
        public string DurationLabel { get; set; } = "";
        public string AudioPath { get; set; } = "";
        public int WaveformSeed { get; set; }
        public string LockHint { get; set; } = "";
        public List<string> MonologueLines { get; set; } = new();
        public string WhisperCaption { get; set; } = "";
    }

    public class VoiceFile
    {
        public List<ClipEntry> Clips { get; set; } = new();
    }

    /// <summary>存档块：已听过的切片、收藏过的切片。</summary>
    public class VoiceMemoriesSave
    {
        public List<string> played { get; set; }
        public List<string> favorited { get; set; }
    }

    private static VoiceFile data;
    private static readonly HashSet<string> played = new();
    private static readonly HashSet<string> favorited = new();

    public static VoiceFile Data =>
        data ??= DataStore.LoadJson<VoiceFile>("res://data/phone/voice_memories.json") ?? new VoiceFile();

    public static List<ClipEntry> Clips => Data.Clips ?? new List<ClipEntry>();

    public static ClipEntry Find(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;
        foreach (var clip in Clips)
            if (clip != null && clip.Id == id)
                return clip;
        return null;
    }

    public static int ProgressChapter
    {
        get
        {
            var gm = GameManager.Instance;
            if (gm == null)
                return 0;
            if (gm.CurrentChapter >= 99 || gm.Cleared)
                return 21;
            return gm.StoryChapter;
        }
    }

    public static bool IsUnlocked(ClipEntry clip) =>
        clip != null && clip.Chapter <= ProgressChapter;

    public static bool IsPlayed(string id) =>
        !string.IsNullOrEmpty(id) && played.Contains(id);

    public static bool IsFavorited(string id) =>
        !string.IsNullOrEmpty(id) && favorited.Contains(id);

    public static int UnlockedCount
    {
        get
        {
            int n = 0;
            foreach (var clip in Clips)
                if (IsUnlocked(clip))
                    n++;
            return n;
        }
    }

    public static void MarkPlayed(string id)
    {
        if (string.IsNullOrEmpty(id) || !played.Add(id))
            return;
        Persist();
    }

    public static bool ToggleFavorite(string id)
    {
        if (string.IsNullOrEmpty(id))
            return false;
        bool now;
        if (favorited.Contains(id))
        {
            favorited.Remove(id);
            now = false;
        }
        else
        {
            favorited.Add(id);
            now = true;
        }
        Persist();
        return now;
    }

    public static VoiceMemoriesSave Export() => new()
    {
        played = new List<string>(played),
        favorited = new List<string>(favorited),
    };

    public static void Import(VoiceMemoriesSave save)
    {
        played.Clear();
        favorited.Clear();
        if (save == null)
            return;
        foreach (var id in save.played ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                played.Add(id);
        foreach (var id in save.favorited ?? new List<string>())
            if (!string.IsNullOrEmpty(id))
                favorited.Add(id);
    }

    public static void Reset()
    {
        played.Clear();
        favorited.Clear();
    }

    private static void Persist()
    {
        GameManager.Instance?.SaveGame();
    }
}

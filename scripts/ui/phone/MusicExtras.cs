using System.Collections.Generic;

/// <summary>
/// 音乐 App 的附加账本：受潮卡带是否修好、一起听过哪些歌。
/// 文案在 data/phone/music_extras.json。老存档缺字段按未修好、空列表处理。
/// </summary>
public static class MusicExtras
{
    public class CassetteFile
    {
        public string SongTitle { get; set; } = "卡带里的 demo";
        public string RepairedFile { get; set; } = "";
        public string RepairedCover { get; set; } = "";
        public string RepairedArtist { get; set; } = "";
        public string PanelTitle { get; set; } = "";
        public string PanelHint { get; set; } = "";
        public string WindLabel { get; set; } = "";
        public string BlowLabel { get; set; } = "";
        public string SpeedLabel { get; set; } = "";
        public string SpeedHint { get; set; } = "";
        public float SpeedMin { get; set; } = 0.42f;
        public float SpeedMax { get; set; } = 0.58f;
        public int WindNeeded { get; set; } = 3;
        public float HoldSeconds { get; set; } = 0.7f;
        public string WindDone { get; set; } = "";
        public string BlowDone { get; set; } = "";
        public string SpeedDone { get; set; } = "";
        public string SuccessToast { get; set; } = "";
        public string LinerTitle { get; set; } = "";
        public string LinerClose { get; set; } = "";
        public string LinerProtagonist { get; set; } = "";
        public string LinerJie { get; set; } = "";
        public string LinerJieLocked { get; set; } = "";
    }

    public class ListenStage
    {
        public int AfterChapter { get; set; }
        public List<string> Lines { get; set; } = new();
    }

    public class ListenSong
    {
        public string Title { get; set; } = "";
        public List<ListenStage> Stages { get; set; } = new();
    }

    public class ListenTogetherFile
    {
        public int FromChapter { get; set; } = 9;
        public string HerName { get; set; } = "江晚萤";
        public string ToggleSend { get; set; } = "";
        public string ToggleStop { get; set; } = "";
        public string StatusPrefix { get; set; } = "";
        public string NeedSong { get; set; } = "";
        public string NeedMeet { get; set; } = "";
        public List<ListenSong> Songs { get; set; } = new();
    }

    public class MusicExtrasFile
    {
        public CassetteFile Cassette { get; set; } = new();
        public ListenTogetherFile ListenTogether { get; set; } = new();
    }

    public class MusicExtrasSave
    {
        public bool cassetteRepaired { get; set; }
        public List<string> listenedTogether { get; set; }
    }

    private static MusicExtrasFile data;
    private static bool cassetteRepaired;
    private static readonly HashSet<string> listenedTogether = new();

    public static MusicExtrasFile Data =>
        data ??= DataStore.LoadJson<MusicExtrasFile>("res://data/phone/music_extras.json") ?? new MusicExtrasFile();

    public static bool CassetteRepaired => cassetteRepaired;

    public static bool IsCassette(PhoneData.SongEntry song) =>
        song != null && song.Title == Data.Cassette.SongTitle;

    public static bool IsSongLocked(PhoneData.SongEntry song)
    {
        if (song == null)
            return true;
        if (IsCassette(song))
            return !cassetteRepaired;
        return song.Locked;
    }

    public static string PlayFile(PhoneData.SongEntry song)
    {
        if (song == null)
            return "";
        if (IsCassette(song) && cassetteRepaired && !string.IsNullOrEmpty(Data.Cassette.RepairedFile))
            return Data.Cassette.RepairedFile;
        return song.File ?? "";
    }

    public static string PlayCover(PhoneData.SongEntry song)
    {
        if (song == null)
            return "";
        if (IsCassette(song) && cassetteRepaired && !string.IsNullOrEmpty(Data.Cassette.RepairedCover))
            return Data.Cassette.RepairedCover;
        return song.Cover ?? "";
    }

    public static string PlayArtist(PhoneData.SongEntry song)
    {
        if (song == null)
            return "";
        if (IsCassette(song) && cassetteRepaired && !string.IsNullOrEmpty(Data.Cassette.RepairedArtist))
            return Data.Cassette.RepairedArtist;
        return song.Artist ?? "";
    }

    public static void MarkCassetteRepaired()
    {
        cassetteRepaired = true;
    }

    public static bool HasListenedTogether(string title) =>
        !string.IsNullOrEmpty(title) && listenedTogether.Contains(title);

    public static void MarkListenedTogether(string title)
    {
        if (!string.IsNullOrEmpty(title))
            listenedTogether.Add(title);
    }

    public static IReadOnlyList<string> CommentsFor(string title, int chapter)
    {
        var songs = Data.ListenTogether.Songs;
        ListenSong found = null;
        foreach (var song in songs)
        {
            if (song != null && song.Title == title)
            {
                found = song;
                break;
            }
        }
        if (found == null)
            return System.Array.Empty<string>();

        ListenStage best = null;
        foreach (var stage in found.Stages)
        {
            if (stage == null || stage.AfterChapter > chapter)
                continue;
            if (best == null || stage.AfterChapter >= best.AfterChapter)
                best = stage;
        }
        return best?.Lines ?? (IReadOnlyList<string>)System.Array.Empty<string>();
    }

    public static bool ListenTogetherOpen(int chapter) =>
        chapter >= Data.ListenTogether.FromChapter;

    public static void Reset()
    {
        cassetteRepaired = false;
        listenedTogether.Clear();
    }

    public static MusicExtrasSave Export() => new()
    {
        cassetteRepaired = cassetteRepaired,
        listenedTogether = new List<string>(listenedTogether),
    };

    public static void Import(MusicExtrasSave save)
    {
        cassetteRepaired = save?.cassetteRepaired ?? false;
        listenedTogether.Clear();
        foreach (var title in save?.listenedTogether ?? new List<string>())
            if (!string.IsNullOrEmpty(title))
                listenedTogether.Add(title);
    }
}

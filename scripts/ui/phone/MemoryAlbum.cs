using System.Collections.Generic;

/// <summary>
/// 纪念相册账本。解锁条目进存档；老档缺字段时按已走过的章节、选择和纪念物回填。
/// </summary>
public static class MemoryAlbum
{
    private static readonly HashSet<string> unlocked = new();

    public static void Reset() => unlocked.Clear();

    public static List<string> Export() => new(unlocked);

    public static void Import(List<string> ids)
    {
        unlocked.Clear();
        if (ids == null)
            return;
        foreach (var id in ids)
            if (!string.IsNullOrEmpty(id))
                unlocked.Add(id);
    }

    public static bool IsUnlocked(string id) =>
        !string.IsNullOrEmpty(id) && unlocked.Contains(id);

    public static int UnlockedCount
    {
        get
        {
            int n = 0;
            foreach (var photo in PhoneData.Data.Album)
                if (IsVisible(photo) && IsUnlocked(PhotoId(photo)))
                    n++;
            return n;
        }
    }

    public static int VisibleCount
    {
        get
        {
            int n = 0;
            foreach (var photo in PhoneData.Data.Album)
                if (IsVisible(photo))
                    n++;
            return n;
        }
    }

    public static string PhotoId(PhoneData.PhotoEntry photo)
    {
        if (photo == null)
            return "";
        if (!string.IsNullOrEmpty(photo.Id))
            return photo.Id;
        return photo.Photo ?? "";
    }

    /// <summary>按当前进度把该亮的照片记进账本。读档回填和进章时都走这里。</summary>
    public static void Backfill()
    {
        var gm = GameManager.Instance;
        int chapter = gm?.FurthestChapter ?? gm?.StoryChapter ?? 0;
        if (gm != null && gm.CurrentChapter >= 99)
            chapter = 21;
        foreach (var photo in PhoneData.Data.Album)
        {
            if (!IsEligible(photo, chapter, gm))
                continue;
            string id = PhotoId(photo);
            if (!string.IsNullOrEmpty(id))
                unlocked.Add(id);
        }
    }

    public static bool IsVisible(PhoneData.PhotoEntry photo)
    {
        if (photo == null)
            return false;
        var gm = GameManager.Instance;
        int chapter = gm?.StoryChapter ?? 0;
        if (gm != null && (gm.CurrentChapter >= 99 || gm.Cleared))
            chapter = System.Math.Max(chapter, 21);
        return IsEligible(photo, chapter, gm);
    }

    private static bool IsEligible(PhoneData.PhotoEntry photo, int chapter, GameManager gm)
    {
        if (photo.AfterChapter > chapter)
            return false;
        if (!string.IsNullOrEmpty(photo.RequiresChoice) &&
            !(gm?.ChoiceHistory.ContainsKey(photo.RequiresChoice) ?? false))
            return false;
        if (!string.IsNullOrEmpty(photo.RequiresItem) && gm?.HasItem(photo.RequiresItem) != true
            && gm?.HasHiddenItem(photo.RequiresItem) != true)
            return false;
        return true;
    }
}

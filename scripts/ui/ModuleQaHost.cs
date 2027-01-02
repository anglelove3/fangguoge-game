using Godot;

/// <summary>Module 1–5 交叉验收用：从 GDScript 调 C# 静态入口。</summary>
public partial class ModuleQaHost : Node
{
    public string Buy(string itemId) => Economy.Buy(GameManager.Instance, itemId);

    public string EquipWallpaper(string itemId) => Economy.EquipWallpaper(GameManager.Instance, itemId);

    public string CurrentWallpaper() => PhoneWallpaper.Current;

    public bool Owns(string itemId) => Economy.Owns(itemId);

    public bool OwnsCard(string cardId) => Economy.OwnsCard(cardId);

    public bool CatalogHas(string cardId)
    {
        foreach (var card in ColdTable.CardCatalog())
            if (card.Id == cardId)
                return true;
        return false;
    }

    public bool CardUnlocked(string cardId) => ColdTable.CardUnlocked(cardId);

    public void EnsureWallet() => Economy.EnsureWallet(GameManager.Instance);

    public void AddMoney(int amount) => Economy.AddLivingAllowance(amount);

    public void AddItem(string itemId) => GameManager.Instance?.AddItem(itemId);

    public void MarkChapter(int chapter) => GameManager.Instance?.MarkProgress(chapter);

    public void OpenShop(Control host) => ShopAppPage.Show(host);

    public void OpenCityFreeDay(Control host) => CityMapFreeDayOverlay.Show(host);

    public void OpenDesk(Control host) => DeskShowcase.Show(host);

    public void SeedNarrative()
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return;
        gm.MarkProgress(21);
        string[] keys =
        {
            "ch09_billiard", "ch10_remark", "ch10_draft", "ch11_read", "ch12_why",
            "ch13_firstword", "ch14_heartbeat", "ch15_shoulder", "ch16_final",
            "ch18_notice", "ch18_notice_seat", "ch19_powder", "ch20_sorry", "ch21_shell",
        };
        foreach (var key in keys)
            gm.RecordChoice(key, key == "ch16_final" ? 2 : 0);
        gm.AddItem("train_tickets");
        gm.AddItem("shell_pair");
        gm.AddItem("lighter");
        gm.AddItem("earphone");
        gm.AddItem("rain_letter");
        gm.AddItem("notes");
        Cultivate.EnsureDay(gm);
        NarrativeLedger.KeepDraft("draft_rain_keep", "雨夜里折好的信",
            "先写到这里。雨停了再寄。或者不寄，也没关系。", "雨夜", "rain_letter");
        NarrativeLedger.HarvestCuratedDrafts();
        NarrativeLedger.TryUnlockPerspective("hp_ch09_billiard", out _);
        NarrativeLedger.DiscoverCollage("train_tickets", "shell_pair");
        NarrativeLedger.RecordTiming("ch09_jie", "now");
        gm.SaveGame();
    }

    public void ShowRemembers(Control host)
    {
        var page = new RemembersAppPage();
        host.AddChild(page);
        page.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        page.OnShown();
    }

    public void ShowNotes(Control host)
    {
        var page = new NotesAppPage();
        host.AddChild(page);
        page.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        page.OnShown();
    }

    public void OpenStory(Control host) => StoryTree.Show(host);

    public void OpenGallery(Control host) => MemoryGallery.Show(host);

    public void OpenAchievements(Control host) => AchievementsScreen.Show(host);

    public void OpenJukebox(Control host) => Jukebox.Show(host);

    public int AchievementCount() => Achievements.All.Count;

    public int JukeboxTracks() => Jukebox.TrackCount;

    public bool DeskHas(string id)
    {
        foreach (var item in EconomyData.Desk.Items ?? new System.Collections.Generic.List<EconomyData.DeskItem>())
            if (item.Id == id)
                return true;
        return false;
    }

    public bool InputHas(string action) => InputMap.HasAction(action);

    public bool SaveThenPatchProgress(int chapter, int phase, string sequenceId, int lineIndex, Godot.Collections.Dictionary flags)
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return false;
        gm.CurrentChapter = chapter;
        gm.SaveGame();
        string path = ProjectSettings.GlobalizePath("user://savegame.json");
        if (!System.IO.File.Exists(path))
            return false;
        var root = System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(path)) as System.Text.Json.Nodes.JsonObject;
        if (root == null)
            return false;
        root["currentChapter"] = chapter;
        var progress = new System.Text.Json.Nodes.JsonObject
        {
            ["chapter"] = chapter,
            ["phase"] = phase,
            ["sequenceId"] = sequenceId ?? "",
            ["lineIndex"] = lineIndex,
            ["choiceGroupId"] = "",
        };
        var flagObj = new System.Text.Json.Nodes.JsonObject();
        if (flags != null)
        {
            foreach (var key in flags.Keys)
                flagObj[key.ToString()] = flags[key].AsInt32();
        }
        progress["flags"] = flagObj;
        root["chapterProgress"] = progress;
        System.IO.File.WriteAllText(path, root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        return gm.LoadGame();
    }

    public void SeedCh17Seen()
    {
        var gm = GameManager.Instance;
        if (gm == null)
            return;
        gm.RecordChoice("ch17_heart_home", 0);
        gm.RecordChoice("ch16_final", 0);
        string[] files =
        {
            "res://data/dialogues/ch17.json",
            "res://data/dialogues/endings/ch17_sunny.json",
            "res://data/dialogues/endings/ch17_south.json",
            "res://data/dialogues/endings/ch17_hermit.json",
            "res://data/dialogues/endings/ch17_hidden.json",
        };
        foreach (var path in files)
        {
            if (!FileAccess.FileExists(path))
                continue;
            var data = System.Text.Json.JsonSerializer.Deserialize<ChapterDialogueData>(
                FileAccess.GetFileAsString(path),
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            data?.EnsureInitialized();
            if (data?.Sequences == null)
                continue;
            foreach (var seq in data.Sequences.Values)
            {
                foreach (var line in seq)
                {
                    if (!string.IsNullOrEmpty(line.HeartChoice))
                        continue;
                    string speaker = WeChatData.ResolveSpeaker(line.Speaker);
                    gm.MarkLineSeen($"ch17|{speaker}|{line.Text}");
                }
            }
        }
    }

    public string SavedSequence() => GameManager.Instance?.ChapterProgress?.sequenceId ?? "";

    public int SavedLine() => GameManager.Instance?.ChapterProgress?.lineIndex ?? -1;

    public string ResumeSequence() => DialogueManager.Instance?.CurrentSequenceId ?? "";

    public int ResumeLine() => DialogueManager.Instance?.CurrentLineIndex ?? -1;

    public bool EndingSequenceLoaded(string sequenceId)
    {
        // 触发 ch17 合并加载：找不到序列时 PlaySequenceFrom 会报错并立刻回调。
        var dm = DialogueManager.Instance;
        if (dm == null)
            return false;
        bool finished = false;
        dm.PlaySequenceFrom("ch17", sequenceId, 2, () => finished = true);
        return !finished && dm.CurrentSequenceId == sequenceId && dm.CurrentLineIndex >= 2;
    }
}

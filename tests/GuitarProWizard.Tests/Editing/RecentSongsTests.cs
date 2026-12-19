using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing;

public class RecentSongsTests
{
    private static string Song(string name) => Path.GetFullPath(Path.Combine("songs", name));

    [Fact]
    public void Add_PutsTheSongFirstOnceAndKeepsAtMostTheLimit()
    {
        var editor = new EditorSettings();
        for (int number = 0; number < RecentSongs.MostRecent + 3; number++)
        {
            RecentSongs.Add(editor, Song($"song{number}.gp"));
        }

        RecentSongs.Add(editor, Song("SONG5.gp"));

        Assert.Equal(RecentSongs.MostRecent, editor.RecentSongs.Count);
        Assert.Equal(Song("SONG5.gp"), editor.RecentSongs[0]);
        Assert.Single(editor.RecentSongs, path => path.EndsWith("song5.gp", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Ordered_ListsPinsFirstInPinOrderThenTheOthersNewestFirstEachOnce()
    {
        var editor = new EditorSettings();
        foreach (string name in new[] { "a.gp", "b.gp", "c.gp", "d.gp" })
        {
            RecentSongs.Add(editor, Song(name));
        }

        RecentSongs.SetPinned(editor, Song("b.gp"), true);
        RecentSongs.SetPinned(editor, Song("a.gp"), true);

        Assert.Equal([Song("b.gp"), Song("a.gp"), Song("d.gp"), Song("c.gp")], RecentSongs.Ordered(editor));
    }

    [Fact]
    public void Rename_KeepsThePlaceInBothListsAndDropsASongThatWasReplaced()
    {
        var editor = new EditorSettings();
        foreach (string name in new[] { "a.gp", "b.gp", "c.gp" })
        {
            RecentSongs.Add(editor, Song(name));
        }

        RecentSongs.SetPinned(editor, Song("a.gp"), true);
        RecentSongs.SetPinned(editor, Song("c.gp"), true);

        RecentSongs.Rename(editor, Song("a.gp"), Song("c.gp"));

        Assert.Equal([Song("b.gp"), Song("c.gp")], editor.RecentSongs.OrderBy(path => path));
        Assert.Equal([Song("c.gp")], editor.PinnedSongs);
        RecentSongs.Rename(editor, Song("b.gp"), Song("new.gp"));
        Assert.Contains(Song("new.gp"), editor.RecentSongs);
        Assert.DoesNotContain(Song("b.gp"), editor.RecentSongs);
    }

    [Fact]
    public void Remove_TakesTheSongOutOfTheRecentAndPinnedLists()
    {
        var editor = new EditorSettings();
        RecentSongs.Add(editor, Song("a.gp"));
        RecentSongs.SetPinned(editor, Song("a.gp"), true);

        RecentSongs.Remove(editor, Song("A.gp"));

        Assert.Empty(editor.RecentSongs);
        Assert.Empty(editor.PinnedSongs);
    }

    [Fact]
    public void SetPinned_False_TakesThePinOffAndAPinnedSongNotRecentStillShows()
    {
        var editor = new EditorSettings();
        RecentSongs.SetPinned(editor, Song("old.gp"), true);
        RecentSongs.SetPinned(editor, Song("old.gp"), true);

        Assert.Equal([Song("old.gp")], RecentSongs.Ordered(editor));
        Assert.True(RecentSongs.IsPinned(editor, Song("OLD.gp")));

        RecentSongs.SetPinned(editor, Song("old.gp"), false);

        Assert.Empty(RecentSongs.Ordered(editor));
    }

    [Fact]
    public void Clear_ForgetsTheRecentSongsButKeepsThePins()
    {
        var editor = new EditorSettings();
        RecentSongs.Add(editor, Song("a.gp"));
        RecentSongs.Add(editor, Song("b.gp"));
        RecentSongs.SetPinned(editor, Song("a.gp"), true);

        RecentSongs.Clear(editor);

        Assert.Equal([Song("a.gp")], RecentSongs.Ordered(editor));
    }

    [Fact]
    public void RecentAndPinnedSongs_SaveAndLoadWithTheSettings_AndAnOldFileHasNone()
    {
        using var temp = new TempFolder("recent");
        var store = new SettingsStore(temp.Path);
        var settings = new WizardSettings();
        RecentSongs.Add(settings.Editor, Song("a.gp"));
        RecentSongs.Add(settings.Editor, Song("b.gp"));
        RecentSongs.SetPinned(settings.Editor, Song("a.gp"), true);
        store.SaveLast(settings);

        WizardSettings loaded = store.LoadLast();

        Assert.Equal([Song("a.gp"), Song("b.gp")], RecentSongs.Ordered(loaded.Editor));
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"PresetName\": \"Custom\" }");
        Assert.Empty(new SettingsStore(temp.Path).LoadLast().Editor.RecentSongs);
    }

    [Fact]
    public void SongToReopen_IsTheNewestRecentSong_OnlyWhenTheSettingIsOnAndTheFileExists()
    {
        using var temp = new TempFolder("reopen");
        string older = Path.Combine(temp.Path, "older.gp");
        string newest = Path.Combine(temp.Path, "newest.gp");
        File.WriteAllText(older, "x");
        File.WriteAllText(newest, "x");
        var editor = new EditorSettings();
        RecentSongs.Add(editor, older);
        RecentSongs.Add(editor, newest);

        Assert.False(editor.ReopenLastSong);
        Assert.Null(RecentSongs.SongToReopen(editor));

        editor.ReopenLastSong = true;
        Assert.Equal(Path.GetFullPath(newest), RecentSongs.SongToReopen(editor));

        // The newest song's file is gone: nothing opens (not the older one).
        File.Delete(newest);
        Assert.Null(RecentSongs.SongToReopen(editor));
    }

    [Fact]
    public void SongToReopen_IsNullWithNoRecentSongs()
    {
        Assert.Null(RecentSongs.SongToReopen(new EditorSettings { ReopenLastSong = true }));
    }

    [Fact]
    public void ReopenLastSong_IsOffByDefault_SavesInTheFile_AndAnOldFileLoadsItOff()
    {
        using var temp = new TempFolder("reopen-setting");
        var settings = new WizardSettings();
        Assert.False(settings.Editor.ReopenLastSong);
        settings.Editor.ReopenLastSong = true;

        new SettingsStore(temp.Path).SaveLast(settings);

        Assert.True(new SettingsStore(temp.Path).LoadLast().Editor.ReopenLastSong);
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"PresetName\": \"Custom\" }");
        Assert.False(new SettingsStore(temp.Path).LoadLast().Editor.ReopenLastSong);
        Assert.True(PersonalSettings.DoesNotChangeRunOutput("ReopenLastSong"));
    }
}

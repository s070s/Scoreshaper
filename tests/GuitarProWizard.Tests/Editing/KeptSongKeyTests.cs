using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The "Song key" of the Fretboard pane follows the changes of the song, and a move of the cursor does not read the song again.</summary>
[Collection(AlphaTabCollection.Name)]
public class KeptSongKeyTests
{
    private const string CMajor = "\\title \"Key\" . \\track \"G\" :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 | 3.5 2.4 0.3 3.5 |";

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(CMajor), "", SongPlace.New, [], []));

    [Fact]
    public void AfterATransposeTheKeyIsTheNewOne_AndAfterItsUndoTheOldOne()
    {
        var screen = Open();
        var key = new KeptSongKey();
        key.Read(screen);
        Assert.Equal(0, key.Scale.Root);

        screen.Selection.SelectTrack(screen.Score.Tracks[0]);
        Assert.True(screen.Apply(new TransposeNotesCommand(screen.Selection.Items, 2)).Success);
        Assert.True(key.IsOutOfDate(screen));
        Assert.True(key.IsOfSong(screen.Score));
        key.Read(screen);
        Assert.Equal(2, key.Scale.Root);

        Assert.True(screen.Undo().Success);
        Assert.True(key.IsOutOfDate(screen));
        key.Read(screen);
        Assert.Equal(0, key.Scale.Root);
    }

    [Fact]
    public void ACursorMove_DoesNotMakeTheKeyOld()
    {
        var screen = Open();
        var key = new KeptSongKey();
        key.Read(screen);

        screen.Cursor.NextBeat();

        Assert.False(key.IsOutOfDate(screen));
        key.Forget();
        Assert.True(key.IsOutOfDate(screen));
    }

    [Fact]
    public void ThePane_ReadsTheKeyAgainAfterAPause()
    {
        string source = AppSource.File("ViewModels", "FretboardPaneViewModel.cs");

        Assert.Contains("!songKey.IsOutOfDate(shownScreen)", source);
        Assert.Contains("songKeyTimer.Tick += (_, _) => ReadSongKeyAfterPause();", source);
        Assert.Contains("songKeyTimer.Start();", source);
    }

    [Fact]
    public void GoingBackToCustom_PutsBothPresetNamesBack()
    {
        string source = AppSource.File("ViewModels", "MainViewModel.cs");

        Assert.Contains("Dispatcher.BeginInvoke(SelectCustom);", source);
        Assert.Contains("SelectedPreset = BuiltInPresets.CustomPresetName;\n        Settings.PresetName = BuiltInPresets.CustomPresetName;", source);
    }
}
